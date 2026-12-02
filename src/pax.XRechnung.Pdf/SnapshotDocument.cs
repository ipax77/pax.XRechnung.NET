using System.Globalization;
using pax.XRechnung.NET.Invoicing;
using QuestPDF.Fluent;
using QuestPDF.Helpers;
using QuestPDF.Infrastructure;

namespace pax.XRechnung.Pdf;

internal static class SnapshotDocument
{
    private static readonly CultureInfo German = CultureInfo.GetCultureInfo("de-DE");
    private const string Ink = "#20354A";
    private const string Muted = "#536270";

    internal static void Render(CalculatedInvoice invoice, string outputPath)
    {
        var details = invoice.Details;
        var currency = details.CurrencyCode;
        Document.Create(document => document.Page(page =>
        {
            page.Size(PageSizes.A4);
            page.Margin(36);
            page.DefaultTextStyle(style => style.FontFamily("Lato").FontSize(10).FontColor(Ink));
            page.Header().PaddingBottom(18).Row(row =>
            {
                row.RelativeItem().Column(column =>
                {
                    column.Item().Text(details.Seller.Name).SemiBold().FontSize(17);
                    column.Item().Text("RECHNUNG").FontSize(26).Bold();
                });
                row.ConstantItem(18);
                row.RelativeItem().AlignRight().Column(column =>
                {
                    column.Item().AlignRight().Text($"Nr. {details.Number}").Bold().FontSize(13);
                    column.Item().AlignRight().Text($"Rechnungsdatum: {Date(details.IssueDate)}");
                    column.Item().AlignRight().Text($"Fällig am: {Date(details.DueDate)}");
                    column.Item().AlignRight().Text($"Währung: {currency}");
                });
            });
            page.Content().Column(column =>
            {
                column.Spacing(16);
                column.Item().Row(row =>
                {
                    row.RelativeItem().Element(container => PartyBlock(container, "Rechnung von", details.Seller));
                    row.ConstantItem(24);
                    row.RelativeItem().Element(container => PartyBlock(container, "Rechnung an", details.Buyer));
                });
                column.Item().Text($"Käuferreferenz: {details.BuyerReference}");
                column.Item().Table(table =>
                {
                    table.ColumnsDefinition(columns =>
                    {
                        columns.ConstantColumn(30);
                        columns.RelativeColumn();
                        columns.ConstantColumn(58);
                        columns.ConstantColumn(70);
                        columns.ConstantColumn(50);
                        columns.ConstantColumn(70);
                    });
                    table.Header(header =>
                    {
                        foreach (var label in new[] { "Nr.", "Beschreibung", "Menge", "Einzelpreis", "MwSt.", "Netto" })
                            header.Cell().Background(Ink).Padding(6).Text(label).FontColor(Colors.White).FontSize(9).SemiBold();
                    });
                    foreach (var line in invoice.Lines)
                    {
                        var input = line.Input;
                        table.Cell().Element(Cell).Text(input.Id);
                        table.Cell().Element(Cell).Column(item =>
                        {
                            item.Spacing(5);
                            item.Item().Text(input.Name).SemiBold();
                            if (!string.IsNullOrEmpty(input.Description))
                                item.Item().Text(input.Description).FontSize(9);
                            foreach (var adjustment in input.Adjustments)
                            {
                                var kind = adjustment.IsCharge ? "Zuschlag" : "Nachlass";
                                var sign = adjustment.IsCharge ? "+" : "-";
                                item.Item().Text($"{kind}: {adjustment.Reason}\n{sign}{Money(adjustment.Amount)} {currency}")
                                    .FontSize(9).FontColor(Muted);
                            }
                        });
                        table.Cell().Element(Cell).AlignRight().Text($"{Number(input.Quantity)}\n{input.UnitCode}").FontSize(9);
                        table.Cell().Element(Cell).AlignRight().Text(Number(input.UnitPrice)).FontSize(9);
                        table.Cell().Element(Cell).AlignRight().Text($"{Number(input.Vat.Rate)}%\n{input.Vat.CategoryCode}").FontSize(9);
                        table.Cell().Element(Cell).AlignRight().Text(Money(line.NetAmount)).FontSize(9);
                    }
                });
                if (details.DocumentAdjustments.Count > 0)
                    column.Item().Element(container => DocumentAdjustments(container, details.DocumentAdjustments, currency));
                column.Item().EnsureSpace(175).Row(row =>
                {
                    row.RelativeItem().Column(taxes =>
                    {
                        taxes.Spacing(6);
                        taxes.Item().Text("Umsatzsteuer").SemiBold().FontSize(12);
                        foreach (var tax in invoice.VatBreakdown)
                        {
                            taxes.Item().Text($"{tax.CategoryCode} / {Number(tax.Rate)}% auf {Money(tax.TaxableAmount)} {currency}");
                            taxes.Item().Text($"MwSt.: {Money(tax.TaxAmount)} {currency}").SemiBold();
                        }
                    });
                    row.ConstantItem(24);
                    row.RelativeItem().Column(totals =>
                    {
                        totals.Spacing(5);
                        Total(totals, "Positionssumme", invoice.Totals.LineNetTotal, currency);
                        Total(totals, "Nachlässe", invoice.Totals.AllowanceTotal, currency);
                        Total(totals, "Zuschläge", invoice.Totals.ChargeTotal, currency);
                        Total(totals, "Nettobetrag", invoice.Totals.TaxExclusiveTotal, currency);
                        Total(totals, "Umsatzsteuer", invoice.Totals.TaxTotal, currency);
                        Total(totals, "Gesamtbetrag", invoice.Totals.TaxInclusiveTotal, currency);
                        totals.Item().PaddingVertical(4).LineHorizontal(1).LineColor(Ink);
                        totals.Item().Row(total =>
                        {
                            total.RelativeItem().Text("Zahlbetrag").Bold().FontSize(13);
                            total.AutoItem().Text($"{Money(invoice.Totals.PayableAmount)} {currency}").Bold().FontSize(13);
                        });
                    });
                });
                column.Item().Element(container => PaymentBlock(container, details));
                if (!string.IsNullOrEmpty(details.Note))
                    column.Item().Text(details.Note).FontSize(9).FontColor(Muted);
            });
            page.Footer().PaddingTop(16).Row(row =>
            {
                row.RelativeItem().Text($"Rechnung {details.Number}").FontSize(8).FontColor(Muted);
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
            Title = $"Rechnung {details.Number}", Author = details.Seller.Name,
            Subject = $"Rechnung an {details.Buyer.Name}", Language = "de-DE"
        })
        .WithSettings(new DocumentSettings { PDFA_Conformance = PDFA_Conformance.PDFA_3B })
        .GeneratePdf(outputPath);
    }

    private static void DocumentAdjustments(IContainer container,
        IReadOnlyList<InvoiceAdjustmentInput> adjustments, string currency) => container.EnsureSpace(70).Column(column =>
    {
        column.Spacing(6);
        column.Item().Text("Nachlässe und Zuschläge zur Rechnung").SemiBold().FontSize(12);
        foreach (var adjustment in adjustments)
        {
            var kind = adjustment.IsCharge ? "Zuschlag" : "Nachlass";
            var sign = adjustment.IsCharge ? "+" : "-";
            column.Item().EnsureSpace(36).Row(row =>
            {
                row.RelativeItem().Text($"{kind}: {adjustment.Reason}\nMwSt. {adjustment.Vat!.CategoryCode} / {Number(adjustment.Vat.Rate)}%");
                row.ConstantItem(12);
                row.AutoItem().Text($"{sign}{Money(adjustment.Amount)} {currency}");
            });
        }
    });

    private static void PaymentBlock(IContainer container, InvoiceInput details) => container.Column(column =>
    {
        column.Spacing(4);
        column.Item().Text("Zahlung per Überweisung").SemiBold().FontSize(12);
        column.Item().Text($"Zahlungsart: {details.Payment.MeansCode} | Fällig am: {Date(details.DueDate)}");
        if (!string.IsNullOrEmpty(details.Payment.AccountName))
            column.Item().Text($"Kontoinhaber: {details.Payment.AccountName}");
        column.Item().Text($"IBAN: {details.Payment.Iban}");
        if (!string.IsNullOrEmpty(details.Payment.Bic))
            column.Item().Text($"BIC: {details.Payment.Bic}");
        if (!string.IsNullOrEmpty(details.Payment.Reference))
            column.Item().Text($"Verwendungszweck: {details.Payment.Reference}");
        if (!string.IsNullOrEmpty(details.PaymentTerms))
            column.Item().PaddingTop(4).Text(details.PaymentTerms);
    });

    private static void PartyBlock(IContainer container, string label, InvoiceParty party) => container.Column(column =>
    {
        column.Spacing(3);
        column.Item().Text(label.ToUpperInvariant()).FontSize(8).FontColor(Muted);
        column.Item().Text(party.Name).SemiBold().FontSize(12);
        column.Item().Text($"{party.Street}\n{party.Postcode} {party.City}\n{party.CountryCode}");
        if (!string.IsNullOrEmpty(party.VatId))
            column.Item().Text($"USt-IdNr.: {party.VatId}").FontSize(8).FontColor(Muted);
        if (!string.IsNullOrEmpty(party.ContactName))
            column.Item().Text($"Kontakt: {party.ContactName}").FontSize(9);
        if (!string.IsNullOrEmpty(party.Email))
            column.Item().Text(party.Email).FontSize(9);
        if (!string.IsNullOrEmpty(party.Phone))
            column.Item().Text(party.Phone).FontSize(9);
        column.Item().Text($"Elektronische Adresse ({party.EndpointSchemeId}):\n{party.EndpointValue}").FontSize(8).FontColor(Muted);
    });

    private static IContainer Cell(IContainer cell) => cell.BorderBottom(0.5f).BorderColor("#DBE1E6")
        .PaddingVertical(9).PaddingHorizontal(6);
    private static string Money(decimal amount) => amount.ToString("N2", German);
    // Preserve all supplied quantity/price/rate precision; never round displayed business inputs.
    private static string Number(decimal value) => value.ToString("0.############################", German);
    private static string Date(DateOnly value) => value.ToString("dd.MM.yyyy", German);
    private static void Total(ColumnDescriptor column, string label, decimal amount, string currency) =>
        column.Item().Row(row =>
        {
            row.RelativeItem().Text(label);
            row.AutoItem().Text($"{Money(amount)} {currency}");
        });
}
