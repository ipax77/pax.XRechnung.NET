using pax.XRechnung.NET.Invoicing;

namespace pax.XRechnung.NET.Semantics;

/// <summary>Check declarations without invoking a calculator or applying a syntax binding.</summary>
internal static class InvoiceReconciliation
{
    internal static void Check(InvoiceModel invoice, Action<string, string> report)
    {
        var bases = new Dictionary<(string Code, decimal? Rate), decimal>();
        // Outside-scope lines omit the VAT rate. A breakdown may spell that same rate as zero.
        static (string, decimal?) VatKey(TaxCategory category) =>
            (category.Id.Content, category.Id.Content == "O" ? category.Percent ?? 0m : category.Percent);
        void Currency(string path, params Amount?[] amounts)
        {
            if (amounts.Any(a => a != null && a.CurrencyCode != invoice.CurrencyCode))
                report(path, "Amount currency differs from the invoice currency.");
        }
        void AddBasis(string path, TaxCategory? category, decimal value)
        {
            if (category is null || category.TaxScheme.Id.Content != "VAT" || string.IsNullOrEmpty(category.Id.Content))
            {
                report(path, "An explicit VAT category is required.");
                return;
            }
            var key = VatKey(category);
            bases[key] = bases.GetValueOrDefault(key) + value;
        }
        foreach (var line in invoice.Lines)
        {
            var path = $"BG-25[{line.Id.Content}]";
            var price = line.PriceDetails;
            var discount = price.AllowanceCharge;
            var basis = price.PriceBaseQuantity?.Value ?? 1m;
            Currency(path, line.LineExtensionAmount, price.PriceAmount, price.GrossPrice,
                discount?.AllowanceAmount, discount?.AllowanceBaseAmount);
            if (basis <= 0 || (price.PriceBaseQuantity?.UnitCode is { } unit && unit != line.InvoicedQuantity.UnitCode))
            {
                report(path, "Price base must be positive and use the invoiced unit.");
                continue;
            }
            if (discount != null && (discount.ChargeIndicator || discount.TaxCategory != null ||
                price.GrossPrice != null || discount.AllowanceBaseAmount is not { } grossPrice ||
                ExactInvoiceAmount.FromDecimal(grossPrice.Value).Add(-discount.AllowanceAmount.Value).CompareTo(price.PriceAmount.Value) != 0))
                report(path, FormattableString.Invariant($"Conflicting BT-148 gross {discount.AllowanceBaseAmount?.Value}, BT-147 discount {discount.AllowanceAmount.Value}, BT-146 net {price.PriceAmount.Value}."));

            var net = ExactInvoiceAmount.Multiply(line.InvoicedQuantity.Value, price.PriceAmount.Value).RoundToCents(basis);
            foreach (var adjustment in line.Allowances)
            {
                Currency(path, adjustment.AllowanceAmount, adjustment.AllowanceBaseAmount);
                if (adjustment.TaxCategory != null)
                    report(path, "Line adjustments inherit the line VAT category.");
                net += adjustment.ChargeIndicator ? adjustment.AllowanceAmount.Value : -adjustment.AllowanceAmount.Value;
            }
            if (net != line.LineExtensionAmount.Value)
                report(path, FormattableString.Invariant($"BT-131 declared {line.LineExtensionAmount.Value}, expected {net} from BT-129 quantity {line.InvoicedQuantity.Value}, BT-146 price {price.PriceAmount.Value}, BT-149 base {basis} and line adjustments."));
            AddBasis(path, line.Item.ClassifiedTaxCategory, line.LineExtensionAmount.Value);
        }

        decimal charges = 0, allowances = 0;
        foreach (var adjustment in invoice.Adjustments)
        {
            Currency("BG-20/21", adjustment.AllowanceAmount, adjustment.AllowanceBaseAmount);
            var amount = adjustment.AllowanceAmount.Value;
            if (adjustment.ChargeIndicator) charges += amount;
            else allowances += amount;
            AddBasis("BG-20/21", adjustment.TaxCategory, adjustment.ChargeIndicator ? amount : -amount);
        }
        var tax = invoice.TaxTotals.FirstOrDefault(t => t.TaxAmount.CurrencyCode == invoice.CurrencyCode);
        if (tax == null)
        {
            report("BT-110", "Supply the VAT total in the document currency.");
            return;
        }
        Currency("BT-110", tax.TaxAmount);
        foreach (var group in tax.Subtotals)
        {
            var category = group.TaxCategory;
            Currency("BG-23", group.TaxAmount, group.TaxableAmount);
            if (category.TaxScheme.Id.Content != "VAT" ||
                !bases.Remove(VatKey(category), out var taxable) ||
                taxable != group.TaxableAmount.Value ||
                ExactInvoiceAmount.Multiply(taxable, category.Percent ?? 0m).DivideBy100().RoundToCents() != group.TaxAmount.Value)
                report("BG-23", "VAT breakdown disagrees with the adjusted taxable basis, category or rate.");
        }
        if (bases.Count > 0 || tax.Subtotals.Sum(g => g.TaxAmount.Value) != tax.TaxAmount.Value)
            report("BT-110", "Incomplete VAT breakdown or inconsistent VAT total.");

        var totals = invoice.Totals;
        Currency("BG-22", totals.LineExtensionAmount, totals.TaxExclusiveAmount, totals.TaxInclusiveAmount,
            totals.SumOfAllowancesOnDocumentLevel, totals.ChargeTotalAmount, totals.PrepaidAmount,
            totals.PayableRoundingAmount, totals.PayableAmount);
        var lines = invoice.Lines.Sum(l => l.LineExtensionAmount.Value);
        var exclusive = lines - allowances + charges;
        var gross = exclusive + tax.TaxAmount.Value;
        if (lines != totals.LineExtensionAmount.Value || allowances != (totals.SumOfAllowancesOnDocumentLevel?.Value ?? 0m)
            || charges != (totals.ChargeTotalAmount?.Value ?? 0m) || exclusive != totals.TaxExclusiveAmount.Value
            || gross != totals.TaxInclusiveAmount.Value)
            report("BG-22", "Declared totals disagree with lines, adjustments or VAT.");
        if (gross - (totals.PrepaidAmount?.Value ?? 0m) + invoice.ThirdPartyCharges.Sum(c => c.Amount) + (totals.PayableRoundingAmount?.Value ?? 0m) != totals.PayableAmount.Value)
            report("BT-115", "Amount due must equal gross less prepayments plus third-party charges and rounding.");
    }
}
