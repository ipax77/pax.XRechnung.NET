using System.Xml.Serialization;
using pax.XRechnung.NET.Attributes;

namespace pax.XRechnung.NET.XmlModels;

/// <summary>Delivery information (BG-13).</summary>
public class XmlDelivery
{
    /// <summary>Delivery date.</summary>
    [XmlElement("ActualDeliveryDate", Namespace = XmlInvoiceWriter.CommonBasicComponents)]
    [SpecificationId("BT-72")]
    public XmlDate? ActualDeliveryDate { get; set; }

    /// <summary>Destination.</summary>
    [XmlElement("DeliveryLocation", Namespace = XmlInvoiceWriter.CommonAggregateComponents)]
    public XmlDeliveryLocation? DeliveryLocation { get; set; }

    /// <summary>Recipient.</summary>
    [XmlElement("DeliveryParty", Namespace = XmlInvoiceWriter.CommonAggregateComponents)]
    [SpecificationId("BT-70")]
    public XmlDeliveryParty? DeliveryParty { get; set; }
}

/// <summary>Delivery destination.</summary>
public class XmlDeliveryLocation
{
    /// <summary>Location identifier.</summary>
    [XmlElement("ID", Namespace = XmlInvoiceWriter.CommonBasicComponents)]
    [SpecificationId("BT-71")]
    public Identifier? Id { get; set; }

    /// <summary>Delivery address.</summary>
    [XmlElement("Address", Namespace = XmlInvoiceWriter.CommonAggregateComponents)]
    [SpecificationId("BG-15")]
    public XmlPostalAddress? Address { get; set; }
}

/// <summary>Delivery recipient.</summary>
public class XmlDeliveryParty
{
    /// <summary>Party name.</summary>
    [XmlElement("PartyName", Namespace = XmlInvoiceWriter.CommonAggregateComponents)]
    public XmlPartyName PartyName { get; set; } = new();
}
