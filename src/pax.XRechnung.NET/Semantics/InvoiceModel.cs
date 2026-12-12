using pax.XRechnung.NET.Semantics;

namespace pax.XRechnung.NET;

#pragma warning disable CS1591

/// <summary>Detached business facts from a calculation or a validated document. Export checks are target-specific.</summary>
public sealed record InvoiceModel
{
    internal InvoiceModel() { }

    public string Number => Id.Content;
    public string BusinessProcessId { get; internal init; } = string.Empty;
    public Identifier Id { get; internal init; } = new();
    public DateOnly IssueDate { get; internal init; }
    public DateOnly? DueDate { get; internal init; }
    public string InvoiceTypeCode { get; internal init; } = string.Empty;
    public InvoiceValues<string> Notes { get; internal init; } = [];
    public DateOnly? TaxPointDate { get; internal init; }
    public string CurrencyCode { get; internal init; } = string.Empty;
    public string? TaxCurrencyCode { get; internal init; }
    public string? BuyerAccountingReference { get; internal init; }
    public InvoiceValues<BuyerReference> BuyerReferences { get; internal init; } = [];
    public Period? InvoicePeriod { get; internal init; }
    public OrderReference? OrderReference { get; internal init; }
    public InvoiceValues<BillingReference> BillingReferences { get; internal init; } = [];
    public DocumentId? DespatchDocumentReference { get; internal init; }
    public DocumentId? ReceiptDocumentReference { get; internal init; }
    public DocumentId? OriginatorDocumentReference { get; internal init; }
    public DocumentId? ContractDocumentReference { get; internal init; }
    public InvoiceValues<DocumentReference> Documents { get; internal init; } = [];
    public DocumentId? ProjectReference { get; internal init; }
    public InvoiceValues<AdvancePayment> AdvancePayments { get; internal init; } = [];
    public Party Seller { get; internal init; } = new();
    public Party Buyer { get; internal init; } = new();
    public PayeeParty? PayeeParty { get; internal init; }
    public TaxRepresentativeParty? TaxRepresentativeParty { get; internal init; }
    public Delivery? Delivery { get; internal init; }
    public InvoiceValues<PaymentInstruction> Payments { get; internal init; } = [];
    /// <summary>BT-83 when CII specifies a remittance reference without a payment instruction.</summary>
    public string? StandalonePaymentReference { get; internal init; }
    public PaymentTerms? PaymentTerms { get; internal init; }
    public InvoiceValues<Adjustment> Adjustments { get; internal init; } = [];
    public InvoiceValues<VatBreakdown> TaxTotals { get; internal init; } = [];
    public MonetaryTotals Totals { get; internal init; } = new();
    public InvoiceValues<InvoiceLine> Lines { get; internal init; } = [];
    public TimeOnly? IssueTime { get; internal init; }
    public InvoiceValues<EarlyPaymentDiscount> EarlyPaymentDiscounts { get; internal init; } = [];
    public InvoiceValues<ThirdPartyCharge> ThirdPartyCharges { get; internal init; } = [];
}
