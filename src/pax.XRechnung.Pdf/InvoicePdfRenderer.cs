using System.Text;
using pax.XRechnung.CII;
using pax.XRechnung.NET;
using pax.XRechnung.NET.Invoicing;

namespace pax.XRechnung.Pdf;

/// <summary>Renders a calculated invoice and packages its validated CII as a Factur-X PDF/A-3b candidate.</summary>
/// <remarks>
/// The final PDF should be independently checked with veraPDF for the deployment target.
/// </remarks>
public static class InvoicePdfRenderer
{
    /// <summary>Creates a PDF with the same snapshot used for its exact, validated CII attachment.</summary>
    /// <param name="invoice">A valid snapshot produced by the core calculator.</param>
    /// <returns>The final PDF bytes after attachment and XMP metadata processing.</returns>
    /// <exception cref="ArgumentNullException">The snapshot is null.</exception>
    /// <exception cref="InvalidDataException">CII validation fails or invoice text cannot be rendered.</exception>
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

        return SnapshotDocument.Render(invoice, ciiBytes);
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
}
