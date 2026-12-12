using pax.XRechnung.NET.Invoicing;
using pax.XRechnung.NET.XmlModels;

namespace pax.XRechnung.NET;

public static partial class ZugferdXmlWriter
{
    /// <summary>Reports unsupported fields and inconsistent amounts without changing the model or running Schematron.</summary>
    public static IReadOnlyList<ZugferdDiagnostic> CheckConversion(XmlInvoice invoice) =>
        CheckConversion(invoice, false);

    internal static IReadOnlyList<ZugferdDiagnostic> CheckConversion(XmlInvoice invoice, bool extended)
    {
        ArgumentNullException.ThrowIfNull(invoice);
        var issues = new List<ZugferdDiagnostic>();
        if (invoice.TaxTotals.Count(t => t.TaxAmount.CurrencyID == invoice.DocumentCurrencyCode) != 1 ||
            invoice.TaxTotals.Count != (invoice.TaxCurrencyCode == null ? 1 : 2) ||
            invoice.TaxCurrencyCode is { } code && (code == invoice.DocumentCurrencyCode ||
                !ZugferdXmlValidator.IsConversionCode(24, code) ||
                !invoice.TaxTotals.Any(t => t.TaxAmount.CurrencyID == code && t.TaxSubTotal.Count == 0)))
            issues.Add(new("BT-110/111", "Require one invoice VAT total and a separate total for the declared accounting currency."));
        if (invoice.InvoicePeriod?.DescriptionCode is { } dateCode &&
            (invoice.TaxPointDate != null || dateCode is not ("3" or "35" or "432")))
            issues.Add(new("BT-7/8", "Use a tax point date or a single date code (3, 35 or 432)."));
        if (invoice.InvoiceLines.Count == 0)
            issues.Add(new("BG-25", "At least one invoice line is required."));
        if (!ZugferdXmlValidator.IsConversionCode(2, invoice.InvoiceTypeCode))
            issues.Add(new("BT-3", "Unknown EN16931 invoice type code."));
        if (!ZugferdXmlValidator.IsConversionCode(24, invoice.DocumentCurrencyCode))
            issues.Add(new("BT-5", "Unknown invoice currency code."));
        CheckPayments(invoice, issues);
        if (invoice.ProjectReference is { } project && string.IsNullOrWhiteSpace(project.Id.Content)
            && !string.IsNullOrWhiteSpace(project.ProjectName))
            issues.Add(new("BT-11", "A project name requires an ID."));
        if (invoice.BillingReferences.Any(b => string.IsNullOrWhiteSpace(b.InvoiceDocumentReference.Id.Content)))
            issues.Add(new("BT-25", "Each preceding invoice requires an ID."));
        if (invoice.AdditionalDocumentReferences.Count(d => d.DocumentTypeCode == "130") > 1 ||
            invoice.AdditionalDocumentReferences.Any(d => d.DocumentTypeCode is not (null or "916") && !IsObject(d)))
            issues.Add(new("BT-18", "Use a single invoiced object without supporting document fields."));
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
        if (invoice.SellerParty.Party.PartyTaxSchemes.Count > 2)
            issues.Add(new("SpecifiedTaxRegistration", "At most two seller tax registrations are supported."));
        if (!extended && (invoice.BuyerParty.Party.PartyTaxSchemes.Count > 1 ||
            invoice.BuyerParty.Party.PartyTaxSchemes.Any(t => t.TaxScheme.Id.Content != "VAT")))
            issues.Add(new("BT-48", "Only one buyer VAT registration is representable."));
        if (invoice.TaxRepresentativeParty is { } representative && representative.PartyTaxScheme.TaxScheme.Id.Content != "VAT")
            issues.Add(new("BT-63", "A tax representative must have a VAT registration."));
        if (UnsupportedPeriod(invoice.InvoicePeriod, header: true))
            issues.Add(new("BG-14", "Only date boundaries are supported."));

        try
        {
            if (invoice.AdvancePayments.Count > 0 && (!extended ||
                invoice.AdvancePayments.Sum(a => a.PaidAmount.Value) != invoice.LegalMonetaryTotal.PrepaidAmount?.Value ||
                invoice.AdvancePayments.Any(a => a.PaidAmount.CurrencyID != invoice.DocumentCurrencyCode ||
                    a.Taxes.Any(t => t.Amount.CurrencyID != invoice.DocumentCurrencyCode))))
                issues.Add(new("SpecifiedAdvancePayment", "Individual advances require Extended, invoice currency and a matching prepaid total."));
            CheckAmounts(invoice, issues);
        }
        catch (OverflowException)
        {
            issues.Add(new("BG-22", "The declaration exceeds the supported decimal range."));
        }
        return issues;
    }

    private static bool IsObject(XmlAdditionalDocumentReference document) =>
        document.DocumentTypeCode == "130" && !string.IsNullOrWhiteSpace(document.Id.Content)
        && document.Attachment == null && document.DocumentDescription == null;

    private static IEnumerable<Identifier> Creditors(XmlInvoice invoice) =>
        invoice.SellerParty.Party.Identifiers.Concat(invoice.PayeeParty?.Identifiers ?? [])
            .Select(i => i.Id).Where(i => i.SchemeIdentifier == "SEPA");

    private static void CheckPayments(XmlInvoice invoice, List<ZugferdDiagnostic> issues)
    {
        var payments = invoice.PaymentInstructions;
        if (payments.Select(p => p.PaymentId).Distinct(StringComparer.Ordinal).Skip(1).Any())
            issues.Add(new("BT-83", "CII has one remittance reference. Payment references conflict."));
        if (payments.Count > 1 && payments.Any(p => p.PaymentMeansTypeCode is not ("30" or "58")))
            issues.Add(new("BG-16", "Only credit transfer instructions can repeat."));
        if (invoice.BuyerParty.Party.Identifiers.Any(i => i.Id.SchemeIdentifier == "SEPA"))
            issues.Add(new("BT-90", "The SEPA creditor must be the seller or payee."));
        if (Creditors(invoice).Count() > 1)
            issues.Add(new("BT-90", "CII has one creditor identifier."));
        foreach (var payment in payments)
        {
            var account = payment.PayeeFinancialAccount;
            var mandate = payment.PaymentMandate;
            var card = payment.PaymentCardInformation;
            if (payment.Id != null || account?.PaymentNotes.Count > 0 || account?.FinancialInstitutionBranch?.Name != null ||
                payment.PaymentMeansTypeCode switch
                {
                    "68" => account != null || mandate != null || card != null,
                    "1" or "42" or "30" or "58" => account == null || mandate != null || card != null,
                    "49" or "59" => account != null || card != null || mandate == null,
                    "48" or "54" or "55" => account != null || mandate != null || card == null,
                    _ => true
                })
                issues.Add(new("BG-16", "Unsupported or incomplete payment instruction for " + payment.PaymentMeansTypeCode + "."));
            if (card != null && card.NetworkId is not ("" or "mapped-from-cii"))
                issues.Add(new("BG-18", "CII cannot preserve a distinct UBL card network identifier."));
            if (mandate != null)
            {
                var payer = mandate.PayerFinancialAccount;
                if (string.IsNullOrWhiteSpace(mandate.Id.Content) || string.IsNullOrWhiteSpace(payer.Id.Content) ||
                    payer.Name != null || payer.PaymentNotes.Count > 0 || payer.FinancialInstitutionBranch != null ||
                    payment.PaymentMeansTypeCode == "59" && !Creditors(invoice).Any(c => !string.IsNullOrWhiteSpace(c.Content)))
                    issues.Add(new("BG-19", "Direct debit requires a mandate, debtor account and, for SEPA, creditor ID."));
            }
        }
    }

    private static bool UnsupportedPeriod(XmlPeriod? period, bool header = false) => period is not null &&
        (period.Description != null || !header && period.DescriptionCode != null || period.StartTime != null || period.EndTime != null);

    private static void CheckAmounts(XmlInvoice invoice, List<ZugferdDiagnostic> issues)
    {
        var bases = new Dictionary<(string Code, decimal? Rate), decimal>();
        // Outside-scope lines omit the VAT rate. A breakdown may spell that same rate as zero.
        static (string, decimal?) VatKey(XmlTaxCategory category) =>
            (category.Id.Content, category.Id.Content == "O" ? category.Percent ?? 0m : category.Percent);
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
            var key = VatKey(category);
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
            if (line.InvoiceLines.Count > 0 || line.TaxTotal != null || line.DocumentReference is { } doc && !IsObject(doc) ||
                line.Item.CatalogueItemIdentification != null || UnsupportedPeriod(line.InvoicePeriod))
                issues.Add(new(path, "Sub-lines, line tax totals, document and catalogue references or non-date periods are unsupported."));
            if (basis <= 0 || (price.PriceBaseQuantity?.UnitCode is { } unit && unit != line.InvoicedQuantity.UnitCode))
            {
                issues.Add(new(path, "Price base must be positive and use the invoiced unit."));
                continue;
            }
            if (discount != null && (discount.ChargeIndicator || discount.TaxCategory != null ||
                price.GrossPrice != null || discount.AllowanceBaseAmount is not { } grossPrice ||
                ExactInvoiceAmount.FromDecimal(grossPrice.Value).Add(-discount.AllowanceAmount.Value).CompareTo(price.PriceAmount.Value) != 0))
                issues.Add(new(path, FormattableString.Invariant($"Conflicting BT-148 gross {discount.AllowanceBaseAmount?.Value}, BT-147 discount {discount.AllowanceAmount.Value}, BT-146 net {price.PriceAmount.Value}.")));

            var net = ExactInvoiceAmount.Multiply(line.InvoicedQuantity.Value, price.PriceAmount.Value).RoundToCents(basis);
            foreach (var adjustment in line.Allowances)
            {
                Currency(path, adjustment.AllowanceAmount, adjustment.AllowanceBaseAmount);
                if (adjustment.TaxCategory != null)
                    issues.Add(new(path, "Line adjustments inherit the line VAT category."));
                net += adjustment.ChargeIndicator ? adjustment.AllowanceAmount.Value : -adjustment.AllowanceAmount.Value;
            }
            if (net != line.LineExtensionAmount.Value)
                issues.Add(new(path, FormattableString.Invariant($"BT-131 declared {line.LineExtensionAmount.Value}, expected {net} from BT-129 quantity {line.InvoicedQuantity.Value}, BT-146 price {price.PriceAmount.Value}, BT-149 base {basis} and line adjustments.")));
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
        var tax = invoice.TaxTotals.FirstOrDefault(t => t.TaxAmount.CurrencyID == invoice.DocumentCurrencyCode);
        if (tax == null) return;
        Currency("BT-110", tax.TaxAmount);
        foreach (var group in tax.TaxSubTotal)
        {
            var category = group.TaxCategory;
            Currency("BG-23", group.TaxAmount, group.TaxableAmount);
            if (category.TaxScheme.Id.Content != "VAT" ||
                !bases.Remove(VatKey(category), out var taxable) ||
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
