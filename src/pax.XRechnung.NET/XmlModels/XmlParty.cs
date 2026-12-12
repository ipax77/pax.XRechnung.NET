namespace pax.XRechnung.NET.XmlModels;

using pax.XRechnung.NET.Attributes;
using System.Xml.Serialization;

/// <summary>
/// Seller
/// </summary>
public class XmlParty
{
    /// <summary>
    /// Website
    /// </summary>
    [XmlElement("WebsiteURI", Namespace = XmlInvoiceWriter.CommonBasicComponents)]
    public string? Website { get; set; }
    /// <summary>
    /// LogoReferenceId
    /// </summary>
    [XmlElement("LogoReferenceID", Namespace = XmlInvoiceWriter.CommonBasicComponents)]
    public string? LogoReferenceId { get; set; }
    /// <summary>
    /// EndpointID
    /// </summary>
    [XmlElement("EndpointID", Namespace = XmlInvoiceWriter.CommonBasicComponents)]
    public XmlEndpointId EndpointId { get; set; } = new();
    /// <summary>Legal registration number (BT-30 or BT-47).</summary>
    [XmlIgnore]
    [SpecificationId("BT-30")]
    public Code? LegalRegistrationIdentifier
    {
        get => PartyLegalEntity.CompanyId is { } id ? new() { Content = id } : null;
        set => PartyLegalEntity.CompanyId = value?.Content;
    }
    /// <summary>
    /// Eine (i. d. R. vom Erwerber vergebene) Kennung des Verkäufers, wie z. B. die Kreditorennummer für das
    /// Mittelbewirtschaftungsverfahren oder die Lieferantennummer für das Bestellsystem.
    /// </summary>
    [XmlElement("PartyIdentification", Namespace = XmlInvoiceWriter.CommonAggregateComponents)]
    [SpecificationId("BT-29")]
    public List<XmlPartyIdentificationType> Identifiers { get; set; } = [];
    /// <summary>Optional trading name (BT-28 or BT-45).</summary>
    [XmlElement("PartyName", Namespace = XmlInvoiceWriter.CommonAggregateComponents)]
    [SpecificationId("BT-28")]
    public XmlPartyName PartyName { get; set; } = new();

    /// <summary>Omit an unused trading name.</summary>
    public bool ShouldSerializePartyName() => !string.IsNullOrWhiteSpace(PartyName?.Name);

    /// <summary>
    /// Eine Gruppe von Informationselementen, die Informationen über die Verkäuferanschrift enthalten.
    /// </summary>
    [XmlElement("PostalAddress", Namespace = XmlInvoiceWriter.CommonAggregateComponents)]
    [SpecificationId("BG-5")]
    public XmlPostalAddress PostalAddress { get; set; } = new XmlPostalAddress();
    /// <summary>VAT and other tax registrations (BT-31, BT-32, BT-48).</summary>
    [XmlElement("PartyTaxScheme", Namespace = XmlInvoiceWriter.CommonAggregateComponents)]
    public List<XmlPartyTaxScheme> PartyTaxSchemes { get; set; } = [];

    /// <summary>First tax registration.</summary>
    [XmlIgnore]
    public XmlPartyTaxScheme? PartyTaxScheme
    {
        get => PartyTaxSchemes.FirstOrDefault();
        set
        {
            if (PartyTaxSchemes.Count > 0) PartyTaxSchemes.RemoveAt(0);
            if (value is not null) PartyTaxSchemes.Insert(0, value);
        }
    }

    /// <summary>
    /// Zusätzliche rechtliche Informationen über den Verkäufer
    /// </summary>
    [XmlElement("PartyLegalEntity", Namespace = XmlInvoiceWriter.CommonAggregateComponents)]
    public XmlPartyLegalEntity PartyLegalEntity { get; set; } = new();
    /// <summary>
    /// Kontaktinformationen des Verkäufers (erforderlich).
    /// </summary>
    [XmlElement("Contact", Namespace = XmlInvoiceWriter.CommonAggregateComponents)]
    [SpecificationId("BG-6")]
    public XmlContact? Contact { get; set; }
}
