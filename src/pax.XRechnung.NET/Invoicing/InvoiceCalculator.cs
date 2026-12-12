using System.Net.Mail;
using System.Xml;

namespace pax.XRechnung.NET.Invoicing;

/// <summary>Validates business inputs and calculates the shared immutable invoice snapshot.</summary>
public static class InvoiceCalculator
{
    /// <summary>Maximum magnitude of a price, monetary intermediate or total; keeps cent precision within decimal capacity.</summary>
    public const decimal MaxMonetaryAmount = 999_999_999_999_999_999.99m;

    /// <summary>
    /// Rounds each line net amount to two decimals after fixed adjustments, then sums lines.
    /// Calculates VAT once per category/rate on its adjusted taxable base. Midpoints round away from zero.
    /// Invalid or unsupported input returns diagnostics and no snapshot.
    /// </summary>
    /// <param name="input">Ordinary invoice business data; no caller-supplied totals.</param>
    public static InvoiceCalculationResult Calculate(InvoiceInput? input) => CalculateCore(input, legacy: true);

    // Keep the published InvoiceInput contract. Drafts validate profile-specific requirements at export.
    internal static InvoiceCalculationResult CalculateCore(InvoiceInput? input, bool legacy)
    {
        var errors = new List<InvoiceDiagnostic>();
        if (input is null)
            return Failure([new("INV-REQUIRED", "$", "Supply invoice business data.")]);

        Validate(input, errors, legacy);
        if (errors.Count != 0)
            return Failure(errors);

        // Clone every collection, including nested adjustment lists, before creating the snapshot.
        var frozenLines = Array.AsReadOnly(input.Lines.Select(line => line with
        {
            Adjustments = Array.AsReadOnly(line.Adjustments.ToArray())
        }).ToArray());
        var frozen = input with
        {
            Lines = frozenLines,
            DocumentAdjustments = Array.AsReadOnly(input.DocumentAdjustments.ToArray()),
            Payment = input.Payment with { Iban = CompactIban(input.Payment.Iban) }
        };

        var lines = new List<CalculatedInvoiceLine>();
        var buckets = new Dictionary<InvoiceVat, decimal>();
        var currentPath = "Lines";
        try
        {
            for (var index = 0; index < frozen.Lines.Count; index++)
            {
                currentPath = $"Lines[{index}]";
                var line = frozen.Lines[index];
                var unrounded = ExactInvoiceAmount.Multiply(line.Quantity, line.UnitPrice);
                if (!MonetaryRange(unrounded, currentPath, errors))
                    return Failure(errors);
                foreach (var adjustment in line.Adjustments)
                {
                    unrounded = unrounded.Add(adjustment.IsCharge ? adjustment.Amount : -adjustment.Amount);
                    if (!MonetaryRange(unrounded, currentPath + ".Adjustments", errors))
                        return Failure(errors);
                }
                if (legacy && unrounded.CompareTo(0m) < 0)
                    errors.Add(new("INV-LINE-NET", currentPath + ".Adjustments", "Line allowances must not exceed the line price plus charges."));
                var net = unrounded.RoundToCents();
                lines.Add(new(line, net));
                buckets[line.Vat] = buckets.GetValueOrDefault(line.Vat) + net;
                if (!MonetaryRange(buckets[line.Vat], currentPath, errors))
                    return Failure(errors);
            }

            for (var index = 0; index < frozen.DocumentAdjustments.Count; index++)
            {
                currentPath = $"DocumentAdjustments[{index}]";
                var adjustment = frozen.DocumentAdjustments[index];
                var vat = adjustment.Vat!;
                buckets[vat] = buckets.GetValueOrDefault(vat) + (adjustment.IsCharge ? adjustment.Amount : -adjustment.Amount);
                if (!MonetaryRange(buckets[vat], currentPath, errors))
                    return Failure(errors);
            }

            if (buckets.Keys.Count(vat => vat.CategoryCode == "E") > 1)
                return Failure([new("INV-EXEMPTION", "TaxTotals", "Use one exemption reason for all exempt supplies.") { Term = "BT-120" }]);
            var breakdown = new List<InvoiceVatBreakdown>();
            currentPath = "DocumentAdjustments";
            foreach (var (vat, basis) in buckets.OrderBy(pair => pair.Key.CategoryCode, StringComparer.Ordinal).ThenBy(pair => pair.Key.Rate))
            {
                if (legacy && basis < 0)
                    errors.Add(new("INV-TAX-BASE", currentPath,
                        FormattableString.Invariant($"Allowances exceed the taxable base for VAT {vat.CategoryCode} at {vat.Rate}%. Reduce allowances in this VAT group.")));
                var tax = ExactInvoiceAmount.Multiply(basis, vat.Rate).DivideBy100().RoundToCents();
                breakdown.Add(new(vat.CategoryCode, vat.Rate, basis, tax) { ExemptionReason = vat.ExemptionReason });
            }
            if (errors.Count != 0)
                return Failure(errors);

            currentPath = "$";
            var lineTotal = lines.Sum(line => line.NetAmount);
            var allowances = frozen.DocumentAdjustments.Where(adjustment => !adjustment.IsCharge).Sum(adjustment => adjustment.Amount);
            var charges = frozen.DocumentAdjustments.Where(adjustment => adjustment.IsCharge).Sum(adjustment => adjustment.Amount);
            var netTotal = lineTotal - allowances + charges;
            var taxTotal = breakdown.Sum(tax => tax.TaxAmount);
            var gross = netTotal + taxTotal;
            foreach (var amount in new[] { lineTotal, allowances, charges, netTotal, taxTotal, gross })
            {
                if (!MonetaryRange(amount, "$", errors))
                    return Failure(errors);
            }
            var totals = new InvoiceTotals(lineTotal, allowances, charges, netTotal, taxTotal, gross, gross);
            return new(new CalculatedInvoice(frozen, lines.AsReadOnly(), breakdown.AsReadOnly(), totals), Array.Empty<InvoiceDiagnostic>());
        }
        catch (OverflowException)
        {
            errors.Add(new("INV-OVERFLOW", currentPath, "The supplied quantities, prices or amounts exceed decimal calculation capacity. Reduce them."));
            return Failure(errors);
        }
    }

    private static decimal Round(decimal amount) => decimal.Round(amount, 2, MidpointRounding.AwayFromZero);
    private static InvoiceCalculationResult Failure(IEnumerable<InvoiceDiagnostic> errors) => new(null, Array.AsReadOnly(errors.ToArray()));

    private static void Validate(InvoiceInput input, List<InvoiceDiagnostic> errors, bool legacy)
    {
        Text(input.Number, "Number", errors, required: true);
        Text(input.BuyerReference, "BuyerReference", errors, required: legacy);
        Text(input.Note, "Note", errors);
        Text(input.PaymentTerms, "PaymentTerms", errors);
        Code(input.CurrencyCode, "CurrencyCode", "Currency_Codes", errors);
        if (input.IssueDate == default)
            errors.Add(new("INV-REQUIRED", "IssueDate", "Supply an invoice issue date."));
        if (legacy && input.DueDate == default)
            errors.Add(new("INV-REQUIRED", "DueDate", "Supply a payment due date."));
        else if (input.DueDate != default && input.DueDate < input.IssueDate)
            errors.Add(new("INV-DATE", "DueDate", "The due date must be on or after the issue date."));
        Party(input.Seller, "Seller", true, errors, legacy);
        Party(input.Buyer, "Buyer", false, errors, legacy);
        if (legacy || !string.IsNullOrEmpty(input.Payment.Iban)) Payment(input.Payment, errors);
        if (input.Lines is null || input.Lines.Count == 0)
            errors.Add(new("INV-REQUIRED", "Lines", "Supply at least one invoice line."));
        else
        {
            var identifiers = new HashSet<string>(StringComparer.Ordinal);
            for (var index = 0; index < input.Lines.Count; index++)
            {
                var path = $"Lines[{index}]";
                var line = input.Lines[index];
                if (line is null)
                {
                    errors.Add(new("INV-REQUIRED", path, "Supply a line object, not null."));
                    continue;
                }
                Text(line.Id, path + ".Id", errors, required: true);
                if (!string.IsNullOrWhiteSpace(line.Id) && !identifiers.Add(line.Id.Trim()))
                    errors.Add(new("INV-DUPLICATE-ID", path + ".Id", "Each invoice line must have a unique identifier."));
                Text(line.Name, path + ".Name", errors, required: true);
                Text(line.Description, path + ".Description", errors);
                if (line.Quantity <= 0)
                    errors.Add(new("INV-QUANTITY", path + ".Quantity", "Use a positive quantity; credit notes and negative lines are not supported."));
                if (legacy && line.UnitPrice < 0)
                    errors.Add(new("INV-PRICE", path + ".UnitPrice", "Use a nonnegative net price per one unit."));
                MonetaryRange(line.UnitPrice, path + ".UnitPrice", errors);
                if (Text(line.UnitCode, path + ".UnitCode", errors, required: true) &&
                    !CodeListRepository.IsValidCode("UN_ECE_Recommendation_N_20", line.UnitCode) &&
                    !CodeListRepository.IsValidCode("UN_ECE_Recommendation_N_21", line.UnitCode))
                    errors.Add(new("INV-CODE", path + ".UnitCode", "Supply a unit from UNECE Recommendation 20 or 21."));
                Vat(line.Vat, path + ".Vat", errors, legacy);
                Adjustments(line.Adjustments, path + ".Adjustments", line.Vat, false, errors, legacy);
            }
        }
        Adjustments(input.DocumentAdjustments, "DocumentAdjustments", null, true, errors, legacy);
    }

    private static void Party(InvoiceParty? party, string path, bool seller, List<InvoiceDiagnostic> errors, bool legacy)
    {
        if (party is null)
        {
            errors.Add(new("INV-REQUIRED", path, "Supply the party identity and address."));
            return;
        }
        Text(party.Name, path + ".Name", errors, required: true);
        Text(party.Street, path + ".Street", errors, required: true);
        Text(party.City, path + ".City", errors, required: true);
        Text(party.Postcode, path + ".Postcode", errors, required: true);
        Code(party.CountryCode, path + ".CountryCode", "Country_Codes", errors);
        Text(party.VatId, path + ".VatId", errors, required: seller && legacy);
        if (!string.IsNullOrWhiteSpace(party.VatId) &&
            (party.VatId.Length < 3 || !char.IsAsciiLetterUpper(party.VatId[0]) || !char.IsAsciiLetterUpper(party.VatId[1])))
            errors.Add(new("INV-VAT-ID", path + ".VatId", "Supply a VAT identifier starting with its two-letter country prefix."));
        if (legacy || !string.IsNullOrEmpty(party.EndpointValue) || !string.IsNullOrEmpty(party.EndpointSchemeId))
        {
            Code(party.EndpointSchemeId, path + ".EndpointSchemeId", "EAS", errors);
            Text(party.EndpointValue, path + ".EndpointValue", errors, required: true);
        }
        if (party.EndpointSchemeId == "EM" && !string.IsNullOrWhiteSpace(party.EndpointValue))
            Email(party.EndpointValue, path + ".EndpointValue", errors);
        Text(party.ContactName, path + ".ContactName", errors, required: seller && legacy);
        Text(party.Phone, path + ".Phone", errors, required: seller && legacy);
        if (!string.IsNullOrWhiteSpace(party.Phone) && party.Phone.Count(char.IsAsciiDigit) < 3)
            errors.Add(new("INV-PHONE", path + ".Phone", "Supply a telephone number containing at least three digits."));
        Text(party.Email, path + ".Email", errors, required: seller && legacy);
        if (!string.IsNullOrWhiteSpace(party.Email))
            Email(party.Email, path + ".Email", errors);
    }

    private static void Payment(InvoicePayment? payment, List<InvoiceDiagnostic> errors)
    {
        if (payment is null)
        {
            errors.Add(new("INV-REQUIRED", "Payment", "Supply bank-transfer payment instructions."));
            return;
        }
        if (payment.MeansCode != "30")
            errors.Add(new("INV-PAYMENT", "Payment.MeansCode", "Only credit transfer (payment means code 30) is supported."));
        if (Text(payment.Iban, "Payment.Iban", errors, required: true) && !IsIban(CompactIban(payment.Iban)))
            errors.Add(new("INV-IBAN", "Payment.Iban", "Supply an IBAN with a valid format and mod-97 checksum."));
        Text(payment.AccountName, "Payment.AccountName", errors);
        Text(payment.Reference, "Payment.Reference", errors);
        Text(payment.Bic, "Payment.Bic", errors);
        if (!string.IsNullOrWhiteSpace(payment.Bic) && !IsBic(payment.Bic))
            errors.Add(new("INV-BIC", "Payment.Bic", "Supply an 8- or 11-character BIC, or omit it."));
    }

    private static void Vat(InvoiceVat? vat, string path, List<InvoiceDiagnostic> errors, bool legacy)
    {
        if (vat is null)
            errors.Add(new("INV-REQUIRED", path, "Supply an explicit VAT category and rate."));
        else if (!legacy && vat is { CategoryCode: "E", Rate: 0 })
            Text(vat.ExemptionReason, path + ".ExemptionReason", errors, required: true);
        else if (vat.CategoryCode != "S" || vat.Rate <= 0 || vat.Rate > 100 || vat.ExemptionReason != null)
            errors.Add(new("INV-UNSUPPORTED-VAT", path, legacy
                ? "InvoiceInput requires standard VAT (S) above 0 and at most 100."
                : "Use standard VAT (S) above 0 and at most 100, or exempt VAT (E) with zero rate and a reason."));
    }

    private static void Adjustments(IReadOnlyList<InvoiceAdjustmentInput>? adjustments, string path,
        InvoiceVat? lineVat, bool document, List<InvoiceDiagnostic> errors, bool legacy)
    {
        if (adjustments is null)
        {
            errors.Add(new("INV-REQUIRED", path, "Use an empty adjustment list instead of null."));
            return;
        }
        for (var index = 0; index < adjustments.Count; index++)
        {
            var itemPath = $"{path}[{index}]";
            var adjustment = adjustments[index];
            if (adjustment is null)
            {
                errors.Add(new("INV-REQUIRED", itemPath, "Supply an adjustment object, not null."));
                continue;
            }
            if (adjustment.Amount <= 0 || adjustment.Amount != Round(adjustment.Amount))
                errors.Add(new("INV-ADJUSTMENT-AMOUNT", itemPath + ".Amount", "Use a positive fixed net amount with at most two fractional digits."));
            MonetaryRange(adjustment.Amount, itemPath + ".Amount", errors);
            Text(adjustment.Reason, itemPath + ".Reason", errors, required: true);
            if (document)
                Vat(adjustment.Vat, itemPath + ".Vat", errors, legacy);
            else if (adjustment.Vat is not null && adjustment.Vat != lineVat)
                errors.Add(new("INV-ADJUSTMENT-VAT", itemPath + ".Vat", "A line adjustment must use the same VAT as its line; omit VAT here to inherit it."));
        }
    }

    private static bool Text(string? value, string path, List<InvoiceDiagnostic> errors, bool required = false)
    {
        if (string.IsNullOrWhiteSpace(value))
        {
            if (required)
                errors.Add(new("INV-REQUIRED", path, "Supply a nonempty value."));
            return false;
        }
        try { XmlConvert.VerifyXmlChars(value); }
        catch (XmlException)
        {
            errors.Add(new("INV-TEXT", path, "Remove characters that cannot be represented in XML 1.0."));
            return false;
        }
        return true;
    }

    private static void Code(string? value, string path, string list, List<InvoiceDiagnostic> errors)
    {
        if (Text(value, path, errors, required: true) && !CodeListRepository.IsValidCode(list, value!))
            errors.Add(new("INV-CODE", path, $"Supply a supported code from {list}."));
    }

    private static void Email(string value, string path, List<InvoiceDiagnostic> errors)
    {
        if (!MailAddress.TryCreate(value, out var address) || address.Address != value || value.Any(char.IsWhiteSpace))
            errors.Add(new("INV-EMAIL", path, "Supply a plain email address without a display name or whitespace."));
    }

    private static bool MonetaryRange(decimal amount, string path, List<InvoiceDiagnostic> errors)
        => MonetaryRange(ExactInvoiceAmount.FromDecimal(amount), path, errors);

    private static bool MonetaryRange(ExactInvoiceAmount amount, string path, List<InvoiceDiagnostic> errors)
    {
        if (amount.CompareTo(-MaxMonetaryAmount) >= 0 && amount.CompareTo(MaxMonetaryAmount) <= 0)
            return true;
        errors.Add(new("INV-AMOUNT-RANGE", path,
            FormattableString.Invariant($"Prices, monetary intermediates and totals must not exceed {MaxMonetaryAmount} in magnitude so cents remain precise.")));
        return false;
    }

    private static string CompactIban(string value) => string.Concat(value.Where(character => !char.IsWhiteSpace(character))).ToUpperInvariant();
    private static bool IsIban(string iban)
    {
        if (iban.Length is < 15 or > 34 || !char.IsAsciiLetterUpper(iban[0]) || !char.IsAsciiLetterUpper(iban[1]) ||
            !char.IsAsciiDigit(iban[2]) || !char.IsAsciiDigit(iban[3]) ||
            iban.Any(character => !char.IsAsciiLetterUpper(character) && !char.IsAsciiDigit(character)))
            return false;
        var remainder = 0;
        foreach (var character in iban[4..] + iban[..4])
            remainder = char.IsAsciiDigit(character)
                ? (remainder * 10 + character - '0') % 97
                : (remainder * 100 + character - 'A' + 10) % 97;
        return remainder == 1;
    }

    private static bool IsBic(string bic) => bic.Length is 8 or 11 &&
        bic[..6].All(char.IsAsciiLetterUpper) &&
        bic[6..].All(character => char.IsAsciiLetterUpper(character) || char.IsAsciiDigit(character));
}
