using System.Reflection;
using System.Runtime.InteropServices;
using System.Security.Cryptography;
using System.Text;
using System.Text.Json;
using System.Xml.Linq;
using Invoice.QuestPdfProbe;
using pax.XRechnung.NET;
using QuestPDF.Fluent;
using QuestPDF.Infrastructure;

if (args.Length > 1 || args.Contains("--help", StringComparer.Ordinal))
{
    Console.WriteLine("Usage: dotnet run --project tools/Invoice.QuestPdfProbe -- [output-directory]");
    Console.WriteLine("Generates official and layout-stress samples. Output directory must be empty or absent.");
    return args.Length > 1 ? 2 : 0;
}

var output = Path.GetFullPath(args.Length == 1 ? args[0] : "artifacts/invoice-questpdf");
if (Directory.Exists(output) && Directory.EnumerateFileSystemEntries(output).Any())
{
    Console.Error.WriteLine($"Output directory is not empty: {output}. Choose a new directory to retain earlier evidence.");
    return 2;
}

try
{
    // This is an MIT-licensed open-source repository. Consumers must select the
    // license appropriate to their use; the core library has no QuestPDF dependency.
    QuestPDF.Settings.License = LicenseType.Community;
    QuestPDF.Settings.UseSystemFonts = false;
    QuestPDF.Settings.ThrowOnMissingTextGlyphs = true;

    using var resource = Assembly.GetExecutingAssembly().GetManifestResourceStream("invoice.xml")
        ?? throw new InvalidOperationException("The official embedded CII fixture is missing.");
    using var memory = new MemoryStream();
    resource.CopyTo(memory);
    var officialBytes = memory.ToArray();
    var fixtureHash = Convert.ToHexStringLower(SHA256.HashData(officialBytes));
    if (fixtureHash != "8cdc72bb82ac87d8a320f8324352a7b290a88a604b6349be6cc3b5e8bf39baab")
        throw new InvalidDataException("The pinned FeRD fixture changed; review its provenance and probe expectations first.");

    Directory.CreateDirectory(output);
    var reports = new List<object>();
    foreach (var (name, bytes) in new[] { ("official", officialBytes), ("layout-stress", CreateLayoutStress(officialBytes)) })
    {
        var directory = Path.Combine(output, name);
        Directory.CreateDirectory(directory);
        // Validate the same byte sequence that is written and attached; never reserialize the official sample.
        var validation = ZugferdXmlValidator.Validate(new UTF8Encoding(false, true).GetString(bytes));
        WriteJson(Path.Combine(directory, "validation.json"), ValidationReport(validation));
        if (!validation.IsValid)
            throw new InvalidDataException($"{name}: CII validation failed. See {directory}/validation.json; no PDF was generated for this case.");

        var invoice = FixtureInvoice.Read(bytes);
        CheckFixtureAmounts(invoice);
        WriteJson(Path.Combine(directory, "display-data.json"), invoice);
        var xmlPath = Path.Combine(directory, "factur-x.xml");
        File.WriteAllBytes(xmlPath, bytes);
        var basePdf = Path.Combine(directory, "invoice-base.pdf");
        var finalPdf = Path.Combine(directory, "invoice.pdf");
        InvoiceDocument.Render(invoice, basePdf);
        DocumentOperation.LoadFile(basePdf)
            .AddAttachment(new DocumentOperation.DocumentAttachment
            {
                Key = "factur-x.xml", FilePath = xmlPath, AttachmentName = "factur-x.xml",
                MimeType = "text/xml", Description = "Factur-X EN16931 invoice",
                Relationship = DocumentOperation.DocumentAttachmentRelationship.Alternative,
                CreationDate = DateTime.UtcNow, ModificationDate = DateTime.UtcNow
            })
            .ExtendMetadata(File.ReadAllText(Path.Combine(AppContext.BaseDirectory, "factur-x-metadata.xml")))
            .Save(finalPdf);
        reports.Add(new
        {
            sample = name, invoice.Number, invoice.Totals, ciiValidation = "passed",
            xmlSha256 = Convert.ToHexStringLower(SHA256.HashData(bytes)),
            pdfSha256 = Convert.ToHexStringLower(SHA256.HashData(File.ReadAllBytes(finalPdf))),
            pdf = Path.GetRelativePath(output, finalPdf),
            pdfA3bValidation = "unverified: run verify.py with --verapdf",
            containerAndVisibleFieldChecks = "unverified: run verify.py",
            visualInspection = "unverified: render the final PDF pages and inspect them"
        });
        Console.WriteLine($"{name}: validated CII; generated {finalPdf}");
    }

    // Prove actionable rule failures are retained, independently of successful rendering.
    var invalid = FixtureInvoice.Load(officialBytes);
    invalid.Descendants(FixtureInvoice.Ram + "DuePayableAmount").Single().Value = "1.00";
    var negative = ZugferdXmlValidator.Validate(invalid.ToString());
    WriteJson(Path.Combine(output, "negative-validation.json"), ValidationReport(negative));
    if (negative.IsValid || !negative.Validations.Any(finding => !string.IsNullOrWhiteSpace(finding.Code)))
        throw new InvalidOperationException("The inconsistent-payable negative check did not produce the expected rule diagnostics.");

    WriteJson(Path.Combine(output, "probe-report.json"), new
    {
        stage = "1: QuestPDF feasibility", generatedAtUtc = DateTimeOffset.UtcNow,
        questPdfPackage = "2026.9.2", license = "Community (open-source probe only; review eligibility for each consumer)",
        runtime = RuntimeInformation.FrameworkDescription, os = RuntimeInformation.OSDescription,
        architecture = RuntimeInformation.ProcessArchitecture.ToString(),
        profile = "ZUGFeRD 2.3.3 / Factur-X 1.07.3 EN16931",
        fixtureSha256 = fixtureHash, samples = reports,
        invalidPayableCheck = "passed: invalid CII rejected with original rule diagnostics",
        ublGeneration = "not implemented in stage 1", richInvoiceCalculator = "not implemented in stage 1",
        mcpHost = "not implemented in stage 1", rendererDecision = "candidate; evaluate independent reports before adoption"
    });
    Console.WriteLine("Generation complete. Run verify.py on these final PDFs; generation alone does not establish PDF/A conformance.");
    return 0;
}
catch (Exception exception)
{
    Console.Error.WriteLine($"Probe failed: {exception.Message}");
    return 1;
}

static void WriteJson(string path, object value) => File.WriteAllText(path,
    JsonSerializer.Serialize(value, new JsonSerializerOptions { WriteIndented = true }), new UTF8Encoding(false));

static object ValidationReport(InvoiceValidationResult result) => new
{
    result.IsValid, result.Error, result.Conformity, result.Evaluation,
    findings = result.Validations.Select(finding => new
    {
        finding.Code, finding.Path, finding.Message,
        severity = finding.RuleSeverity ?? finding.Severity.ToString().ToLowerInvariant()
    })
};

static byte[] CreateLayoutStress(byte[] official)
{
    var document = FixtureInvoice.Load(official);
    var description = string.Join("\n\n", Enumerable.Range(1, 12).Select(index =>
        $"Abschnitt {index:00}: Ausführliche Beschreibung für den mehrseitigen Layouttest. " +
        "Größe, Qualität und sorgfältige Ausführung gehören zum vereinbarten Leistungsumfang. " +
        "Änderungen werden verständlich erläutert; Maße und zusätzliche Hinweise bleiben gut lesbar. " +
        "Die Beträge und Mengen dieser offiziellen Beispielrechnung bleiben unverändert."));
    var product = document.Descendants(FixtureInvoice.Ram + "SpecifiedTradeProduct").First();
    product.Add(new XElement(FixtureInvoice.Ram + "Description", description));
    using var stream = new MemoryStream();
    document.Save(stream);
    return stream.ToArray();
}

static void CheckFixtureAmounts(FixtureInvoice invoice)
{
    // Independent known expectations for these fixtures; no production calculation logic lives here.
    if (invoice.Totals != new Totals(473m, 0m, 0m, 473m, 56.87m, 529.87m, 0m, 529.87m) ||
        invoice.Lines.Count != 2 || invoice.Lines[0].NetAmount != 198m || invoice.Lines[1].NetAmount != 275m ||
        invoice.Taxes.Count != 2 || !invoice.Taxes.Contains(new VatSubtotal("S", 7m, 275m, 19.25m)) ||
        !invoice.Taxes.Contains(new VatSubtotal("S", 19m, 198m, 37.62m)))
        throw new InvalidDataException("Probe display amounts differ from independently specified official fixture expectations.");
}
