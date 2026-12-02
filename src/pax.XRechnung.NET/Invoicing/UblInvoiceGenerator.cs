using pax.XRechnung.NET.XmlModels;

namespace pax.XRechnung.NET.Invoicing;

/// <summary>Maps a centrally calculated invoice to the XRechnung 3.0 UBL representation.</summary>
public static class UblInvoiceGenerator
{
    /// <summary>Creates a detached UBL model, preserving the snapshot's calculated amounts.</summary>
    /// <param name="invoice">A valid snapshot produced by <see cref="InvoiceCalculator"/>.</param>
    /// <returns>A new UBL model; changes to it do not affect the snapshot.</returns>
    public static XmlInvoice Map(CalculatedInvoice invoice)
    {
        ArgumentNullException.ThrowIfNull(invoice);
        var details = invoice.Details;
        var currency = details.CurrencyCode;
        var payment = details.Payment;

        return new XmlInvoice
        {
            Id = new Identifier { Content = details.Number },
            IssueDate = details.IssueDate,
            DueDate = details.DueDate,
            InvoiceTypeCode = "380",
            Note = Optional(details.Note),
            DocumentCurrencyCode = currency,
            BuyerReference = details.BuyerReference,
            SellerParty = new XmlSellerParty { Party = MapParty(details.Seller) },
            BuyerParty = new XmlBuyerParty { Party = MapParty(details.Buyer) },
            PaymentMeans = new XmlPaymentMeans
            {
                PaymentMeansTypeCode = payment.MeansCode,
                PaymentId = Optional(payment.Reference),
                PayeeFinancialAccount = new XmlFinancialAccount
                {
                    Id = new Identifier { Content = payment.Iban },
                    Name = Optional(payment.AccountName),
                    FinancialInstitutionBranch = string.IsNullOrWhiteSpace(payment.Bic) ? null
                        : new XmlFinancialInstitutionBranch
                        {
                            Id = new Identifier { Content = payment.Bic }
                        }
                }
            },
            PaymentTerms = string.IsNullOrWhiteSpace(details.PaymentTerms) ? null
                : new XmlPaymentTerms { Note = details.PaymentTerms },
            AllowanceCharges = details.DocumentAdjustments.Select(adjustment =>
                MapAdjustment(adjustment, currency, documentLevel: true)).ToList(),
            TaxTotal = new XmlVatBreakdown
            {
                TaxAmount = Money(invoice.Totals.TaxTotal, currency),
                TaxSubTotal = invoice.VatBreakdown.Select(tax => new XmlTaxSubTotal
                {
                    TaxableAmount = Money(tax.TaxableAmount, currency),
                    TaxAmount = Money(tax.TaxAmount, currency),
                    TaxCategory = MapVat(tax.CategoryCode, tax.Rate)
                }).ToList()
            },
            LegalMonetaryTotal = new XmlMonetaryTotal
            {
                LineExtensionAmount = Money(invoice.Totals.LineNetTotal, currency),
                TaxExclusiveAmount = Money(invoice.Totals.TaxExclusiveTotal, currency),
                TaxInclusiveAmount = Money(invoice.Totals.TaxInclusiveTotal, currency),
                SumOfAllowancesOnDocumentLevel = Money(invoice.Totals.AllowanceTotal, currency),
                ChargeTotalAmount = Money(invoice.Totals.ChargeTotal, currency),
                PayableAmount = Money(invoice.Totals.PayableAmount, currency)
            },
            InvoiceLines = invoice.Lines.Select(line => MapLine(line, currency)).ToList()
        };
    }

    /// <summary>Serializes a snapshot using the existing UBL writer without recalculating it.</summary>
    /// <param name="invoice">A valid snapshot produced by <see cref="InvoiceCalculator"/>.</param>
    /// <returns>UTF-8-declared XRechnung UBL XML ready for local validation.</returns>
    public static string Serialize(CalculatedInvoice invoice) => XmlInvoiceWriter.Serialize(Map(invoice));

    private static XmlParty MapParty(InvoiceParty party) => new()
    {
        EndpointId = new XmlEndpointId { SchemeId = party.EndpointSchemeId, Content = party.EndpointValue },
        PartyName = new XmlPartyName { Name = party.Name },
        PostalAddress = new XmlPostalAddress
        {
            StreetName = party.Street,
            City = party.City,
            PostCode = party.Postcode,
            Country = new XmlCountry { IdentificationCode = party.CountryCode }
        },
        PartyTaxScheme = string.IsNullOrWhiteSpace(party.VatId) ? null : new XmlPartyTaxScheme
        {
            CompanyId = party.VatId,
            TaxScheme = new XmlTaxScheme { Id = new Identifier { Content = "VAT" } }
        },
        PartyLegalEntity = new XmlPartyLegalEntity { RegistrationName = party.Name },
        Contact = string.IsNullOrWhiteSpace(party.ContactName) && string.IsNullOrWhiteSpace(party.Email)
            && string.IsNullOrWhiteSpace(party.Phone) ? null : new XmlContact
            {
                Name = Optional(party.ContactName),
                Email = Optional(party.Email),
                Telephone = Optional(party.Phone)
            }
    };

    private static XmlInvoiceLine MapLine(CalculatedInvoiceLine line, string currency) => new()
    {
        Id = new Identifier { Content = line.Input.Id },
        InvoicedQuantity = new Quantity { Value = line.Input.Quantity, UnitCode = line.Input.UnitCode },
        LineExtensionAmount = Money(line.NetAmount, currency),
        Allowances = line.Input.Adjustments.Select(adjustment =>
            MapAdjustment(adjustment, currency, documentLevel: false)).ToList(),
        Item = new XmlItem
        {
            Name = line.Input.Name,
            Description = Optional(line.Input.Description),
            ClassifiedTaxCategory = MapVat(line.Input.Vat.CategoryCode, line.Input.Vat.Rate)
        },
        PriceDetails = new XmlPrice
        {
            PriceAmount = Money(line.Input.UnitPrice, currency),
            PriceBaseQuantity = new Quantity { Value = 1m, UnitCode = line.Input.UnitCode }
        }
    };

    private static XmlAllowanceCharge MapAdjustment(InvoiceAdjustmentInput adjustment, string currency,
        bool documentLevel) => new()
    {
        ChargeIndicator = adjustment.IsCharge,
        AllowanceReason = adjustment.Reason,
        AllowanceAmount = Money(adjustment.Amount, currency),
        TaxCategory = documentLevel
            ? MapVat(adjustment.Vat!.CategoryCode, adjustment.Vat.Rate)
            : null
    };

    private static XmlTaxCategory MapVat(string categoryCode, decimal rate) => new()
    {
        Id = new Identifier { Content = categoryCode },
        Percent = rate,
        TaxScheme = new XmlTaxScheme { Id = new Identifier { Content = "VAT" } }
    };

    private static Amount Money(decimal value, string currency) => new() { Value = value, CurrencyID = currency };

    private static string? Optional(string? value) => string.IsNullOrWhiteSpace(value) ? null : value;
}
