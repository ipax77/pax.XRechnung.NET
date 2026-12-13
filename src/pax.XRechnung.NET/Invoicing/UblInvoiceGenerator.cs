using pax.XRechnung.NET.XmlModels;

namespace pax.XRechnung.NET.Invoicing;

/// <summary>Maps a centrally calculated invoice to the XRechnung 3.0 UBL representation.</summary>
public static class UblInvoiceGenerator
{
    /// <summary>Creates a detached UBL model, preserving the snapshot's calculated amounts.</summary>
    /// <param name="invoice">A valid snapshot produced by <see cref="InvoiceCalculator"/>.</param>
    /// <returns>A new UBL model; changes to it do not affect the snapshot.</returns>
    public static XmlInvoice Map(CalculatedInvoice invoice)
    {
        ArgumentNullException.ThrowIfNull(invoice);
        return UblMapper.ToLegacy(invoice.ToModel());
    }

    /// <summary>Serializes a snapshot using the existing UBL writer without recalculating it.</summary>
    /// <param name="invoice">A valid snapshot produced by <see cref="InvoiceCalculator"/>.</param>
    /// <returns>UTF-8-declared XRechnung UBL XML ready for local validation.</returns>
    public static string Serialize(CalculatedInvoice invoice) => XmlInvoiceWriter.Serialize(Map(invoice));
}
