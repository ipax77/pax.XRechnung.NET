using System.Security.Cryptography;
using System.Text;
using System.Text.Json;
using System.Text.Json.Serialization;
using pax.XRechnung.CII;
using pax.XRechnung.NET;
using pax.XRechnung.NET.Invoicing;
using pax.XRechnung.NET.tests;
using pax.XRechnung.Pdf;
using QuestPDF.Infrastructure;

if (args.Contains("--help", StringComparer.Ordinal) || args.Length > 2)
{
    Console.WriteLine("Usage: dotnet run --project tools/Invoice.GenerationProbe -- [output-directory] [input.json]");
    Console.WriteLine("Without input.json, generates mixed-vat, line-charge and layout-stress samples plus invalid-input diagnostics.");
    return args.Length > 2 ? 2 : 0;
}

var output = Path.GetFullPath(args.Length > 0 ? args[0] : "artifacts/invoice-generation");
if (Directory.Exists(output) && Directory.EnumerateFileSystemEntries(output).Any())
{
    Console.Error.WriteLine($"Output directory is not empty: {output}. Choose a new directory to retain earlier evidence.");
    return 2;
}

var json = new JsonSerializerOptions
{
    WriteIndented = true,
    PropertyNameCaseInsensitive = true,
    UnmappedMemberHandling = JsonUnmappedMemberHandling.Disallow
};
try
{
    QuestPDF.Settings.License = LicenseType.Community; // This open-source probe; each consumer must select its applicable license.
    QuestPDF.Settings.UseSystemFonts = false;
    QuestPDF.Settings.ThrowOnMissingTextGlyphs = true;
    Directory.CreateDirectory(output);
    var samples = args.Length == 2
        ? new[] { (Name: "custom", Input: JsonSerializer.Deserialize<InvoiceInput>(File.ReadAllText(args[1]), json)) }
        : new[]
        {
            (Name: "mixed-vat", Input: (InvoiceInput?)RichInvoiceSamples.MixedVat()),
            (Name: "line-charge", Input: (InvoiceInput?)RichInvoiceSamples.MixedVat(lineCharge: true)),
            (Name: "layout-stress", Input: (InvoiceInput?)LayoutStress(RichInvoiceSamples.MixedVat()))
        };
    var reports = new List<object>();
    var failed = false;
    foreach (var (name, input) in samples)
    {
        var directory = Path.Combine(output, name);
        Directory.CreateDirectory(directory);
        WriteJson(Path.Combine(directory, "input.json"), input);
        var result = InvoiceXmlGenerationService.Generate(input);
        WriteJson(Path.Combine(directory, "generation-report.json"), Report(result));
        if (!result.IsValid)
        {
            failed = true;
            Console.Error.WriteLine($"{name}: invalid input or XML; see generation-report.json. No invoice artifacts were written.");
            continue;
        }

        var invoice = result.Invoice!;
        var ciiBytes = Encoding.UTF8.GetBytes(result.CiiXml!);
        File.WriteAllText(Path.Combine(directory, "invoice.ubl.xml"), result.UblXml!, new UTF8Encoding(false));
        File.WriteAllBytes(Path.Combine(directory, "factur-x.xml"), ciiBytes);
        WriteJson(Path.Combine(directory, "snapshot.json"), invoice);
        var pdf = InvoicePdfRenderer.Render(invoice);
        if (!InvoicePdfRenderer.ExtractInvoice(pdf).AsSpan().SequenceEqual(ciiBytes))
            throw new InvalidDataException("Embedded invoice differs from the validated CII.");
        File.WriteAllBytes(Path.Combine(directory, "invoice.pdf"), pdf);
        reports.Add(new
        {
            sample = name, invoice.Totals, invoice.VatBreakdown,
            ublSha256 = Hash(Encoding.UTF8.GetBytes(result.UblXml!)), ciiSha256 = Hash(ciiBytes), pdfSha256 = Hash(pdf),
            ublValidation = "passed", ciiValidation = "passed",
            pdfA3bAndContainer = "unverified: run verify.py --verapdf", visualInspection = "unverified: inspect final rendered pages"
        });
        Console.WriteLine($"{name}: validated UBL/CII and generated {Path.Combine(directory, "invoice.pdf")}");
    }

    if (args.Length != 2)
    {
        var valid = RichInvoiceSamples.MixedVat();
        var invalid = valid with
        {
            Number = "",
            Lines = [valid.Lines[0] with { Vat = new InvoiceVat { CategoryCode = "E", Rate = 0m } }]
        };
        var rejected = InvoiceXmlGenerationService.Generate(invalid);
        WriteJson(Path.Combine(output, "invalid-input.json"), invalid);
        WriteJson(Path.Combine(output, "invalid-input-report.json"), Report(rejected));
        if (rejected.IsValid || rejected.UblXml is not null || rejected.CiiXml is not null || rejected.InputDiagnostics.Count < 2)
            throw new InvalidOperationException("The invalid-input demonstration failed to withhold artifacts and report diagnostics.");
    }

    WriteJson(Path.Combine(output, "probe-report.json"), new
    {
        stage = "2: rich invoice generation", generatedAtUtc = DateTimeOffset.UtcNow,
        runtime = System.Runtime.InteropServices.RuntimeInformation.FrameworkDescription,
        questPdfPackage = "2026.9.2", samples = reports,
        mcpHost = "not implemented in stage 2", success = !failed
    });
    return failed ? 1 : 0;
}
catch (Exception exception)
{
    Console.Error.WriteLine($"Generation probe failed: {exception.Message}");
    return 1;
}

void WriteJson(string path, object? value) => File.WriteAllText(path, JsonSerializer.Serialize(value, json), new UTF8Encoding(false));
static string Hash(byte[] bytes) => Convert.ToHexStringLower(SHA256.HashData(bytes));
static object Report(InvoiceXmlGenerationResult result) => new
{
    result.IsValid, result.InputDiagnostics,
    ubl = Validation(result.UblValidation), cii = Validation(result.CiiValidation)
};
static object? Validation(InvoiceValidationResult? result) => result is null ? null : new
{
    result.IsValid, result.Error, result.Conformity, result.Evaluation,
    findings = result.Validations.Select(finding => new
    {
        finding.Code, finding.Path, finding.Message, severity = finding.RuleSeverity ?? finding.Severity.ToString().ToLowerInvariant()
    })
};
static InvoiceInput LayoutStress(InvoiceInput input)
{
    var description = string.Join("\n\n", Enumerable.Range(1, 12).Select(index =>
        $"Abschnitt {index:00}: Ausführliche Beschreibung für den mehrseitigen Layouttest. " +
        "Größe, Qualität und sorgfältige Ausführung gehören zum vereinbarten Leistungsumfang. " +
        "Änderungen werden verständlich erläutert; Maße und zusätzliche Hinweise bleiben gut lesbar. " +
        "Die Beträge und Mengen dieser Beispielrechnung bleiben unverändert."));
    return input with
    {
        Number = "POC-2026-003",
        Lines = input.Lines.Select((line, index) => index == 0 ? line with { Description = description } : line).ToArray()
    };
}
