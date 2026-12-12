namespace pax.XRechnung.NET.XmlModels;

using System.Xml.Serialization;

/// <summary>
/// PartyName
/// </summary>
public class XmlPartyName
{
    /// <summary>
    /// Trading name of a seller or buyer, or name of a payee, representative or recipient.
    /// </summary>
    [XmlElement("Name", Namespace = XmlInvoiceWriter.CommonBasicComponents)]
    public string Name { get; set; } = string.Empty;
}
