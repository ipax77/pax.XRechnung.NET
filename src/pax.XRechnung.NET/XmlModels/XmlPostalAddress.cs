namespace pax.XRechnung.NET.XmlModels;

using pax.XRechnung.NET.Attributes;
using System.Xml.Serialization;

/// <summary>
/// Untergruppe für die Verkäuferanschrift.
/// </summary>
public class XmlPostalAddress
{
    /// <summary>
    ///  Die Hauptzeile in einer Anschrift. Üblicherweise ist dies entweder Strasse und Hausnummer oder der 
    ///  Text „Postfach“ gefolgt von der Postfachnummer
    /// </summary>
    [XmlElement("StreetName", Namespace = XmlInvoiceWriter.CommonBasicComponents)]
    [SpecificationId("BT-35")]
    public string? StreetName { get; set; }
    /// <summary>
    /// Eine zusätzliche Adresszeile in einer Anschrift, die verwendet werden kann, um weitere Einzelheiten 
    /// in Ergänzung zur Hauptzeile anzugeben.
    /// </summary>
    [XmlElement("AdditionalStreetName", Namespace = XmlInvoiceWriter.CommonBasicComponents)]
    [SpecificationId("BT-36")]
    public string? AdditionalStreetName { get; set; }
    /// <summary>Third address line (BT-162 through BT-165).</summary>
    [XmlIgnore]
    public string? BlockName
    {
        get => AddressLine?.Line;
        set => AddressLine = value is null ? null : new() { Line = value };
    }
    /// <summary>
    ///  Die Bezeichnung der Stadt oder Gemeinde, in der sich die Verkäuferanschrift befindet.
    /// </summary>
    [XmlElement("CityName", Namespace = XmlInvoiceWriter.CommonBasicComponents)]
    [SpecificationId("BT-37")]
    public string? City { get; set; }
    /// <summary>
    ///  Die Postleitzahl
    /// </summary>
    [XmlElement("PostalZone", Namespace = XmlInvoiceWriter.CommonBasicComponents)]
    [SpecificationId("BT-38")]
    public string? PostCode { get; set; }

    /// <summary>Country subdivision.</summary>
    [XmlElement("CountrySubentity", Namespace = XmlInvoiceWriter.CommonBasicComponents)]
    [SpecificationId("BT-39")]
    public string? CountrySubentity { get; set; }

    /// <summary>Third address line.</summary>
    [XmlElement("AddressLine", Namespace = XmlInvoiceWriter.CommonAggregateComponents)]
    [SpecificationId("BT-162")]
    public XmlAddressLine? AddressLine { get; set; }

    /// <summary>
    ///  Ein Code, mit dem das Land bezeichnet wird
    /// </summary>
    [XmlElement("Country", Namespace = XmlInvoiceWriter.CommonAggregateComponents)]
    [SpecificationId("BT-40")]
    public XmlCountry Country { get; set; } = new();
}

/// <summary>Additional UBL address line.</summary>
public class XmlAddressLine
{
    /// <summary>Address line text.</summary>
    [XmlElement("Line", Namespace = XmlInvoiceWriter.CommonBasicComponents)]
    public string Line { get; set; } = string.Empty;
}
