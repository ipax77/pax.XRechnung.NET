using pax.XRechnung.NET.Invoicing;

namespace pax.XRechnung.NET.tests;

internal static class RichInvoiceSamples
{
    internal static InvoiceInput MixedVat(bool lineCharge = false) => new()
    {
        Number = lineCharge ? "POC-2026-002" : "POC-2026-001",
        IssueDate = new DateOnly(2026, 12, 1),
        DueDate = new DateOnly(2026, 12, 15),
        CurrencyCode = "EUR",
        BuyerReference = "04011000-12345-34",
        Note = "Vielen Dank für Ihren Auftrag. Grüße aus München!",
        PaymentTerms = "Zahlbar ohne Abzug bis zum 15.12.2026.",
        Seller = new InvoiceParty
        {
            Name = "Musterlösungen GmbH", Street = "Lieferantenstraße 20", City = "München",
            Postcode = "80333", CountryCode = "DE", VatId = "DE123456789",
            EndpointSchemeId = "EM", EndpointValue = "rechnung@example.com",
            ContactName = "Erika Muster", Email = "rechnung@example.com", Phone = "+49 89 1234567"
        },
        Buyer = new InvoiceParty
        {
            Name = "Kunden AG", Street = "Kundenstraße 15", City = "Frankfurt am Main",
            Postcode = "60311", CountryCode = "DE", EndpointSchemeId = "EM",
            EndpointValue = "einkauf@example.org"
        },
        Payment = new InvoicePayment
        {
            MeansCode = "30", Iban = "DE89 3704 0044 0532 0130 00", Bic = "COBADEFFXXX",
            AccountName = "Musterlösungen GmbH", Reference = "KUNDE-42"
        },
        Lines =
        [
            new InvoiceLineInput
            {
                Id = "1", Name = "Beratung", Description = "Konzeption & Prüfung der Schnittstelle für München.",
                Quantity = 2.5m, UnitCode = "HUR", UnitPrice = 19.995m, Vat = Vat(19m),
                Adjustments = lineCharge
                    ? [new() { Amount = 2.35m, Reason = "Projekt-Rabatt" },
                       new() { IsCharge = true, Amount = 1.11m, Reason = "Zusätzliche Vorbereitung" }]
                    : [new() { Amount = 2.35m, Reason = "Projekt-Rabatt" }]
            },
            new InvoiceLineInput
            {
                Id = "2", Name = "Fachliteratur", Quantity = 3.125m, UnitCode = "H87",
                UnitPrice = 8.888m, Vat = Vat(7m)
            },
            new InvoiceLineInput
            {
                Id = "3", Name = "Umsetzung", Quantity = 0.75m, UnitCode = "HUR",
                UnitPrice = 100.125m, Vat = Vat(19m)
            }
        ],
        DocumentAdjustments =
        [
            new() { Amount = 5.10m, Reason = "Treuerabatt Beratung", Vat = Vat(19m) },
            new() { Amount = 1.23m, Reason = "Treuerabatt Fachliteratur", Vat = Vat(7m) },
            new() { IsCharge = true, Amount = 2.50m, Reason = "Versand Beratung", Vat = Vat(19m) },
            new() { IsCharge = true, Amount = 0.77m, Reason = "Versand Fachliteratur", Vat = Vat(7m) }
        ]
    };

    internal static InvoiceVat Vat(decimal rate) => new() { CategoryCode = "S", Rate = rate };
}
