using pax.XRechnung.NET;
using pax.XRechnung.NET.Invoicing;

namespace pax.XRechnung.CII;

/// <summary>Serializes a calculated snapshot through the core EN16931 writer.</summary>
public static class CiiInvoiceGenerator
{
    /// <summary>Generates deterministic UTF-8-declared CII without recalculating the snapshot.</summary>
    public static string Serialize(CalculatedInvoice invoice) =>
        ZugferdXmlWriter.Serialize(UblInvoiceGenerator.Map(invoice));

    /// <summary>Returns the exact bytes for validation and PDF embedding.</summary>
    public static byte[] SerializeUtf8(CalculatedInvoice invoice) =>
        ZugferdXmlWriter.SerializeUtf8(UblInvoiceGenerator.Map(invoice));
}
