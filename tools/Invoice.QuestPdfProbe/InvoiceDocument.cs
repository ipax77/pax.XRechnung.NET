using System.Globalization;
using QuestPDF.Fluent;
using QuestPDF.Helpers;
using QuestPDF.Infrastructure;

namespace Invoice.QuestPdfProbe;

internal static class InvoiceDocument
{
    private static readonly CultureInfo German = CultureInfo.GetCultureInfo("de-DE");
    private const string Ink = "#20354A";
    private const string Muted = "#536270";

    internal static void Render(FixtureInvoice invoice, string outputPath)
    {
        Document.Create(document => document.Page(page =>
        {
            page.Size(PageSizes.A4);
            page.Margin(36);
            page.DefaultTextStyle(style => style.FontFamily("Lato").FontSize(10).FontColor(Ink));
            page.Header().PaddingBottom(18).Row(row =>
            {
                row.RelativeItem().Column(column =>
                {
                    column.Item().Text(invoice.Seller.Name).SemiBold().FontSize(17);
                    column.Item().Text("RECHNUNG").FontSize(26).Bold();
                });
                row.RelativeItem().AlignRight().Column(column =>
                {
                    column.Item().AlignRight().Text($"Nr. {invoice.Number}").Bold().FontSize(13);
                    column.Item().AlignRight().Text($"Rechnungsdatum: {invoice.IssueDate:dd.MM.yyyy}");
                    column.Item().AlignRight().Text($"Lieferdatum: {invoice.DeliveryDate:dd.MM.yyyy}");
                    column.Item().AlignRight().Text($"Währung: {invoice.Currency}");
                });
            });
            page.Content().Column(column =>
            {
                column.Spacing(16);
                column.Item().Row(row =>
                {
                    row.RelativeItem().Element(container => PartyBlock(container, "Rechnung von", invoice.Seller));
                    row.ConstantItem(24);
                    row.RelativeItem().Element(container => PartyBlock(container, "Rechnung an", invoice.Buyer));
                });
                column.Item().Table(table =>
                {
                    table.ColumnsDefinition(columns =>
                    {
                        columns.ConstantColumn(30);
                        columns.RelativeColumn();
                        columns.ConstantColumn(56);
                        columns.ConstantColumn(62);
                        columns.ConstantColumn(50);
                        columns.ConstantColumn(67);
                    });
                    table.Header(header =>
                    {
                        foreach (var label in new[] { "Nr.", "Beschreibung", "Menge", "Preis", "MwSt.", "Netto" })
                            header.Cell().Background(Ink).Padding(6).Text(label).FontColor(Colors.White).SemiBold();
                    });
                    foreach (var line in invoice.Lines)
                    {
                        table.Cell().Element(Cell).Text(line.Id);
                        table.Cell().Element(Cell).Column(item =>
                        {
                            item.Spacing(4);
                            item.Item().Text(line.Name).SemiBold();
                            item.Item().Text($"Art.-Nr. {line.SellerId}\nGTIN {line.GlobalId}").FontSize(8).FontColor(Muted);
                            if (!string.IsNullOrWhiteSpace(line.Description))
                                item.Item().Text(line.Description).FontSize(9);
                        });
                        table.Cell().Element(Cell).AlignRight().Text($"{Decimal(line.Quantity)}\n{line.Unit}");
                        table.Cell().Element(Cell).AlignRight().Text(Decimal(line.UnitPrice));
                        table.Cell().Element(Cell).AlignRight().Text($"{Decimal(line.VatRate)}%\n{line.VatCategory}");
                        table.Cell().Element(Cell).AlignRight().Text(Money(line.NetAmount));
                    }
                });
                column.Item().EnsureSpace(200).Row(row =>
                {
                    row.RelativeItem().Column(taxes =>
                    {
                        taxes.Spacing(6);
                        taxes.Item().Text("Umsatzsteuer").SemiBold().FontSize(12);
                        foreach (var tax in invoice.Taxes)
                        {
                            taxes.Item().Text($"{tax.Category} / {Decimal(tax.Rate)}% auf {Money(tax.Basis)} {invoice.Currency}");
                            taxes.Item().Text($"MwSt.: {Money(tax.Tax)} {invoice.Currency}").SemiBold();
                        }
                    });
                    row.ConstantItem(24);
                    row.RelativeItem().Column(totals =>
                    {
                        totals.Spacing(5);
                        Total(totals, "Positionssumme", invoice.Totals.Lines, invoice.Currency);
                        Total(totals, "Zuschläge", invoice.Totals.Charges, invoice.Currency);
                        Total(totals, "Nachlässe", invoice.Totals.Allowances, invoice.Currency);
                        Total(totals, "Nettobetrag", invoice.Totals.Net, invoice.Currency);
                        Total(totals, "Umsatzsteuer", invoice.Totals.Tax, invoice.Currency);
                        Total(totals, "Gesamtbetrag", invoice.Totals.Gross, invoice.Currency);
                        Total(totals, "Bereits bezahlt", invoice.Totals.Prepaid, invoice.Currency);
                        totals.Item().PaddingVertical(4).LineHorizontal(1).LineColor(Ink);
                        totals.Item().Row(total =>
                        {
                            total.RelativeItem().Text("Zahlbetrag").Bold().FontSize(13);
                            total.AutoItem().Text($"{Money(invoice.Totals.Payable)} {invoice.Currency}").Bold().FontSize(13);
                        });
                    });
                });
                column.Item().Column(terms =>
                {
                    terms.Spacing(5);
                    terms.Item().Text("Zahlungsbedingungen").SemiBold();
                    terms.Item().Text(invoice.PaymentTerms);
                });
                foreach (var note in invoice.Notes)
                    column.Item().Text(note.Replace("\t", " ", StringComparison.Ordinal)).FontSize(9).FontColor(Muted);
            });
            page.Footer().PaddingTop(16).Row(row =>
            {
                row.RelativeItem().Text("FeRD-Beispieldaten | Lokaler Renderer-Probelauf").FontSize(8).FontColor(Muted);
                row.AutoItem().Text(text =>
                {
                    text.Span("Seite ");
                    text.CurrentPageNumber();
                    text.Span(" / ");
                    text.TotalPages();
                });
            });
        }))
        .WithMetadata(new DocumentMetadata
        {
            Title = $"Rechnung {invoice.Number}", Author = invoice.Seller.Name,
            Subject = $"Rechnung an {invoice.Buyer.Name}", Language = "de-DE"
        })
        .WithSettings(new DocumentSettings { PDFA_Conformance = PDFA_Conformance.PDFA_3B })
        .GeneratePdf(outputPath);
    }

    private static IContainer Cell(IContainer cell) => cell.BorderBottom(0.5f).BorderColor("#DBE1E6").PaddingVertical(9).PaddingHorizontal(6);
    private static string Money(decimal amount) => amount.ToString("N2", German);
    private static string Decimal(decimal value) => value.ToString("0.00##", German);
    private static void Total(ColumnDescriptor column, string label, decimal amount, string currency) =>
        column.Item().Row(row =>
        {
            row.RelativeItem().Text(label);
            row.AutoItem().Text($"{Money(amount)} {currency}");
        });
    private static void PartyBlock(IContainer container, string label, Party party) => container.Column(column =>
    {
        column.Spacing(3);
        column.Item().Text(label.ToUpperInvariant()).FontSize(8).FontColor(Muted);
        column.Item().Text(party.Name).SemiBold().FontSize(12);
        column.Item().Text($"{party.Street}\n{party.Postcode} {party.City}\n{party.Country}");
        foreach (var identifier in party.Identifiers)
            column.Item().Text(identifier).FontSize(8).FontColor(Muted);
    });
}
