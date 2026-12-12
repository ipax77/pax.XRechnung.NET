using System.Text;
using pax.XRechnung.CII;
using pax.XRechnung.NET;
using pax.XRechnung.NET.Invoicing;
using QuestPDF.Fluent;

namespace pax.XRechnung.Pdf;

/// <summary>Renders a calculated invoice and packages its validated CII as a Factur-X PDF/A-3b candidate.</summary>
/// <remarks>
/// The application must configure the appropriate QuestPDF license before calling this API.
/// The final PDF should be independently checked with veraPDF for the deployment target.
/// </remarks>
public static class InvoicePdfRenderer
{
    /// <summary>Creates a PDF with the same snapshot used for its exact, validated CII attachment.</summary>
    /// <param name="invoice">A valid snapshot produced by the core calculator.</param>
    /// <returns>The final PDF bytes after attachment and XMP metadata processing.</returns>
    /// <exception cref="ArgumentNullException">The snapshot is null.</exception>
    /// <exception cref="InvalidDataException">Generated CII fails local validation.</exception>
    public static byte[] Render(CalculatedInvoice invoice)
    {
        ArgumentNullException.ThrowIfNull(invoice);
        var ciiBytes = CiiInvoiceGenerator.SerializeUtf8(invoice);
        var validation = ZugferdXmlValidator.Validate(Encoding.UTF8.GetString(ciiBytes));
        if (!validation.IsValid)
        {
            var findings = validation.Error ?? string.Join(Environment.NewLine,
                validation.Validations.Select(finding =>
                    $"{finding.RuleSeverity ?? finding.Severity.ToString()}: {finding.Code}: {finding.Message} ({finding.Path})"));
            throw new InvalidDataException($"CII validation failed before PDF rendering: {findings}");
        }

        // QPDF attachment operations accept file paths. Each call owns a fresh
        // directory and removes only that directory after consuming the result.
        var directory = Directory.CreateTempSubdirectory("pax-invoice-pdf-");
        try
        {
            var xmlPath = Path.Combine(directory.FullName, "factur-x.xml");
            var basePdfPath = Path.Combine(directory.FullName, "base.pdf");
            var finalPdfPath = Path.Combine(directory.FullName, "invoice.pdf");
            File.WriteAllBytes(xmlPath, ciiBytes);
            SnapshotDocument.Render(invoice, basePdfPath);
            var now = DateTime.UtcNow;
            DocumentOperation.LoadFile(basePdfPath)
                .AddAttachment(new DocumentOperation.DocumentAttachment
                {
                    Key = "factur-x.xml", FilePath = xmlPath, AttachmentName = "factur-x.xml",
                    MimeType = "text/xml", Description = "Factur-X EN16931 invoice",
                    Relationship = DocumentOperation.DocumentAttachmentRelationship.Alternative,
                    CreationDate = now, ModificationDate = now
                })
                .ExtendMetadata(ReadMetadata())
                .Save(finalPdfPath);
            return File.ReadAllBytes(finalPdfPath);
        }
        finally
        {
            directory.Delete(recursive: true);
        }
    }

    /// <summary>Extracts the exact factur-x.xml bytes. Rejects missing or ambiguous attachments.</summary>
    /// <remarks>Extraction alone does not establish XML validity or PDF/A conformance.</remarks>
    public static byte[] ExtractInvoice(byte[] pdf)
    {
        ArgumentNullException.ThrowIfNull(pdf);
        using var document = UglyToad.PdfPig.PdfDocument.Open(pdf);
        if (document.Advanced.TryGetEmbeddedFiles(out var files))
        {
            var invoices = files.Where(f => string.Equals(f.Name, "factur-x.xml", StringComparison.OrdinalIgnoreCase)).ToList();
            if (invoices.Count == 1) return invoices[0].Memory.ToArray();
        }
        throw new InvalidDataException("Expected exactly one factur-x.xml attachment.");
    }

    private static string ReadMetadata()
    {
        using var stream = typeof(InvoicePdfRenderer).Assembly
            .GetManifestResourceStream("pax.XRechnung.Pdf.factur-x-metadata.xml")
            ?? throw new InvalidOperationException("The embedded Factur-X metadata resource is missing.");
        using var reader = new StreamReader(stream, Encoding.UTF8);
        return reader.ReadToEnd();
    }
}
