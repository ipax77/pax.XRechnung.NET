using pax.XRechnung.NET.Semantics;

namespace pax.XRechnung.NET;

public static partial class ZugferdXmlWriter
{
    /// <summary>Reports unsupported fields and inconsistent amounts without changing the model or running Schematron.</summary>
    public static IReadOnlyList<ZugferdDiagnostic> CheckConversion(XmlModels.XmlInvoice invoice) =>
        CheckConversion(UblMapper.FromXml(invoice ?? throw new ArgumentNullException(nameof(invoice))), false);

    internal static IReadOnlyList<ZugferdDiagnostic> CheckConversion(InvoiceModel invoice, bool extended, bool pinnedCodes = true)
    {
        ArgumentNullException.ThrowIfNull(invoice);
        var issues = new List<ZugferdDiagnostic>();
        if (invoice.TaxTotals.Count(t => t.TaxAmount.CurrencyCode == invoice.CurrencyCode) != 1 ||
            invoice.TaxTotals.Count != (invoice.TaxCurrencyCode == null ? 1 : 2) ||
            invoice.TaxCurrencyCode is { } code && (code == invoice.CurrencyCode ||
                pinnedCodes && !ZugferdXmlValidator.IsConversionCode(24, code) ||
                !invoice.TaxTotals.Any(t => t.TaxAmount.CurrencyCode == code && t.Subtotals.Count == 0)))
            issues.Add(new("BT-110/111", "Require one invoice VAT total and a separate total for the declared accounting currency."));
        if (invoice.InvoicePeriod?.DescriptionCode is { } dateCode &&
            (invoice.TaxPointDate != null || dateCode is not ("3" or "35" or "432")))
            issues.Add(new("BT-7/8", "Use a tax point date or a single date code (3, 35 or 432)."));
        if (invoice.Lines.Count == 0)
            issues.Add(new("BG-25", "At least one invoice line is required."));
        if (pinnedCodes && !ZugferdXmlValidator.IsConversionCode(2, invoice.InvoiceTypeCode))
            issues.Add(new("BT-3", "Unknown EN16931 invoice type code."));
        if (pinnedCodes && !ZugferdXmlValidator.IsConversionCode(24, invoice.CurrencyCode))
            issues.Add(new("BT-5", "Unknown invoice currency code."));
        CheckPayments(invoice, issues);
        if (invoice.ProjectReference is { } project && string.IsNullOrWhiteSpace(project.Id.Content)
            && !string.IsNullOrWhiteSpace(project.ProjectName))
            issues.Add(new("BT-11", "A project name requires an ID."));
        if (invoice.BillingReferences.Any(b => string.IsNullOrWhiteSpace(b.InvoiceDocumentReference.Id.Content)))
            issues.Add(new("BT-25", "Each preceding invoice requires an ID."));
        if (invoice.Documents.Count(d => d.DocumentTypeCode == "130") > 1 ||
            invoice.Documents.Any(d => d.DocumentTypeCode is not (null or "916") && !IsObject(d)))
            issues.Add(new("BT-18", "Use a single invoiced object without supporting document fields."));
        if (invoice.Documents.Any(d => d.Attachment?.ExternalReference is { } external &&
            (external.DocumentHash != null || external.HashAlgorithmMethod != null || external.ExpiryDate != null ||
             external.ExpiryTime != null || external.MimeCode != null || external.FormatCode != null ||
             external.EncodingCode != null || external.CharacterSetCode != null || external.FileName != null ||
             external.Description?.Count > 0)))
            issues.Add(new("BT-124", "External document references support only a URI."));
        foreach (var party in new[] { invoice.Seller, invoice.Buyer })
        {
            if (party.Contact?.Id != null || party.TaxRegistrations.Any(t => t.RegistrationName != null ||
                t.CompanyIdentifier.SchemeIdentifier != null))
                issues.Add(new("TradeParty", "Contact IDs and extra registration metadata cannot be represented."));
        }
        if (invoice.Seller.TaxRegistrations.Count > 2)
            issues.Add(new("SpecifiedTaxRegistration", "At most two seller tax registrations are supported."));
        if (!extended && (invoice.Buyer.TaxRegistrations.Count > 1 ||
            invoice.Buyer.TaxRegistrations.Any(t => t.TaxScheme.Id.Content != "VAT")))
            issues.Add(new("BT-48", "Only one buyer VAT registration is representable."));
        if (invoice.TaxRepresentativeParty is { } representative && representative.PartyTaxScheme.TaxScheme.Id.Content != "VAT")
            issues.Add(new("BT-63", "A tax representative must have a VAT registration."));
        if (UnsupportedPeriod(invoice.InvoicePeriod, header: true))
            issues.Add(new("BG-14", "Only date boundaries are supported."));

        foreach (var line in invoice.Lines)
        {
            var path = $"BG-25[{line.Id.Content}]";
            if (pinnedCodes && !ZugferdXmlValidator.IsConversionCode(8, line.InvoicedQuantity.UnitCode))
                issues.Add(new(path + "/BT-130", "Unknown quantity unit code."));
            if (line.OrderLineReference?.Uuid != null ||
                new[] { line.Item.SellersIdentifier, line.Item.BuyersIdentifier, line.Item.StandardIdentifier }
                    .Any(id => id?.BarcodeSymbologyId != null || id?.ExtendedId != null))
                issues.Add(new(path, "Order line UUIDs and extended item identifiers are unsupported."));
            if (line.Lines.Count > 0 || line.TaxTotal != null || line.DocumentReference is { } doc && !IsObject(doc) ||
                line.Item.CatalogueItemIdentification != null || UnsupportedPeriod(line.InvoicePeriod))
                issues.Add(new(path, "Sub-lines, line tax totals, document and catalogue references or non-date periods are unsupported."));
            if (pinnedCodes && !ZugferdXmlValidator.IsConversionCode(10, line.Item.ClassifiedTaxCategory.Id.Content))
                issues.Add(new(path, "An explicit VAT category is required."));
        }
        if (pinnedCodes && invoice.Adjustments.Any(a => !ZugferdXmlValidator.IsConversionCode(10, a.TaxCategory?.Id.Content)))
            issues.Add(new("BG-20/21", "An explicit VAT category is required."));

        try
        {
            if (invoice.AdvancePayments.Count > 0 && (!extended ||
                invoice.AdvancePayments.Sum(a => a.PaidAmount.Value) != invoice.Totals.PrepaidAmount?.Value ||
                invoice.AdvancePayments.Any(a => a.PaidAmount.CurrencyCode != invoice.CurrencyCode ||
                    a.Taxes.Any(t => t.Amount.CurrencyCode != invoice.CurrencyCode))))
                issues.Add(new("SpecifiedAdvancePayment", "Individual advances require Extended, invoice currency and a matching prepaid total."));
            InvoiceReconciliation.Check(invoice, (path, message) => issues.Add(new(path, message)));
        }
        catch (OverflowException)
        {
            issues.Add(new("BG-22", "The declaration exceeds the supported decimal range."));
        }
        return issues;
    }

    private static bool IsObject(DocumentReference document) =>
        document.DocumentTypeCode == "130" && !string.IsNullOrWhiteSpace(document.Id.Content)
        && document.Attachment == null && document.DocumentDescription == null;

    private static IEnumerable<Identifier> Creditors(InvoiceModel invoice) =>
        invoice.Seller.Identifiers.Concat(invoice.PayeeParty?.Identifiers ?? [])
            .Select(i => i.Id).Where(i => i.SchemeIdentifier == "SEPA");

    private static void CheckPayments(InvoiceModel invoice, List<ZugferdDiagnostic> issues)
    {
        var payments = invoice.Payments;
        if (payments.Select(p => p.PaymentId).Distinct(StringComparer.Ordinal).Skip(1).Any())
            issues.Add(new("BT-83", "CII has one remittance reference. Payment references conflict."));
        if (payments.Count > 1 && payments.Any(p => p.MeansCode is not ("30" or "58")))
            issues.Add(new("BG-16", "Only credit transfer instructions can repeat."));
        if (invoice.Buyer.Identifiers.Any(i => i.Id.SchemeIdentifier == "SEPA"))
            issues.Add(new("BT-90", "The SEPA creditor must be the seller or payee."));
        if (Creditors(invoice).Count() > 1)
            issues.Add(new("BT-90", "CII has one creditor identifier."));
        foreach (var payment in payments)
        {
            var account = payment.PayeeFinancialAccount;
            var mandate = payment.PaymentMandate;
            var card = payment.PaymentCardInformation;
            if (payment.Id != null || account?.PaymentNotes.Count > 0 || account?.FinancialInstitutionBranch?.Name != null ||
                payment.MeansCode switch
                {
                    "68" => account != null || mandate != null || card != null,
                    "1" or "42" or "30" or "58" => account == null || mandate != null || card != null,
                    "49" or "59" => account != null || card != null || mandate == null,
                    "48" or "54" or "55" => account != null || mandate != null || card == null,
                    _ => true
                })
                issues.Add(new("BG-16", "Unsupported or incomplete payment instruction for " + payment.MeansCode + "."));
            if (card != null && card.NetworkId is not ("" or "mapped-from-cii"))
                issues.Add(new("BG-18", "CII cannot preserve a distinct UBL card network identifier."));
            if (mandate != null)
            {
                var payer = mandate.PayerFinancialAccount;
                if (string.IsNullOrWhiteSpace(mandate.Id.Content) || string.IsNullOrWhiteSpace(payer.Id.Content) ||
                    payer.Name != null || payer.PaymentNotes.Count > 0 || payer.FinancialInstitutionBranch != null ||
                    payment.MeansCode == "59" && !Creditors(invoice).Any(c => !string.IsNullOrWhiteSpace(c.Content)))
                    issues.Add(new("BG-19", "Direct debit requires a mandate, debtor account and, for SEPA, creditor ID."));
            }
        }
    }

    private static bool UnsupportedPeriod(Period? period, bool header = false) => period is not null &&
        (period.Description != null || !header && period.DescriptionCode != null || period.StartTime != null || period.EndTime != null);
}
