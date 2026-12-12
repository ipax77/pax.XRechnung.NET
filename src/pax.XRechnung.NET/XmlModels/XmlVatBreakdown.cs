using pax.XRechnung.NET.Attributes;
using System.Xml;
using System.Xml.Serialization;

namespace pax.XRechnung.NET.XmlModels;

/// <summary>
/// Represents the VAT breakdown for different categories, rates, and exemptions.
/// </summary>
public class XmlVatBreakdown
{
    /// <summary>VAT total in document currency (BT-110) or accounting currency (BT-111).</summary>
    [XmlElement("TaxAmount", Namespace = XmlInvoiceWriter.CommonBasicComponents)]
    [SpecificationId("BT-110")]
    public Amount TaxAmount { get; set; } = new();

    /// <summary>VAT categories and rates for the document currency only.</summary>
    [XmlElement("TaxSubtotal", Namespace = XmlInvoiceWriter.CommonAggregateComponents)]
    [SpecificationId("BG-23")]
    public List<XmlTaxSubTotal> TaxSubTotal { get; set; } = [];
}
