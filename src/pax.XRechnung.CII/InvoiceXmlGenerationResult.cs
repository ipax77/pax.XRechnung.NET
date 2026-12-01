using pax.XRechnung.NET;
using pax.XRechnung.NET.Invoicing;

namespace pax.XRechnung.CII;

/// <summary>Validated XML artifacts and the shared calculated data, or detailed failure reports.</summary>
public sealed class InvoiceXmlGenerationResult
{
    internal InvoiceXmlGenerationResult(CalculatedInvoice? invoice, IReadOnlyList<InvoiceDiagnostic> inputDiagnostics,
        string? ublXml, string? ciiXml, InvoiceValidationResult? ublValidation, InvoiceValidationResult? ciiValidation)
    {
        Invoice = invoice;
        InputDiagnostics = inputDiagnostics;
        UblXml = ublXml;
        CiiXml = ciiXml;
        UblValidation = ublValidation;
        CiiValidation = ciiValidation;
        IsValid = invoice is not null && ublXml is not null && ciiXml is not null
            && ublValidation?.IsValid == true && ciiValidation?.IsValid == true;
    }

    /// <summary>True only when calculation, serialization and both local validations succeeded.</summary>
    public bool IsValid { get; }
    /// <summary>The single calculated snapshot, retained on XML validation failure; null on input failure.</summary>
    public CalculatedInvoice? Invoice { get; }
    /// <summary>Business-input findings with codes, paths, messages and severities.</summary>
    public IReadOnlyList<InvoiceDiagnostic> InputDiagnostics { get; }
    /// <summary>Validated UBL XML; null unless both formats passed validation.</summary>
    public string? UblXml { get; }
    /// <summary>Validated CII XML; encode as UTF-8 without changing its text when embedding it.</summary>
    public string? CiiXml { get; }
    /// <summary>Original local UBL validation result, or null when input prevented generation.</summary>
    public InvoiceValidationResult? UblValidation { get; }
    /// <summary>Original local CII validation result, or null when input prevented generation.</summary>
    public InvoiceValidationResult? CiiValidation { get; }
}
