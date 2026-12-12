using pax.XRechnung.NET.BaseDtos;
using pax.XRechnung.NET.Invoicing;
using pax.XRechnung.NET.XmlModels;

namespace pax.XRechnung.NET;

public static partial class ZugferdXmlWriter
{
    /// <summary>Reports unsupported fields and inconsistent amounts without changing the model or running Schematron.</summary>
    public static IReadOnlyList<ZugferdDiagnostic> CheckConversion(XmlInvoice invoice)
    {
        ArgumentNullException.ThrowIfNull(invoice);
        var issues = new List<ZugferdDiagnostic>();
        if (invoice.TaxCurrencyCode != null || invoice.TaxTotals.Count != 1)
            issues.Add(new("BG-23", "Supply one VAT total in invoice currency, without an accounting currency."));
        if (invoice.InvoiceLines.Count == 0)
            issues.Add(new("BG-25", "At least one invoice line is required."));
        if (!ZugferdXmlValidator.IsConversionCode(2, invoice.InvoiceTypeCode))
            issues.Add(new("BT-3", "Unknown EN16931 invoice type code."));
        if (!ZugferdXmlValidator.IsConversionCode(24, invoice.DocumentCurrencyCode))
            issues.Add(new("BT-5", "Unknown invoice currency code."));
        if (invoice.PaymentInstructions.Count > 1 || invoice.PaymentInstructions.Any(p =>
            p.PaymentMeansTypeCode is not ("30" or "58") || p.PaymentCardInformation != null ||
            p.PaymentMandate != null || p.PayeeFinancialAccount?.PaymentNotes.Count > 0 ||
            p.Id != null || p.PayeeFinancialAccount?.FinancialInstitutionBranch?.Name != null))
            issues.Add(new("BG-16", "Only one credit transfer or SEPA transfer is supported."));
        if (invoice.TaxPointDate != null || invoice.BillingReferences.Count > 0 || invoice.DespatchDocumentReference != null ||
            invoice.ReceiptDocumentReference != null || invoice.OriginatorDocumentReference != null)
            issues.Add(new("Invoice", "Tax point dates and preceding invoice, despatch, receipt or tender references are unsupported."));
        if (invoice.AdditionalDocumentReferences.Any(d => d.DocumentTypeCode is not (null or "916")))
            issues.Add(new("BG-24", "Only supporting documents are supported."));
        if (invoice.AdditionalDocumentReferences.Any(d => d.Attachment?.ExternalReference is { } external &&
            (external.DocumentHash != null || external.HashAlgorithmMethod != null || external.ExpiryDate != null ||
             external.ExpiryTime != null || external.MimeCode != null || external.FormatCode != null ||
             external.EncodingCode != null || external.CharacterSetCode != null || external.FileName != null ||
             external.Description?.Count > 0)))
            issues.Add(new("BT-124", "External document references support only a URI."));
        foreach (var party in new[] { invoice.SellerParty.Party, invoice.BuyerParty.Party })
        {
            if (party.Contact?.Id != null || party.PartyTaxSchemes.Any(t => t.RegistrationName != null ||
                t.CompanyIdentifier.SchemeIdentifier != null))
                issues.Add(new("TradeParty", "Contact IDs and extra registration metadata cannot be represented."));
        }
        if (invoice.SellerParty.Party.PartyTaxSchemes.Count > 2 || invoice.BuyerParty.Party.PartyTaxSchemes.Count > 2)
            issues.Add(new("SpecifiedTaxRegistration", "At most two tax registrations per party are supported."));
        if (invoice.TaxRepresentativeParty is { } representative && representative.PartyTaxScheme.TaxScheme.Id.Content != "VAT")
            issues.Add(new("BT-63", "A tax representative must have a VAT registration."));
        if (UnsupportedPeriod(invoice.InvoicePeriod))
            issues.Add(new("BG-14", "Only date boundaries are supported."));

        try
        {
            CheckAmounts(invoice, issues);
        }
        catch (OverflowException)
        {
            issues.Add(new("BG-22", "The declaration exceeds the supported decimal range."));
        }
        return issues;
    }

    private static bool UnsupportedPeriod(XmlPeriod? period) => period is not null &&
        (period.Description != null || period.DescriptionCode != null || period.StartTime != null || period.EndTime != null);

    private static void CheckAmounts(XmlInvoice invoice, List<ZugferdDiagnostic> issues)
    {
        var bases = new Dictionary<(string Code, decimal? Rate), decimal>();
        void Currency(string path, params Amount?[] amounts)
        {
            if (amounts.Any(a => a != null && a.CurrencyID != invoice.DocumentCurrencyCode))
                issues.Add(new(path, "Amount currency differs from the invoice currency."));
        }
        void AddBasis(string path, XmlTaxCategory? category, decimal value)
        {
            if (category is null || category.TaxScheme.Id.Content != "VAT" ||
                !ZugferdXmlValidator.IsConversionCode(10, category.Id.Content))
            {
                issues.Add(new(path, "An explicit VAT category is required."));
                return;
            }
            var key = (category.Id.Content, category.Percent);
            bases[key] = bases.GetValueOrDefault(key) + value;
        }
        foreach (var line in invoice.InvoiceLines)
        {
            var path = $"BG-25[{line.Id.Content}]";
            if (!ZugferdXmlValidator.IsConversionCode(8, line.InvoicedQuantity.UnitCode))
                issues.Add(new(path + "/BT-130", "Unknown quantity unit code."));
            var price = line.PriceDetails;
            var discount = price.AllowanceCharge;
            var basis = price.PriceBaseQuantity?.Value ?? 1m;
            Currency(path, line.LineExtensionAmount, price.PriceAmount, price.GrossPrice,
                discount?.AllowanceAmount, discount?.AllowanceBaseAmount);
            if (line.OrderLineReference?.Uuid != null ||
                new[] { line.Item.SellersIdentifier, line.Item.BuyersIdentifier, line.Item.StandardIdentifier }
                    .Any(id => id?.BarcodeSymbologyId != null || id?.ExtendedId != null))
                issues.Add(new(path, "Order line UUIDs and extended item identifiers are unsupported."));
            if (line.InvoiceLines.Count > 0 || line.TaxTotal != null || line.DocumentReference != null ||
                line.Item.CatalogueItemIdentification != null || UnsupportedPeriod(line.InvoicePeriod))
                issues.Add(new(path, "Sub-lines, line tax totals, document and catalogue references or non-date periods are unsupported."));
            if (basis <= 0 || (price.PriceBaseQuantity?.UnitCode is { } unit && unit != line.InvoicedQuantity.UnitCode))
            {
                issues.Add(new(path, "Price base must be positive and use the invoiced unit."));
                continue;
            }
            if (discount != null && (discount.ChargeIndicator || discount.TaxCategory != null ||
                discount.AllowanceBaseAmount?.Value - discount.AllowanceAmount.Value != price.PriceAmount.Value) ||
                price.GrossPrice != null && (discount != null || price.GrossPrice.Value != price.PriceAmount.Value))
                issues.Add(new(path, "Gross price less the discount must equal the net price."));

            var net = basis == 1m
                ? ExactInvoiceAmount.Multiply(line.InvoicedQuantity.Value, price.PriceAmount.Value).RoundToCents()
                : InvoiceMapperUtils.RoundAmount(line.InvoicedQuantity.Value * price.PriceAmount.Value / basis);
            foreach (var adjustment in line.Allowances)
            {
                Currency(path, adjustment.AllowanceAmount, adjustment.AllowanceBaseAmount);
                if (adjustment.TaxCategory != null)
                    issues.Add(new(path, "Line adjustments inherit the line VAT category."));
                net += adjustment.ChargeIndicator ? adjustment.AllowanceAmount.Value : -adjustment.AllowanceAmount.Value;
            }
            if (net != line.LineExtensionAmount.Value)
                issues.Add(new(path, "Declared line net differs from price, quantity, base and adjustments."));
            AddBasis(path, line.Item.ClassifiedTaxCategory, line.LineExtensionAmount.Value);
        }

        decimal charges = 0, allowances = 0;
        foreach (var adjustment in invoice.AllowanceCharges)
        {
            Currency("BG-20/21", adjustment.AllowanceAmount, adjustment.AllowanceBaseAmount);
            var amount = adjustment.AllowanceAmount.Value;
            if (adjustment.ChargeIndicator) charges += amount;
            else allowances += amount;
            AddBasis("BG-20/21", adjustment.TaxCategory, adjustment.ChargeIndicator ? amount : -amount);
        }
        if (invoice.TaxTotals.Count != 1) return;
        var tax = invoice.TaxTotals[0];
        Currency("BT-110", tax.TaxAmount);
        foreach (var group in tax.TaxSubTotal)
        {
            var category = group.TaxCategory;
            Currency("BG-23", group.TaxAmount, group.TaxableAmount);
            if (category.TaxScheme.Id.Content != "VAT" ||
                !bases.Remove((category.Id.Content, category.Percent), out var taxable) ||
                taxable != group.TaxableAmount.Value ||
                ExactInvoiceAmount.Multiply(taxable, category.Percent ?? 0m).DivideBy100().RoundToCents() != group.TaxAmount.Value)
                issues.Add(new("BG-23", "VAT breakdown disagrees with the adjusted taxable basis, category or rate."));
        }
        if (bases.Count > 0 || tax.TaxSubTotal.Sum(g => g.TaxAmount.Value) != tax.TaxAmount.Value)
            issues.Add(new("BT-110", "Incomplete VAT breakdown or inconsistent VAT total."));

        var totals = invoice.LegalMonetaryTotal;
        Currency("BG-22", totals.LineExtensionAmount, totals.TaxExclusiveAmount, totals.TaxInclusiveAmount,
            totals.SumOfAllowancesOnDocumentLevel, totals.ChargeTotalAmount, totals.PrepaidAmount,
            totals.PayableRoundingAmount, totals.PayableAmount);
        var lines = invoice.InvoiceLines.Sum(l => l.LineExtensionAmount.Value);
        var exclusive = lines - allowances + charges;
        var gross = exclusive + tax.TaxAmount.Value;
        if (lines != totals.LineExtensionAmount.Value || allowances != (totals.SumOfAllowancesOnDocumentLevel?.Value ?? 0m)
            || charges != (totals.ChargeTotalAmount?.Value ?? 0m) || exclusive != totals.TaxExclusiveAmount.Value
            || gross != totals.TaxInclusiveAmount.Value)
            issues.Add(new("BG-22", "Declared totals disagree with lines, adjustments or VAT."));
        if (gross - (totals.PrepaidAmount?.Value ?? 0m) + (totals.PayableRoundingAmount?.Value ?? 0m) != totals.PayableAmount.Value)
            issues.Add(new("BT-115", "Amount due must equal gross less prepayments plus rounding."));
    }
}
