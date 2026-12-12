using pax.XRechnung.NET.AnnotatedDtos;
using pax.XRechnung.NET.Invoicing;
using pax.XRechnung.NET.Semantics;

namespace pax.XRechnung.NET;

internal static class FormCalculation
{
    internal static InvoiceModelResult Failure(string path, string message) =>
        new(null, [new InvoiceDiagnostic("INV-CALCULATION", path, message) { Stage = InvoiceStage.Semantic }]);

    internal static InvoiceModelResult Calculate(InvoiceAnnotationDto data, InvoiceForm<InvoiceAnnotationDto>? form)
    {
        if (form is { IsLossless: false })
            return Failure("$", "The form cannot fully represent the imported invoice. Recalculation would lose declarations.");
        if (data.AdvancePayments.Count > 0 || data.TaxCurrencyCode != null || data.LegalMonetaryTotal?.PayableRoundingAmount != null)
            return Failure("Totals", "Recalculation does not support individual advances, accounting VAT or payable rounding.");
        if (form != null && (data.DocumentCurrencyCode != form.Original.CurrencyCode ||
            data.LegalMonetaryTotal?.PrepaidAmount?.Value != form.Original.Totals.PrepaidAmount?.Value))
            return Failure("Totals", "Reconcile a currency or prepayment change explicitly.");
        try
        {
            var fields = UblMapper.FromXml(new InvoiceAnnotationMapper().MapFields(data, includeTotals: false));
            var reason = data.ExemptionReason;
            if (form == null && data is { GlobalTaxCategory: "S", GlobalTax: 0 })
                reason = InvoiceAnnotationMapper.SmallBusinessReason;
            if (form != null)
            {
                var exempt = form.Original.TaxTotals.SelectMany(t => t.Subtotals)
                    .SingleOrDefault(t => t.TaxCategory.Id.Content == "E")?.TaxCategory;
                if (exempt?.ExemptionReasonCode != null)
                    return Failure("TaxTotals", "Reconcile a coded exemption explicitly.");
                reason = exempt?.ExemptionReason;
            }
            var draft = new InvoiceDraft
            {
                Number = fields.Number, IssueDate = fields.IssueDate, DueDate = fields.DueDate,
                CurrencyCode = fields.CurrencyCode, Seller = Party(fields.Seller), Buyer = Party(fields.Buyer),
                PrepaidAmount = form?.Original.Totals.PrepaidAmount?.Value
            };
            draft.BuyerReferences.AddRange(fields.BuyerReferences);
            if (form != null && !form.BuyerReferences.SequenceEqual(form.Original.BuyerReferences))
            {
                if (!fields.BuyerReferences.Equals(form.Original.BuyerReferences))
                    return Failure("BuyerReferences", "Use either the scalar or the reference collection.");
                draft.BuyerReferences.Clear();
                draft.BuyerReferences.AddRange(form.BuyerReferences);
            }

            foreach (var adjustment in fields.Adjustments)
                draft.DocumentAdjustments.Add(Adjustment(adjustment, fields.CurrencyCode, reason));
            foreach (var line in fields.Lines)
            {
                if (line.PriceDetails.PriceBaseQuantity is { Value: not 1m } || line.PriceDetails.AllowanceCharge != null ||
                    line.PriceDetails.GrossPrice != null)
                    return Failure($"Lines[{line.Id.Content}]", "Reconcile price bases, discounts and independent gross prices explicitly.");
                var input = new InvoiceLineDraft
                {
                    Id = line.Id.Content, Name = line.Item.Name, Quantity = line.InvoicedQuantity.Value,
                    UnitCode = line.InvoicedQuantity.UnitCode ?? "", UnitPrice = line.PriceDetails.PriceAmount.Value,
                    Vat = Vat(line.Item.ClassifiedTaxCategory, reason)
                };
                foreach (var adjustment in line.Allowances)
                    input.Adjustments.Add(Adjustment(adjustment, fields.CurrencyCode, reason));
                draft.Lines.Add(input);
            }
            var calculation = draft.Calculate();
            if (calculation.Model is not { } computed) return calculation;
            // Keep the form's complete non-financial data, including the original product and party identifiers.
            return new(fields with
            {
                BuyerReferences = computed.BuyerReferences,
                Totals = computed.Totals, TaxTotals = computed.TaxTotals,
                Lines = fields.Lines.Select((l, i) => l with
                {
                    LineExtensionAmount = computed.Lines[i].LineExtensionAmount
                }).ToInvoiceValues()
            }, []);
        }
        catch (Exception ex) when (ex is ArithmeticException or InvalidOperationException or NotSupportedException or ArgumentException)
        {
            return Failure("$", ex.Message);
        }
    }

    private static InvoiceParty Party(Party party) => new()
    {
        Name = party.LegalEntity.RegistrationName,
        Street = party.PostalAddress.StreetName ?? "",
        City = party.PostalAddress.City ?? "",
        Postcode = party.PostalAddress.PostCode ?? "",
        CountryCode = party.PostalAddress.Country.IdentificationCode
    };

    private static InvoiceVat Vat(TaxCategory tax, string? reason) => tax.TaxScheme.Id.Content == "VAT" && tax.Percent is { } rate
        ? new() { CategoryCode = tax.Id.Content, Rate = rate, ExemptionReason = tax.Id.Content == "E" ? reason : null }
        : throw new NotSupportedException("Supply an explicit VAT category and rate.");

    private static InvoiceAdjustmentInput Adjustment(Adjustment adjustment, string currency, string? reason)
    {
        if (adjustment.AllowanceAmount.CurrencyCode != currency || adjustment.AllowancePercentage != null ||
            adjustment.AllowanceBaseAmount != null)
            throw new NotSupportedException("Only fixed adjustments in invoice currency can be recalculated.");
        return new()
        {
            IsCharge = adjustment.ChargeIndicator, Reason = adjustment.AllowanceReason ?? adjustment.AllowanceReasonCode ?? "",
            Amount = adjustment.AllowanceAmount.Value, Vat = adjustment.TaxCategory == null ? null : Vat(adjustment.TaxCategory, reason)
        };
    }
}
