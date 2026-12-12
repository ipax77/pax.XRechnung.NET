using pax.XRechnung.NET.Attributes;
using System.Xml;
using System.Xml.Serialization;

namespace pax.XRechnung.NET.XmlModels;

/// <summary>
///  Eine Gruppe von Informationselementen, die Informationen über die für die betreffende Rechnungsposition
///  geltenden Nachlässe enthalten.
/// </summary>
public class XmlAllowanceCharge
{
    /// <summary>
    /// Charge Indicator
    /// </summary>
    [XmlElement("ChargeIndicator", Namespace = XmlInvoiceWriter.CommonBasicComponents)]
    public bool ChargeIndicator { get; set; }
    /// <summary>
    /// UNTDID 5189 for allowances, UNTDID 7161 for charges.
    /// </summary>
    [XmlElement("AllowanceChargeReasonCode", Namespace = XmlInvoiceWriter.CommonBasicComponents)]
    [SpecificationId("BT-140")]
    public string? AllowanceReasonCode { get; set; }
    /// <summary>
    /// Textbeschreibung des Grundes für den Nachlass (optional).
    /// </summary>
    [XmlElement("AllowanceChargeReason", Namespace = XmlInvoiceWriter.CommonBasicComponents)]
    [SpecificationId("BT-139")]
    public string? AllowanceReason { get; set; }
    /// <summary>
    /// Der Prozentsatz zur Berechnung des Nachlassbetrags (optional).
    /// </summary>
    [XmlElement("MultiplierFactorNumeric", Namespace = XmlInvoiceWriter.CommonBasicComponents)]
    [SpecificationId("BT-138")]
    public decimal? AllowancePercentage { get; set; }

    /// <summary>Omit absent percentages for fixed amounts.</summary>
    public bool ShouldSerializeAllowancePercentage() => AllowancePercentage.HasValue;

    /// <summary>
    /// Der Nachlassbetrag ohne Umsatzsteuer (erforderlich).
    /// </summary>
    [XmlElement("Amount", Namespace = XmlInvoiceWriter.CommonBasicComponents)]
    [SpecificationId("BT-136")]
    public Amount AllowanceAmount { get; set; } = new();
    /// <summary>
    /// Der Grundbetrag für die Berechnung des Nachlassbetrags (optional).
    /// </summary>
    [XmlElement("BaseAmount", Namespace = XmlInvoiceWriter.CommonBasicComponents)]
    [SpecificationId("BT-137")]
    public Amount? AllowanceBaseAmount { get; set; }
    /// <summary>
    /// VAT category for a document-level allowance or charge. Line adjustments inherit line VAT.
    /// </summary>
    [XmlElement("TaxCategory", Namespace = XmlInvoiceWriter.CommonAggregateComponents)]
    public XmlTaxCategory? TaxCategory { get; set; }
}
