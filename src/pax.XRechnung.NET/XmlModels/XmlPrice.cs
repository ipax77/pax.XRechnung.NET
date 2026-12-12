using pax.XRechnung.NET.Attributes;
using System.Xml;
using System.Xml.Serialization;

namespace pax.XRechnung.NET.XmlModels;

/// <summary>
///  Eine Gruppe von Informationselementen, die Informationen über den Preis für die in der betreffenden
///  Rechnungsposition in Rechnung gestellten Waren und Dienstleistungen enthalten. BG-29
/// </summary>
public class XmlPrice
{
    /// <summary>
    /// Der Preis eines Postens, ohne Umsatzsteuer, nach Abzug des für diese Rechnungsposition geltenden Rabatts.
    /// </summary>
    [XmlElement("PriceAmount", Namespace = XmlInvoiceWriter.CommonBasicComponents)]
    [SpecificationId("BT-146")]
    public Amount PriceAmount { get; set; } = new();
    /// <summary>
    /// Die Anzahl von Einheiten, für die der Postenpreis gilt.
    /// </summary>
    [XmlElement("BaseQuantity", Namespace = XmlInvoiceWriter.CommonBasicComponents)]
    [SpecificationId("BT-149")]
    public Quantity? PriceBaseQuantity { get; set; }
    /// <summary>Price discount (BT-147) and gross price (BT-148).</summary>
    [XmlElement("AllowanceCharge", Namespace = XmlInvoiceWriter.CommonAggregateComponents)]
    public XmlAllowanceCharge? AllowanceCharge { get; set; }

    /// <summary>CII gross price when supplied without a discount. UBL expresses gross price through BaseAmount.</summary>
    [XmlIgnore]
    public Amount? GrossPrice { get; set; }
}
