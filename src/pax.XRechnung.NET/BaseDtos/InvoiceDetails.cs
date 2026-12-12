using pax.XRechnung.NET.XmlModels;

namespace pax.XRechnung.NET.BaseDtos;

/// <summary>Header and declared totals shared by the default and annotated DTOs.</summary>
public abstract class InvoiceDetails
{
    /// <summary>BT-120 for new invoices with exempt VAT. Imports keep the declared breakdown.</summary>
    [System.Text.Json.Serialization.JsonIgnore(Condition = System.Text.Json.Serialization.JsonIgnoreCondition.WhenWritingNull)]
    public string? ExemptionReason { get; set; }

    /// <summary>True when the imported invoice had no BG-16. Older JSON retains its payment instruction.</summary>
    public bool OmitPaymentInstructions { get; set; }

    /// <summary>Extended CII advance payments.</summary>
    public List<XmlAdvancePayment> AdvancePayments { get; set; } = [];

    /// <summary>Specification identifier.</summary>
    public string CustomizationId { get; set; } = "urn:cen.eu:en16931:2017#compliant#urn:xeinkauf.de:kosit:xrechnung_3.0";

    /// <summary>Business process identifier.</summary>
    public string ProfileId { get; set; } = "urn:fdc:peppol.eu:2017:poacc:billing:01:1.0";

    /// <summary>Notes following the first Note, including subject prefixes.</summary>
    public List<string> AdditionalNotes { get; set; } = [];

    /// <summary>VAT accounting currency.</summary>
    public string? TaxCurrencyCode { get; set; }

    /// <summary>VAT date.</summary>
    public XmlDate? TaxPointDate { get; set; }

    /// <summary>Buyer accounting reference.</summary>
    public string? BuyerAccountingReference { get; set; }

    /// <summary>Invoice period and VAT date code.</summary>
    public XmlPeriod? InvoicePeriod { get; set; }

    /// <summary>Purchase and sales orders.</summary>
    public XmlOrderReference? OrderReference { get; set; }

    /// <summary>Preceding invoices.</summary>
    public List<XmlBillingReference> BillingReferences { get; set; } = [];

    /// <summary>Despatch advice.</summary>
    public XmlReference? DespatchDocumentReference { get; set; }

    /// <summary>Receiving advice.</summary>
    public XmlReference? ReceiptDocumentReference { get; set; }

    /// <summary>Tender or lot.</summary>
    public XmlReference? OriginatorDocumentReference { get; set; }

    /// <summary>Contract.</summary>
    public XmlReference? ContractDocumentReference { get; set; }

    /// <summary>Project.</summary>
    public XmlReference? ProjectReference { get; set; }

    /// <summary>Payee.</summary>
    public XmlPayeeParty? PayeeParty { get; set; }

    /// <summary>Seller tax representative.</summary>
    public XmlTaxRepresentativeParty? TaxRepresentativeParty { get; set; }

    /// <summary>Delivery details.</summary>
    public XmlDelivery? Delivery { get; set; }

    /// <summary>Payment instructions following PaymentMeans.</summary>
    public List<XmlPaymentMeans> AdditionalPaymentMeans { get; set; } = [];

    /// <summary>Document allowances and charges.</summary>
    public List<XmlAllowanceCharge> AllowanceCharges { get; set; } = [];

    /// <summary>Balance due, kept in sync with the declared monetary total when present.</summary>
    public decimal PayableAmount
    {
        get => LegalMonetaryTotal?.PayableAmount.Value ?? field;
        set
        {
            field = value;
            if (LegalMonetaryTotal is not null)
                LegalMonetaryTotal.PayableAmount.Value = value;
        }
    }

    /// <summary>Declared VAT totals in both currencies, with all subtotals.</summary>
    public List<XmlVatBreakdown> TaxTotals { get; set; } = [];

    /// <summary>Declared amounts including prepayment, rounding and payable. These take precedence over calculation.</summary>
    public XmlMonetaryTotal? LegalMonetaryTotal { get; set; }
}

/// <summary>Party details shared by seller and buyer.</summary>
public abstract class PartyDetails
{
    /// <summary>Electronic address and EAS scheme. Defaults to contact email for new DTOs.</summary>
    public XmlEndpointId? EndpointId { get; set; }

    /// <summary>Party and SEPA creditor IDs.</summary>
    public List<XmlPartyIdentificationType> Identifiers { get; set; } = [];

    /// <summary>Contact point, independent of the trading name.</summary>
    public string? ContactName { get; set; }

    /// <summary>Second address line.</summary>
    public string? AdditionalStreetName { get; set; }

    /// <summary>Third address line.</summary>
    public string? AddressLine { get; set; }

    /// <summary>Country subdivision.</summary>
    public string? CountrySubentity { get; set; }

    /// <summary>Scheme of the legal registration number.</summary>
    public string? CompanyIdScheme { get; set; }

    /// <summary>Additional legal information.</summary>
    public string? CompanyLegalForm { get; set; }

    /// <summary>All tax registrations. TaxId is the VAT registration.</summary>
    public List<XmlPartyTaxScheme> PartyTaxSchemes { get; set; } = [];

    /// <summary>VAT identifier. Other tax registrations are independent.</summary>
    public string TaxId
    {
        get => VatRegistration?.CompanyId ?? string.Empty;
        set
        {
            if (VatRegistration is { } vat)
            {
                if (string.IsNullOrEmpty(value)) PartyTaxSchemes.Remove(vat);
                else vat.CompanyId = value;
            }
            else if (!string.IsNullOrEmpty(value))
                PartyTaxSchemes.Add(new() { CompanyId = value, TaxScheme = new() { Id = new() { Content = "VAT" } } });
        }
    }

    private XmlPartyTaxScheme? VatRegistration => PartyTaxSchemes.FirstOrDefault(t =>
        string.Equals(t.TaxScheme.Id.Content, "VAT", StringComparison.OrdinalIgnoreCase));
}

/// <summary>Payment instruction details.</summary>
public abstract class PaymentDetails
{
    /// <summary>True for a proprietary CII creditor account number.</summary>
    public bool IsProprietary { get; set; }

    /// <summary>Payment means text.</summary>
    public string? PaymentMeansText { get; set; }

    /// <summary>Remittance information.</summary>
    public string? PaymentId { get; set; }

    /// <summary>Payment card details.</summary>
    public XmlCardAccount? PaymentCardInformation { get; set; }

    /// <summary>Direct debit mandate and payer account.</summary>
    public XmlPaymentMandate? PaymentMandate { get; set; }
}

/// <summary>Supporting document or invoiced object.</summary>
public abstract class DocumentReferenceDetails
{
    /// <summary>Reference identifier scheme.</summary>
    public string? SchemeIdentifier { get; set; }

    /// <summary>130 for an invoiced object.</summary>
    public string? DocumentTypeCode { get; set; }

    /// <summary>External attachment, independent of embedded data.</summary>
    public XmlExternalReference? ExternalReference { get; set; }
}

/// <summary>Exact line values and item details.</summary>
public abstract class InvoiceLineDetails
{
    /// <summary>Invoiced quantity shared with the DTO's Quantity property.</summary>
    public decimal ExactQuantity
    {
        get;
        set
        {
            if (field != value) LineExtensionAmount = null;
            field = value;
        }
    }

    /// <summary>Net price shared with the DTO's UnitPrice property.</summary>
    public decimal ExactUnitPrice
    {
        get;
        set
        {
            if (field != value) LineExtensionAmount = null;
            field = value;
        }
    }

    /// <summary>Declared line net amount. If absent, calculated from price, quantity, base and adjustments.</summary>
    public decimal? LineExtensionAmount { get; set; }

    /// <summary>Quantity to which the net price applies.</summary>
    public Quantity? PriceBaseQuantity { get; set; }

    /// <summary>Gross price and discount already reflected in the net price.</summary>
    public XmlAllowanceCharge? PriceDiscount { get; set; }

    /// <summary>CII gross price when supplied without a discount.</summary>
    public Amount? GrossPrice { get; set; }

    /// <summary>Line allowances and charges.</summary>
    public List<XmlAllowanceCharge> Allowances { get; set; } = [];

    /// <summary>Line VAT, including a possibly absent rate.</summary>
    public XmlTaxCategory? ClassifiedTaxCategory { get; set; }

    /// <summary>Buyer accounting reference.</summary>
    public string? BuyerAccountingReference { get; set; }

    /// <summary>Purchase order line.</summary>
    public XmlOrderLineReference? OrderLineReference { get; set; }

    /// <summary>Line object reference.</summary>
    public XmlAdditionalDocumentReference? DocumentReference { get; set; }

    /// <summary>Seller item identifier.</summary>
    public XmlItemIdentification? SellersIdentifier { get; set; }

    /// <summary>Buyer item identifier.</summary>
    public XmlItemIdentification? BuyersIdentifier { get; set; }

    /// <summary>Standard item identifier with scheme.</summary>
    public XmlItemIdentification? StandardIdentifier { get; set; }

    /// <summary>Item country of origin.</summary>
    public XmlCountry? CountryOfOrigin { get; set; }

    /// <summary>Item classifications.</summary>
    public List<XmlCommodityClassification> CommodityClassifications { get; set; } = [];

    /// <summary>Item attributes.</summary>
    public List<XmlItemAttributes> Attributes { get; set; } = [];

    /// <summary>Net amount as declared or calculated.</summary>
    public decimal NetAmount => LineExtensionAmount ??
        InvoiceMapperUtils.RoundAmount(ExactQuantity * ExactUnitPrice / (PriceBaseQuantity?.Value ?? 1m))
        + Allowances.Sum(a => a.ChargeIndicator ? a.AllowanceAmount.Value : -a.AllowanceAmount.Value);
}
