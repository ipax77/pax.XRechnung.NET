using MiPdf.Graphics;
using MiPdf.Layout;
using pax.XRechnung.NET.Invoicing;
using static pax.XRechnung.Pdf.InvoiceLayout;

namespace pax.XRechnung.Pdf;

internal static class SnapshotDocument
{
    internal static byte[] Render(CalculatedInvoice invoice, byte[] xml)
    {
        var details = invoice.Details;
        var currency = details.CurrencyCode;
        var view = new InvoiceLayout();
        return view.Render(xml, details.Seller.Name, details.Buyer.Name, details.Number, details.IssueDate,
            $"Fällig am: {Date(details.DueDate)}", currency, layout =>
        {
            view.Parties(layout, Party("Rechnung von", details.Seller), Party("Rechnung an", details.Buyer));
            layout.Add(view.Text($"Käuferreferenz: {details.BuyerReference}", after: 16));
            var items = view.Items();
            foreach (var line in invoice.Lines)
            {
                var input = line.Input;
                var item = new Cell().Add(view.Text(input.Name, font: view.SemiBold, after: 5));
                view.AddDescription(item, input.Description);
                foreach (var adjustment in input.Adjustments)
                    item.Add(view.Text($"{Reason(adjustment)}\n{Amount(adjustment)}", 9, color: Muted));
                view.AddLine(items, input.Id, item, input.Quantity, input.UnitCode, input.UnitPrice,
                    input.Vat.Rate, input.Vat.CategoryCode, line.NetAmount);
            }
            layout.Add(items);

            if (details.DocumentAdjustments.Count > 0)
            {
                if (layout.RemainingHeight < 70) layout.NewPage();
                layout.Add(view.Text("Nachlässe und Zuschläge zur Rechnung", 12, view.SemiBold, after: 6));
                var adjustments = new Table(3, 1) { CellPadding = 0, BorderWidth = 0, SpacingAfter = 10 };
                foreach (var adjustment in details.DocumentAdjustments)
                {
                    var vat = adjustment.Vat!;
                    adjustments.AddCell(view.Text($"{Reason(adjustment)}\nMwSt. {vat.CategoryCode} / {Number(vat.Rate)}%", after: 6));
                    adjustments.AddCell(view.Text(Amount(adjustment), alignment: TextAlignment.Right));
                }
                layout.Add(adjustments);
            }

            var totals = invoice.Totals;
            view.Summary(layout, currency,
                invoice.VatBreakdown.Select(tax => (tax.CategoryCode, tax.Rate, tax.TaxableAmount, tax.TaxAmount)),
                [("Positionssumme", totals.LineNetTotal), ("Nachlässe", totals.AllowanceTotal),
                 ("Zuschläge", totals.ChargeTotal), ("Nettobetrag", totals.TaxExclusiveTotal),
                 ("Umsatzsteuer", totals.TaxTotal), ("Gesamtbetrag", totals.TaxInclusiveTotal)], totals.PayableAmount);

            var payment = details.Payment;
            if (layout.RemainingHeight < 70) layout.NewPage();
            layout.Add(view.Text("Zahlung per Überweisung", 12, view.SemiBold));
            layout.Add(view.Text($"Zahlungsart: {payment.MeansCode} | Fällig am: {Date(details.DueDate)}"));
            if (!string.IsNullOrEmpty(payment.AccountName)) layout.Add(view.Text($"Kontoinhaber: {payment.AccountName}"));
            layout.Add(view.Text($"IBAN: {payment.Iban}"));
            if (!string.IsNullOrEmpty(payment.Bic)) layout.Add(view.Text($"BIC: {payment.Bic}"));
            if (!string.IsNullOrEmpty(payment.Reference)) layout.Add(view.Text($"Verwendungszweck: {payment.Reference}"));
            if (!string.IsNullOrEmpty(details.PaymentTerms)) layout.Add(view.Text(details.PaymentTerms));
            if (!string.IsNullOrEmpty(details.Note)) layout.Add(view.Text(details.Note, 9, color: Muted).SetSpacing(12, 0));
        });

        Cell Party(string label, InvoiceParty party)
        {
            var cell = view.Party(label, party.Name, party.Street, party.Postcode, party.City, party.CountryCode);
            if (!string.IsNullOrEmpty(party.VatId)) cell.Add(view.Text($"USt-IdNr.: {party.VatId}", 8, color: Muted));
            if (!string.IsNullOrEmpty(party.ContactName)) cell.Add(view.Text($"Kontakt: {party.ContactName}", 9));
            if (!string.IsNullOrEmpty(party.Email)) cell.Add(view.Text(party.Email, 9));
            if (!string.IsNullOrEmpty(party.Phone)) cell.Add(view.Text(party.Phone, 9));
            return cell.Add(view.Text($"Elektronische Adresse ({party.EndpointSchemeId}):\n{party.EndpointValue}", 8, color: Muted));
        }

        static string Reason(InvoiceAdjustmentInput item) => $"{(item.IsCharge ? "Zuschlag" : "Nachlass")}: {item.Reason}";
        string Amount(InvoiceAdjustmentInput item) => $"{(item.IsCharge ? "+" : "-")}{Money(item.Amount)} {currency}";
    }
}
