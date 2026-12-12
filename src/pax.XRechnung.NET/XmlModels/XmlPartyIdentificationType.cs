namespace pax.XRechnung.NET.XmlModels;

using System.Xml.Serialization;

/// <summary>
/// PartyIdentificationType
/// </summary>
public class XmlPartyIdentificationType
{
    /// <summary>
    /// Party identifier or SEPA creditor identifier (BT-90).
    /// </summary>
    [XmlElement("ID", Namespace = XmlInvoiceWriter.CommonBasicComponents)]
    public Identifier Id { get; set; } = new();
}