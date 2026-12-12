using System.Xml.Serialization;
using pax.XRechnung.NET.Attributes;

namespace pax.XRechnung.NET.XmlModels;

/// <summary>Payee (BG-10).</summary>
public class XmlPayeeParty
{
    /// <summary>Payee and SEPA creditor identifiers (BT-60, BT-90).</summary>
    [XmlElement("PartyIdentification", Namespace = XmlInvoiceWriter.CommonAggregateComponents)]
    [SpecificationId("BT-60")]
    public List<XmlPartyIdentificationType> Identifiers { get; set; } = [];

    /// <summary>Payee name.</summary>
    [XmlElement("PartyName", Namespace = XmlInvoiceWriter.CommonAggregateComponents)]
    [SpecificationId("BT-59")]
    public XmlPartyName PartyName { get; set; } = new();

    /// <summary>Legal registration.</summary>
    [XmlElement("PartyLegalEntity", Namespace = XmlInvoiceWriter.CommonAggregateComponents)]
    [SpecificationId("BT-61")]
    public XmlPartyLegalEntity? PartyLegalEntity { get; set; }
}

/// <summary>Seller tax representative (BG-11).</summary>
public class XmlTaxRepresentativeParty
{
    /// <summary>Representative name.</summary>
    [SpecificationId("BT-62")]
    [XmlElement("PartyName", Namespace = XmlInvoiceWriter.CommonAggregateComponents)]
    public XmlPartyName PartyName { get; set; } = new();

    /// <summary>Representative address.</summary>
    [XmlElement("PostalAddress", Namespace = XmlInvoiceWriter.CommonAggregateComponents)]
    [SpecificationId("BG-12")]
    public XmlPostalAddress PostalAddress { get; set; } = new();

    /// <summary>VAT registration.</summary>
    [XmlElement("PartyTaxScheme", Namespace = XmlInvoiceWriter.CommonAggregateComponents)]
    [SpecificationId("BT-63")]
    public XmlPartyTaxScheme PartyTaxScheme { get; set; } = new();
}
