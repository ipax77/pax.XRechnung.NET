using pax.XRechnung.NET.Semantics;

namespace pax.XRechnung.NET.Invoicing;

#pragma warning disable CS1591

/// <summary>Mutable input for a new invoice. Imported amounts belong to the original snapshot.</summary>
public sealed class InvoiceDraft
{
    public string Number { get; set; } = string.Empty;
    public DateOnly? IssueDate { get; set; }
    public TimeOnly? IssueTime { get; set; }
    public DateOnly? DueDate { get; set; }
    public string CurrencyCode { get; set; } = string.Empty;
    public InvoiceParty Seller { get; set; } = new();
    public InvoiceParty Buyer { get; set; } = new();
    public InvoicePayment? Payment { get; set; }
    public decimal? PrepaidAmount { get; set; }
    public string? Note { get; set; }
    public string? PaymentTerms { get; set; }
    public OrderReference? OrderReference { get; set; }
    public Delivery? Delivery { get; set; }
    public List<BuyerReference> BuyerReferences { get; } = [];
    public List<InvoiceLineDraft> Lines { get; } = [];
    public List<InvoiceAdjustmentInput> DocumentAdjustments { get; } = [];
    public List<DocumentReference> Documents { get; } = [];
    public List<EarlyPaymentDiscount> EarlyPaymentDiscounts { get; } = [];
    public List<ThirdPartyCharge> ThirdPartyCharges { get; } = [];

    public InvoiceModelResult Calculate()
    {
        var errors = new List<InvoiceDiagnostic>();
        if (Payment != null && string.IsNullOrWhiteSpace(Payment.Iban))
            errors.Add(new("INV-IBAN", "Payment.Iban", "Provide a transfer account or omit the payment."));
        if (PrepaidAmount is decimal paid && (paid < 0 || paid > InvoiceCalculator.MaxMonetaryAmount || decimal.Round(paid, 2) != paid))
            errors.Add(new("INV-PREPAID", nameof(PrepaidAmount), "Supply a nonnegative amount in cents within the supported range."));
        for (int i = 0; i < BuyerReferences.Count; i++)
            if (string.IsNullOrWhiteSpace(BuyerReferences[i]?.Value))
                errors.Add(new("INV-REQUIRED", $"BuyerReferences[{i}]", "Supply a reference or remove the empty entry.") { Term = "BT-10" });
        for (int i = 0; i < Lines.Count; i++)
        {
            if (Lines[i]?.Quantity == null)
                errors.Add(new("INV-REQUIRED", $"Lines[{i}].Quantity", "Supply the quantity.") { Term = "BT-129" });
            if (Lines[i]?.UnitPrice == null)
                errors.Add(new("INV-REQUIRED", $"Lines[{i}].UnitPrice", "Supply the unit price.") { Term = "BT-146" });
        }
        for (int i = 0; i < EarlyPaymentDiscounts.Count; i++)
            if (EarlyPaymentDiscounts[i] is not { EndDate: var end } discount || end == default ||
                discount.Percent == null && discount.Amount == null)
                errors.Add(new("INV-DISCOUNT", $"EarlyPaymentDiscounts[{i}]", "Supply an end date and discount amount or percentage.")
                    { Term = "BG-35" });
        for (int i = 0; i < ThirdPartyCharges.Count; i++)
            if (ThirdPartyCharges[i] is not { } charge || string.IsNullOrWhiteSpace(charge.Description) ||
                decimal.Round(charge.Amount, 2) != charge.Amount)
                errors.Add(new("INV-CHARGE", $"ThirdPartyCharges[{i}]", "Supply a description and an amount with at most two fractional digits.")
                    { Term = "BG-34" });
        if (errors.Count > 0) return new(null, errors);

        var input = new InvoiceInput
        {
            Number = Number, IssueDate = IssueDate.GetValueOrDefault(), DueDate = DueDate.GetValueOrDefault(),
            CurrencyCode = CurrencyCode, Note = Note, PaymentTerms = PaymentTerms,
            Seller = Seller, Buyer = Buyer, Payment = Payment ?? new(),
            DocumentAdjustments = DocumentAdjustments,
            Lines = Lines.Select(line => new InvoiceLineInput
            {
                Id = line.Id, Name = line.Name, Description = line.Description, UnitCode = line.UnitCode,
                Quantity = line.Quantity!.Value, UnitPrice = line.UnitPrice!.Value, Vat = line.Vat,
                Adjustments = line.Adjustments
            }).ToArray()
        };
        var calculated = InvoiceCalculator.CalculateCore(input, legacy: false);
        if (calculated.Invoice is null) return new(null, calculated.Diagnostics);
        var model = calculated.Invoice.ToModel();
        var totals = model.Totals;
        try
        {
            // XRechnung 4.0 preview BG-34 affects the balance only, never the VAT basis.
            decimal balance = totals.TaxInclusiveAmount.Value - (PrepaidAmount ?? 0m) + ThirdPartyCharges.Sum(c => c.Amount);
            totals = totals with
            {
                PrepaidAmount = PrepaidAmount is decimal prepaid ? new() { Value = prepaid, CurrencyCode = CurrencyCode } : null,
                PayableAmount = totals.PayableAmount with { Value = balance }
            };
        }
        catch (OverflowException)
        {
            return new(null, [new InvoiceDiagnostic("INV-OVERFLOW", "Totals", "Balance exceeds decimal capacity.")
                { Stage = InvoiceStage.Semantic, Term = "BT-115" }]);
        }
        return new(model with
        {
            DueDate = DueDate, IssueTime = IssueTime, Totals = totals,
            BuyerReferences = BuyerReferences.ToInvoiceValues(), Documents = Documents.ToInvoiceValues(),
            OrderReference = OrderReference, Delivery = Delivery,
            EarlyPaymentDiscounts = EarlyPaymentDiscounts.ToInvoiceValues(),
            ThirdPartyCharges = ThirdPartyCharges.ToInvoiceValues(),
            Lines = model.Lines.Select((line, i) => line with
            {
                PurchaseOrderId = Lines[i].PurchaseOrderId, Delivery = Lines[i].Delivery,
                VatInclusiveUnitPrice = Lines[i].VatInclusiveUnitPrice
            }).ToInvoiceValues()
        }, []);
    }

    /// <summary>Calculate once and validate the generated XML for the chosen target.</summary>
    public InvoiceExportResult Export(InvoiceTarget target)
    {
        ArgumentNullException.ThrowIfNull(target);
        var result = Calculate();
        return result.Model is { } model ? InvoiceWriter.Export(model, target) : new(target, null, result.Diagnostics);
    }
}

public sealed class InvoiceLineDraft
{
    public string Id { get; set; } = string.Empty;
    public string Name { get; set; } = string.Empty;
    public string? Description { get; set; }
    public decimal? Quantity { get; set; }
    public string UnitCode { get; set; } = string.Empty;
    public decimal? UnitPrice { get; set; }
    public decimal? VatInclusiveUnitPrice { get; set; }
    public InvoiceVat Vat { get; set; } = new();
    public List<InvoiceAdjustmentInput> Adjustments { get; } = [];
    public string? PurchaseOrderId { get; set; }
    public Delivery? Delivery { get; set; }
}
