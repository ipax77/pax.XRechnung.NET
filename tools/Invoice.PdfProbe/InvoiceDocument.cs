using MiPdf.Layout;
using pax.XRechnung.Pdf;
using static pax.XRechnung.Pdf.InvoiceLayout;

namespace Invoice.PdfProbe;

internal static class InvoiceDocument
{
    internal static byte[] Render(FixtureInvoice invoice, byte[] xml)
    {
        var view = new InvoiceLayout();
        return view.Render(xml, invoice.Seller.Name, invoice.Buyer.Name, invoice.Number, invoice.IssueDate,
            $"Lieferdatum: {Date(invoice.DeliveryDate)}", invoice.Currency, layout =>
        {
            view.Parties(layout, PartyBlock("Rechnung von", invoice.Seller), PartyBlock("Rechnung an", invoice.Buyer));
            var items = view.Items();
            foreach (var line in invoice.Lines)
            {
                var description = new Cell().Add(view.Text(line.Name, font: view.SemiBold))
                    .Add(view.Text($"Art.-Nr. {line.SellerId}\nGTIN {line.GlobalId}", 8, color: Muted));
                view.AddDescription(description, line.Description);
                view.AddLine(items, line.Id, description, line.Quantity, line.Unit, line.UnitPrice,
                    line.VatRate, line.VatCategory, line.NetAmount);
            }
            layout.Add(items);
            var totals = invoice.Totals;
            view.Summary(layout, invoice.Currency, invoice.Taxes.Select(t => (t.Category, t.Rate, t.Basis, t.Tax)),
                [("Positionssumme", totals.Lines), ("Zuschläge", totals.Charges), ("Nachlässe", totals.Allowances),
                 ("Nettobetrag", totals.Net), ("Umsatzsteuer", totals.Tax), ("Gesamtbetrag", totals.Gross),
                 ("Bereits bezahlt", totals.Prepaid)], totals.Payable);
            layout.Add(view.Text("Zahlungsbedingungen", font: view.SemiBold));
            layout.Add(view.Text(invoice.PaymentTerms, after: 16));
            foreach (var note in invoice.Notes)
                layout.Add(view.Text(note, 9, color: Muted, after: 16));
        });

        Cell PartyBlock(string label, Party party)
        {
            var cell = view.Party(label, party.Name, party.Street, party.Postcode, party.City, party.Country);
            foreach (var identifier in party.Identifiers)
                cell.Add(view.Text(identifier, 8, color: Muted));
            return cell;
        }
    }
}
