using pax.XRechnung.NET.Semantics;

namespace pax.XRechnung.NET.Invoicing;

/// <summary>Map the validated calculation directly, independently of any XML binding.</summary>
public static class CalculatedInvoiceMapper
{
    /// <summary>Preserve the exact snapshot totals for every output.</summary>
    public static InvoiceModel ToModel(this CalculatedInvoice invoice)
    {
        ArgumentNullException.ThrowIfNull(invoice);
        var details = invoice.Details;
        var currency = details.CurrencyCode;
        var payment = details.Payment;

        return new InvoiceModel
        {
            BusinessProcessId = "urn:fdc:peppol.eu:2017:poacc:billing:01:1.0",
            Id = new Identifier { Content = details.Number },
            IssueDate = details.IssueDate,
            DueDate = details.DueDate,
            InvoiceTypeCode = "380",
            Notes = Optional(details.Note) is { } note ? [note] : [],
            CurrencyCode = currency,
            BuyerReferences = details.BuyerReference.Length == 0 ? [] : [new(details.BuyerReference)],
            Seller = MapParty(details.Seller),
            Buyer = MapParty(details.Buyer),
            Payments = string.IsNullOrEmpty(payment.Iban) ? [] : [new PaymentInstruction
            {
                MeansCode = payment.MeansCode,
                PaymentId = Optional(payment.Reference),
                PayeeFinancialAccount = new FinancialAccount
                {
                    Id = new Identifier { Content = payment.Iban },
                    Name = Optional(payment.AccountName),
                    FinancialInstitutionBranch = string.IsNullOrWhiteSpace(payment.Bic) ? null
                        : new Bank
                        {
                            Id = new Identifier { Content = payment.Bic }
                        }
                }
            }],
            PaymentTerms = string.IsNullOrWhiteSpace(details.PaymentTerms) ? null
                : new PaymentTerms { Note = details.PaymentTerms },
            Adjustments = details.DocumentAdjustments.Select(adjustment =>
                MapAdjustment(adjustment, currency, documentLevel: true)).ToInvoiceValues(),
            TaxTotals = [new VatBreakdown
            {
                TaxAmount = Money(invoice.Totals.TaxTotal, currency),
                Subtotals = invoice.VatBreakdown.Select(tax => new VatSubtotal
                {
                    TaxableAmount = Money(tax.TaxableAmount, currency),
                    TaxAmount = Money(tax.TaxAmount, currency),
                    TaxCategory = MapVat(tax.CategoryCode, tax.Rate) with { ExemptionReason = tax.ExemptionReason }
                }).ToInvoiceValues()
            }],
            Totals = new MonetaryTotals
            {
                LineExtensionAmount = Money(invoice.Totals.LineNetTotal, currency),
                TaxExclusiveAmount = Money(invoice.Totals.TaxExclusiveTotal, currency),
                TaxInclusiveAmount = Money(invoice.Totals.TaxInclusiveTotal, currency),
                SumOfAllowancesOnDocumentLevel = Money(invoice.Totals.AllowanceTotal, currency),
                ChargeTotalAmount = Money(invoice.Totals.ChargeTotal, currency),
                PayableAmount = Money(invoice.Totals.PayableAmount, currency)
            },
            Lines = invoice.Lines.Select(line => MapLine(line, currency)).ToInvoiceValues()
        };
    }

    private static Party MapParty(InvoiceParty party) => new()
    {
        EndpointId = new ElectronicAddress { SchemeId = party.EndpointSchemeId, Content = party.EndpointValue },
        PartyName = new PartyName { Name = party.Name },
        PostalAddress = new Address
        {
            StreetName = party.Street,
            City = party.City,
            PostCode = party.Postcode,
            Country = new Country { IdentificationCode = party.CountryCode }
        },
        TaxRegistrations = string.IsNullOrWhiteSpace(party.VatId) ? [] : [new TaxRegistration
        {
            CompanyIdentifier = new() { Content = party.VatId },
            TaxScheme = new TaxScheme { Id = new Identifier { Content = "VAT" } }
        }],
        LegalEntity = new LegalEntity { RegistrationName = party.Name },
        Contact = string.IsNullOrWhiteSpace(party.ContactName) && string.IsNullOrWhiteSpace(party.Email) && string.IsNullOrWhiteSpace(party.Phone)
            && string.IsNullOrWhiteSpace(party.Phone) ? null : new Contact
            {
                Name = Optional(party.ContactName),
                Email = Optional(party.Email),
                Telephone = Optional(party.Phone)
            }
    };

    private static InvoiceLine MapLine(CalculatedInvoiceLine line, string currency) => new()
    {
        Id = new Identifier { Content = line.Input.Id },
        InvoicedQuantity = new Quantity { Value = line.Input.Quantity, UnitCode = line.Input.UnitCode },
        LineExtensionAmount = Money(line.NetAmount, currency),
        Allowances = line.Input.Adjustments.Select(adjustment =>
            MapAdjustment(adjustment, currency, documentLevel: false)).ToInvoiceValues(),
        Item = new Item
        {
            Name = line.Input.Name,
            Description = Optional(line.Input.Description),
            ClassifiedTaxCategory = MapVat(line.Input.Vat.CategoryCode, line.Input.Vat.Rate)
        },
        PriceDetails = new Price
        {
            PriceAmount = Money(line.Input.UnitPrice, currency),
            PriceBaseQuantity = new Quantity { Value = 1m, UnitCode = line.Input.UnitCode }
        }
    };

    private static Adjustment MapAdjustment(InvoiceAdjustmentInput adjustment, string currency,
        bool documentLevel) => new()
    {
        ChargeIndicator = adjustment.IsCharge,
        AllowanceReason = adjustment.Reason,
        AllowanceAmount = Money(adjustment.Amount, currency),
        TaxCategory = documentLevel
            ? MapVat(adjustment.Vat!.CategoryCode, adjustment.Vat.Rate)
            : null
    };

    private static TaxCategory MapVat(string categoryCode, decimal rate) => new()
    {
        Id = new Identifier { Content = categoryCode },
        Percent = rate,
        TaxScheme = new TaxScheme { Id = new Identifier { Content = "VAT" } }
    };

    private static Amount Money(decimal value, string currency) => new() { Value = value, CurrencyCode = currency };

    private static string? Optional(string? value) => string.IsNullOrWhiteSpace(value) ? null : value;
}
