using pax.XRechnung.NET.XmlModels;

namespace pax.XRechnung.NET;

/// <summary>A conversion limitation or inconsistent declaration, separate from validation of the XML.</summary>
public sealed record ZugferdDiagnostic(string Path, string Message);

/// <summary>Original validation findings and the mapped EN16931 invoice when conversion was safe.</summary>
public sealed record ZugferdReadResult(XmlInvoice? Invoice, InvoiceValidationResult Validation,
    IReadOnlyList<ZugferdDiagnostic> Diagnostics)
{
    /// <summary>True when the original document passed validation and all supported data was mapped.</summary>
    public bool IsSuccess => Invoice is not null && Validation.IsValid && Diagnostics.Count == 0;
}
