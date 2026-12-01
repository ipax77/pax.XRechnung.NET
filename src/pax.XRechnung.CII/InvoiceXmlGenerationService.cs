using System.Xml;
using pax.XRechnung.NET;
using pax.XRechnung.NET.Invoicing;

namespace pax.XRechnung.CII;

/// <summary>Calculates one invoice snapshot, generates both XML formats and validates them locally.</summary>
public static class InvoiceXmlGenerationService
{
    /// <summary>
    /// Generates XRechnung UBL and EN16931 CII from the same calculated snapshot.
    /// Both XML artifacts are withheld unless both local validators succeed.
    /// </summary>
    /// <param name="input">Invoice business data, with explicit VAT and no caller-supplied totals.</param>
    /// <returns>Calculated data and actionable diagnostics; XML is present only on success.</returns>
    public static InvoiceXmlGenerationResult Generate(InvoiceInput? input)
    {
        var calculation = InvoiceCalculator.Calculate(input);
        if (calculation.Invoice is not { } invoice)
            return new InvoiceXmlGenerationResult(null, calculation.Diagnostics, null, null, null, null);

        var ublValidation = GenerateFormat("UBL", () => UblInvoiceGenerator.Serialize(invoice),
            // With no external URI this public API invokes the local XSD and Schematron validator.
            // Its local branch completes synchronously; no network or asynchronous I/O is performed.
            xml => XmlInvoiceValidator.ValidateSchematron(xml).GetAwaiter().GetResult(), out var ublXml);
        var ciiValidation = GenerateFormat("CII", () => CiiInvoiceGenerator.Serialize(invoice),
            ZugferdXmlValidator.Validate, out var ciiXml);
        var valid = ublValidation.IsValid && ciiValidation.IsValid;

        return new InvoiceXmlGenerationResult(invoice, calculation.Diagnostics,
            valid ? ublXml : null, valid ? ciiXml : null, ublValidation, ciiValidation);
    }

    private static InvoiceValidationResult GenerateFormat(string format, Func<string> generate,
        Func<string, InvoiceValidationResult> validate, out string? xml)
    {
        xml = null;
        try
        {
            xml = generate();
            return validate(xml);
        }
        catch (Exception exception) when (IsInputSerializationFailure(exception))
        {
            return new InvoiceValidationResult
            {
                IsValid = false,
                Error = $"{format} serialization failed: {exception.GetBaseException().Message} Review text and XML-compatible input values."
            };
        }
    }

    private static bool IsInputSerializationFailure(Exception exception) =>
        exception is XmlException or ArgumentException ||
        exception is InvalidOperationException { InnerException: XmlException or ArgumentException };
}
