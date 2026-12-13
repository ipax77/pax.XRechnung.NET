using System.Xml.Serialization;
using pax.XRechnung.NET.Attributes;

namespace pax.XRechnung.NET.XmlModels;

/// <summary>Reference to a project, contract, tender, receipt or despatch.</summary>
public class XmlReference
{
    /// <summary>CII project name. UBL ProjectReference carries only the ID.</summary>
    [XmlIgnore]
    public string? ProjectName { get; set; }

    /// <summary>Referenced identifier.</summary>
    [XmlElement("ID", Namespace = XmlInvoiceWriter.CommonBasicComponents)]
    public Identifier Id { get; set; } = new();
}

/// <summary>Order references.</summary>
public class XmlOrderReference
{
    /// <summary>Purchase order number.</summary>
    [XmlElement("ID", Namespace = XmlInvoiceWriter.CommonBasicComponents)]
    [SpecificationId("BT-13")]
    public Identifier Id { get; set; } = new();

    /// <summary>Sales order number.</summary>
    [XmlElement("SalesOrderID", Namespace = XmlInvoiceWriter.CommonBasicComponents)]
    [SpecificationId("BT-14")]
    public string? SalesOrderId { get; set; }
}

/// <summary>Preceding invoice (BG-3).</summary>
public class XmlBillingReference
{
    /// <summary>Referenced invoice.</summary>
    [XmlElement("InvoiceDocumentReference", Namespace = XmlInvoiceWriter.CommonAggregateComponents)]
    public XmlInvoiceDocumentReference InvoiceDocumentReference { get; set; } = new();
}

/// <summary>Preceding invoice identification.</summary>
public class XmlInvoiceDocumentReference
{
    /// <summary>Preceding invoice number.</summary>
    [XmlElement("ID", Namespace = XmlInvoiceWriter.CommonBasicComponents)]
    [SpecificationId("BT-25")]
    public Identifier Id { get; set; } = new();

    /// <summary>Optional issue date of this invoice.</summary>
    [XmlElement("IssueDate", Namespace = XmlInvoiceWriter.CommonBasicComponents)]
    [SpecificationId("BT-26")]
    public XmlDate? IssueDate { get; set; }
}
