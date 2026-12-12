using pax.XRechnung.NET.Attributes;
using System.Xml.Serialization;

namespace pax.XRechnung.NET.XmlModels;

/// <summary>
/// Represents payment instructions for the invoice.
/// </summary>
public class XmlPaymentMeans
{
    /// <summary>
    /// Eine Kennung des Zahlungsmittels
    /// </summary>
    [XmlElement("ID", Namespace = XmlInvoiceWriter.CommonBasicComponents)]
    public Identifier? Id { get; set; }
    /// <summary>
    /// Expected or used payment means as a code. UNTDID 4461
    /// </summary>
    [XmlElement("PaymentMeansCode", Namespace = XmlInvoiceWriter.CommonBasicComponents)]
    public XmlPaymentMeansCode PaymentMeansCode { get; set; } = new();

    /// <summary>Payment means type, UNTDID 4461.</summary>
    [XmlIgnore]
    [SpecificationId("BT-81")]
    [CodeList("UNTDID_4461")]
    public string PaymentMeansTypeCode
    {
        get => PaymentMeansCode.Value;
        set => PaymentMeansCode.Value = value;
    }

    /// <summary>Payment means text on the code's name attribute.</summary>
    [XmlIgnore]
    [SpecificationId("BT-82")]
    public string? PaymentMeansText
    {
        get => PaymentMeansCode.Name;
        set => PaymentMeansCode.Name = value;
    }

    /// <summary>
    /// Remittance information identifying this payment to the seller.
    /// </summary>
    [XmlElement("PaymentID", Namespace = XmlInvoiceWriter.CommonBasicComponents)]
    [SpecificationId("BT-83")]
    public string? PaymentId { get; set; }

    /// <summary>
    /// Information about the payment card used.
    /// </summary>
    [XmlElement("CardAccount", Namespace = XmlInvoiceWriter.CommonAggregateComponents)]
    [SpecificationId("BG-18")]
    public XmlCardAccount? PaymentCardInformation { get; set; }

    /// <summary>
    /// Information about bank accounts for credit transfers.
    /// </summary>
    [XmlElement("PayeeFinancialAccount", Namespace = XmlInvoiceWriter.CommonAggregateComponents)]
    [SpecificationId("BG-17")]
    public XmlFinancialAccount? PayeeFinancialAccount { get; set; }

    /// <summary>Direct debit mandate.</summary>
    [XmlElement("PaymentMandate", Namespace = XmlInvoiceWriter.CommonAggregateComponents)]
    [SpecificationId("BG-19")]
    public XmlPaymentMandate? PaymentMandate { get; set; }
}

/// <summary>Code with optional human-readable payment means text.</summary>
public class XmlPaymentMeansCode
{
    /// <summary>Payment means code.</summary>
    [XmlText]
    public string Value { get; set; } = "30";

    /// <summary>Payment means text.</summary>
    [XmlAttribute("name")]
    public string? Name { get; set; }
}

/// <summary>Direct debit (BG-19).</summary>
public class XmlPaymentMandate
{
    /// <summary>Mandate reference.</summary>
    [XmlElement("ID", Namespace = XmlInvoiceWriter.CommonBasicComponents)]
    [SpecificationId("BT-89")]
    public Identifier Id { get; set; } = new();

    /// <summary>Debited account.</summary>
    [XmlElement("PayerFinancialAccount", Namespace = XmlInvoiceWriter.CommonAggregateComponents)]
    [SpecificationId("BT-91")]
    public XmlFinancialAccount PayerFinancialAccount { get; set; } = new();
}
