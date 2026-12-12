using pax.XRechnung.NET.Attributes;
using System.Xml;
using System.Xml.Serialization;

namespace pax.XRechnung.NET.XmlModels;

/// <summary>
/// Das Wurzelelement INVOICE
/// </summary>
[XmlRoot(ElementName = "Invoice", Namespace = XmlInvoiceWriter.InvoiceSchema)]
public class XmlInvoice : UblInvoiceXml
{
    /// <summary>Individual advance payments from the Extended profile.</summary>
    [XmlIgnore]
    public List<XmlAdvancePayment> AdvancePayments { get; set; } = [];
}

/// <summary>UBL Invoice syntax. CII-only declarations remain on the compatibility type.</summary>
[XmlRoot("Invoice", Namespace = XmlInvoiceWriter.InvoiceSchema)]
public class UblInvoiceXml
{
    /// <summary>
    /// CustomizationID
    /// </summary>
    [XmlElement("CustomizationID", Namespace = XmlInvoiceWriter.CommonBasicComponents)]
    [SpecificationId("BT-24")]
    public string CustomizationId { get; set; } = "urn:cen.eu:en16931:2017#compliant#urn:xeinkauf.de:kosit:xrechnung_3.0";
    /// <summary>
    /// ProfileID
    /// </summary>
    [XmlElement("ProfileID", Namespace = XmlInvoiceWriter.CommonBasicComponents)]
    [SpecificationId("BT-23")]
    public string ProfileId { get; set; } = "urn:fdc:peppol.eu:2017:poacc:billing:01:1.0";
    /// <summary>
    ///  Eine eindeutige Kennung der Rechnung, die diese im System des Verkäufers identifiziert.
    /// </summary>
    [XmlElement("ID", Namespace = XmlInvoiceWriter.CommonBasicComponents)]
    [SpecificationId("BT-1")]
    public Identifier Id { get; set; } = new();
    /// <summary>
    /// Das Datum, an dem die Rechnung ausgestellt wurde
    /// </summary>
    [XmlElement(Namespace = XmlInvoiceWriter.CommonBasicComponents)]
    [SpecificationId("BT-2")]
    public XmlDate IssueDate { get; set; } = new();
    /// <summary>
    /// Das Fälligkeitsdatum des Rechnungsbetrages
    /// </summary>
    [XmlElement(Namespace = XmlInvoiceWriter.CommonBasicComponents)]
    [SpecificationId("BT-9")]
    public XmlDate? DueDate { get; set; }
    /// <summary>
    /// Ein Code, der den Funktionstyp der Rechnung angibt.
    ///   Anmerkung: Der Rechnungstyp muss gemäß UNTDID 1001, spezifiziert werden.
    ///   Folgende Codes aus der Codeliste sollen verwendet werden:
    ///     • 326 (Partial invoice)
    ///     • 380 (Commercial invoice)
    ///     • 384 (Corrected invoice)
    ///     • 389 (Self-billed invoice)
    ///     • 381 (Credit note)
    ///     • 875 (Partial construction invoice)
    ///     • 876 (Partial final construction invoice)
    ///     • 877 (Final construction invoice)
    /// </summary>
    [XmlElement(Namespace = XmlInvoiceWriter.CommonBasicComponents)]
    [SpecificationId("BT-3")]
    [CodeList("UNTDID_1001")]
    public string InvoiceTypeCode { get; set; } = "380";
    /// <summary>Invoice notes including any #subject# prefixes (BT-21 and BT-22).</summary>
    [XmlElement("Note", Namespace = XmlInvoiceWriter.CommonBasicComponents)]
    [SpecificationId("BG-1")]
    public List<string> Notes { get; set; } = [];

    /// <summary>First invoice note. Other notes are retained on replacement.</summary>
    [XmlIgnore]
    public string? Note
    {
        get => Notes.FirstOrDefault();
        set
        {
            if (Notes.Count > 0) Notes.RemoveAt(0);
            if (value is not null) Notes.Insert(0, value);
        }
    }

    /// <summary>VAT tax point date.</summary>
    [XmlElement("TaxPointDate", Namespace = XmlInvoiceWriter.CommonBasicComponents)]
    [SpecificationId("BT-7")]
    public XmlDate? TaxPointDate { get; set; }

    /// <summary>
    /// Die Währung, in der alle Rechnungsbeträge angegeben werden, ausgenommen ist der Umsatzsteuer-Gesamtbetrag,
    /// der in der Abrechnungswährung anzugeben ist
    /// </summary>
    [XmlElement(Namespace = XmlInvoiceWriter.CommonBasicComponents)]
    [SpecificationId("BT-5")]
    [CodeList("Currency_Codes")]
    public string DocumentCurrencyCode { get; set; } = string.Empty;

    /// <summary>Accounting currency for VAT.</summary>
    [XmlElement("TaxCurrencyCode", Namespace = XmlInvoiceWriter.CommonBasicComponents)]
    [SpecificationId("BT-6")]
    public string? TaxCurrencyCode { get; set; }

    /// <summary>Buyer accounting reference.</summary>
    [XmlElement("AccountingCost", Namespace = XmlInvoiceWriter.CommonBasicComponents)]
    [SpecificationId("BT-19")]
    public string? BuyerAccountingReference { get; set; }

    /// <summary>
    /// Ein vom Erwerber zugewiesener und für interne Lenkungszwecke benutzter Bezeichner
    /// </summary>
    [XmlElement(Namespace = XmlInvoiceWriter.CommonBasicComponents)]
    [SpecificationId("BT-10")]
    public string BuyerReference { get; set; } = string.Empty;

    /// <summary>Invoice period and VAT date code.</summary>
    [XmlElement("InvoicePeriod", Namespace = XmlInvoiceWriter.CommonAggregateComponents)]
    [SpecificationId("BG-14")]
    public XmlPeriod? InvoicePeriod { get; set; }

    /// <summary>Purchase and sales orders.</summary>
    [XmlElement("OrderReference", Namespace = XmlInvoiceWriter.CommonAggregateComponents)]
    public XmlOrderReference? OrderReference { get; set; }

    /// <summary>Preceding invoices.</summary>
    [XmlElement("BillingReference", Namespace = XmlInvoiceWriter.CommonAggregateComponents)]
    [SpecificationId("BG-3")]
    public List<XmlBillingReference> BillingReferences { get; set; } = [];

    /// <summary>Despatch advice.</summary>
    [XmlElement("DespatchDocumentReference", Namespace = XmlInvoiceWriter.CommonAggregateComponents)]
    [SpecificationId("BT-16")]
    public XmlReference? DespatchDocumentReference { get; set; }

    /// <summary>Receiving advice.</summary>
    [XmlElement("ReceiptDocumentReference", Namespace = XmlInvoiceWriter.CommonAggregateComponents)]
    [SpecificationId("BT-15")]
    public XmlReference? ReceiptDocumentReference { get; set; }

    /// <summary>Tender or lot.</summary>
    [XmlElement("OriginatorDocumentReference", Namespace = XmlInvoiceWriter.CommonAggregateComponents)]
    [SpecificationId("BT-17")]
    public XmlReference? OriginatorDocumentReference { get; set; }

    /// <summary>Contract.</summary>
    [XmlElement("ContractDocumentReference", Namespace = XmlInvoiceWriter.CommonAggregateComponents)]
    [SpecificationId("BT-12")]
    public XmlReference? ContractDocumentReference { get; set; }


    /// <summary>
    ///  Eine Gruppe von Informationselementen mit Informationen über rechnungsbegründende Unterlagen, 
    ///  die Belege für die in der Rechnung gestellten Ansprüche enthalten.
    /// </summary>
    [XmlElement("AdditionalDocumentReference", Namespace = XmlInvoiceWriter.CommonAggregateComponents)]
    [SpecificationId("BG-24")]
    public List<XmlAdditionalDocumentReference> AdditionalDocumentReferences { get; set; } = [];

    /// <summary>Project.</summary>
    [XmlElement("ProjectReference", Namespace = XmlInvoiceWriter.CommonAggregateComponents)]
    [SpecificationId("BT-11")]
    public XmlReference? ProjectReference { get; set; }

    /// <summary>Invoiced object (BT-18), distinct from supporting documents.</summary>
    [XmlIgnore]
    [SpecificationId("BT-18")]
    public Identifier? ObjectIdentifier
    {
        get => AdditionalDocumentReferences.FirstOrDefault(r => r.DocumentTypeCode == "130")?.Id;
        set
        {
            var reference = AdditionalDocumentReferences.FirstOrDefault(r => r.DocumentTypeCode == "130");
            if (value is null)
            {
                if (reference is not null) AdditionalDocumentReferences.Remove(reference);
            }
            else if (reference is null)
                AdditionalDocumentReferences.Add(new() { Id = value, DocumentTypeCode = "130" });
            else
                reference.Id = value;
        }
    }

    /// <summary>
    /// Eine Gruppe von Informationselementen, die Informationen über den Verkäufer enthalten.
    /// </summary>
    [XmlElement("AccountingSupplierParty", Namespace = XmlInvoiceWriter.CommonAggregateComponents)]
    [SpecificationId("BG-4")]
    public XmlSellerParty SellerParty { get; set; } = new();
    /// <summary>
    /// Eine Gruppe von Informationselementen, die Informationen über den Erwerber enthalten.
    /// </summary>
    [XmlElement("AccountingCustomerParty", Namespace = XmlInvoiceWriter.CommonAggregateComponents)]
    [SpecificationId("BG-7")]
    public XmlBuyerParty BuyerParty { get; set; } = new();

    /// <summary>Payee.</summary>
    [XmlElement("PayeeParty", Namespace = XmlInvoiceWriter.CommonAggregateComponents)]
    [SpecificationId("BG-10")]
    public XmlPayeeParty? PayeeParty { get; set; }

    /// <summary>Seller tax representative.</summary>
    [XmlElement("TaxRepresentativeParty", Namespace = XmlInvoiceWriter.CommonAggregateComponents)]
    [SpecificationId("BG-11")]
    public XmlTaxRepresentativeParty? TaxRepresentativeParty { get; set; }

    /// <summary>Delivery details.</summary>
    [XmlElement("Delivery", Namespace = XmlInvoiceWriter.CommonAggregateComponents)]
    [SpecificationId("BG-13")]
    public XmlDelivery? Delivery { get; set; }

    /// <summary>Payment instructions, one per transfer account.</summary>
    [XmlElement("PaymentMeans", Namespace = XmlInvoiceWriter.CommonAggregateComponents)]
    [SpecificationId("BG-16")]
    public List<XmlPaymentMeans> PaymentInstructions { get; set; } = [];

    /// <summary>First payment instruction. Creates one on first access.</summary>
    [XmlIgnore]
    public XmlPaymentMeans PaymentMeans
    {
        get
        {
            if (PaymentInstructions.Count == 0) PaymentInstructions.Add(new());
            return PaymentInstructions[0];
        }
        set
        {
            if (PaymentInstructions.Count == 0) PaymentInstructions.Add(value);
            else PaymentInstructions[0] = value;
        }
    }

    /// <summary>
    /// Payment terms
    /// </summary>
    [XmlElement(Namespace = XmlInvoiceWriter.CommonAggregateComponents)]
    public XmlPaymentTerms? PaymentTerms { get; set; }
    /// <summary>
    /// Fixed document-level allowances and charges, including their VAT categories.
    /// </summary>
    [XmlElement("AllowanceCharge", Namespace = XmlInvoiceWriter.CommonAggregateComponents)]
    public List<XmlAllowanceCharge> AllowanceCharges { get; set; } = [];
    /// <summary>VAT totals in invoice currency and optionally accounting currency (BT-110, BT-111).</summary>
    [XmlElement("TaxTotal", Namespace = XmlInvoiceWriter.CommonAggregateComponents)]
    public List<XmlVatBreakdown> TaxTotals { get; set; } = [];

    private int DocumentTaxIndex => Math.Max(0, TaxTotals.FindIndex(t => t.TaxAmount.CurrencyID == DocumentCurrencyCode));

    /// <summary>VAT total in document currency. Creates one on first access.</summary>
    [XmlIgnore]
    public XmlVatBreakdown TaxTotal
    {
        get
        {
            if (TaxTotals.Count == 0) TaxTotals.Add(new());
            return TaxTotals[DocumentTaxIndex];
        }
        set
        {
            if (TaxTotals.Count == 0) TaxTotals.Add(value);
            else TaxTotals[DocumentTaxIndex] = value;
        }
    }

    /// <summary>
    /// Eine Gruppe von Informationselementen, die die monetären Gesamtbeträge der Rechnung enthalten.
    /// </summary>
    [XmlElement(Namespace = XmlInvoiceWriter.CommonAggregateComponents)]
    [SpecificationId("BG-22")]
    public XmlMonetaryTotal LegalMonetaryTotal { get; set; } = new();
    /// <summary>
    ///  Eine Gruppe von Informationselementen, die Informationen über einzelne Rechnungspositionen enthalten.
    /// </summary>
    [XmlElement("InvoiceLine", Namespace = XmlInvoiceWriter.CommonAggregateComponents)]
    [SpecificationId("BG-25")]
    public List<XmlInvoiceLine> InvoiceLines { get; set; } = [];
}

/// <summary>
/// Payment terms
/// </summary>
public class XmlPaymentTerms
{
    /// <summary>
    /// Note
    /// </summary>
    [XmlElement(Namespace = XmlInvoiceWriter.CommonBasicComponents)]
    [SpecificationId("BT-20")]
    public string Note { get; set; } = string.Empty;
}
