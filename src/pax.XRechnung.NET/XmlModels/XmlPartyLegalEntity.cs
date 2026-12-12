namespace pax.XRechnung.NET.XmlModels;

using pax.XRechnung.NET.Attributes;
using System.Xml.Serialization;

/// <summary>
/// PartyLegalEntity
/// </summary>
public class XmlPartyLegalEntity
{
    /// <summary>
    /// RegistrationName
    /// </summary>
    [XmlElement("RegistrationName", Namespace = XmlInvoiceWriter.CommonBasicComponents)]
    [SpecificationId("BT-27")]
    public string RegistrationName { get; set; } = string.Empty;

    /// <summary>Payee registration can consist of the company ID alone.</summary>
    public bool ShouldSerializeRegistrationName() => !string.IsNullOrEmpty(RegistrationName);

    /// <summary>Registration identifier and optional scheme (BT-30 or BT-47).</summary>
    [SpecificationId("BT-30")]
    [XmlElement("CompanyID", Namespace = XmlInvoiceWriter.CommonBasicComponents)]
    public Identifier? CompanyIdentifier { get; set; }

    /// <summary>Value of the legal registration number.</summary>
    [XmlIgnore]
    public string? CompanyId
    {
        get => CompanyIdentifier?.Content;
        set => CompanyIdentifier = value is null ? null : new()
        {
            Content = value, SchemeIdentifier = CompanyIdentifier?.SchemeIdentifier
        };
    }
    /// <summary>
    ///  Weitere rechtliche Informationen, die für den Verkäufer maßgeblich sind
    ///  e.g. „Kein Ausweis von Umsatzsteuer, da Kleinunternehmer gemäß § 19UStG“
    /// </summary>
    [XmlElement("CompanyLegalForm", Namespace = XmlInvoiceWriter.CommonBasicComponents)]
    [SpecificationId("BT-33")]
    public string? CompanyLegalForm { get; set; }

}
