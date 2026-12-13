using System.Globalization;
using System.Text;
using MiPdf;
using MiPdf.Fonts;
using MiPdf.Graphics;
using MiPdf.Invoicing;
using MiPdf.Layout;

namespace pax.XRechnung.Pdf;

// Each document owns its font subsets. The fixture probe uses the same layout
// with its own projection of the original, byte-preserved FeRD invoice.
internal sealed class InvoiceLayout
{
    private static readonly CultureInfo German = CultureInfo.GetCultureInfo("de-DE");
    private static readonly PdfColor Ink = PdfColor.FromHex("#20354A");
    internal static readonly PdfColor Muted = PdfColor.FromHex("#536270");
    private const double Margin = 36;
    private static readonly double Width = PageSize.A4.Width - 2 * Margin;
    private readonly PdfTrueTypeFont regular = LoadFont("Regular");
    internal readonly PdfTrueTypeFont SemiBold = LoadFont("SemiBold");
    private readonly PdfTrueTypeFont bold = LoadFont("Bold");
    private bool shadeLine;

    private static PdfTrueTypeFont LoadFont(string weight)
    {
        using var stream = typeof(InvoiceLayout).Assembly.GetManifestResourceStream(
            $"pax.XRechnung.Pdf.Fonts.Lato-{weight}.ttf")
            ?? throw new InvalidOperationException($"Missing embedded Lato {weight} font.");
        return PdfTrueTypeFont.FromStream(stream);
    }

    internal static string Money(decimal amount) => amount.ToString("N2", German);
    internal static string Number(decimal value) => value.ToString("0.############################", German);
    internal static string Date(DateOnly value) => value.ToString("dd.MM.yyyy", German);

    private static string CheckedText(string value, PdfFont font)
    {
        var text = value.ReplaceLineEndings("\n").Replace('\t', ' ');
        foreach (var rune in text.EnumerateRunes())
            if (rune.Value != '\n' && !font.CanDisplay(rune.Value))
                throw new InvalidDataException($"Lato cannot display invoice character U+{rune.Value:X4}.");
        return text;
    }

    internal Paragraph Text(string value, double size = 10, PdfFont? font = null,
        PdfColor? color = null, double after = 3, TextAlignment alignment = TextAlignment.Left) =>
        new(CheckedText(value, font ?? regular), font ?? regular, size)
        {
            Color = color ?? Ink, SpacingAfter = after, Alignment = alignment, Kerning = false, LineSpacing = 1.03
        };

    // The header repeats on each page. Reserve its actual height before laying out the body.
    private static List<string> HeaderLines(string value, PdfFont font, double size)
    {
        var lines = new List<string>();
        var line = new StringBuilder();
        double width = 0;
        foreach (var rune in CheckedText(value, font).EnumerateRunes())
        {
            double advance = font.GetTextWidth(rune.ToString(), size);
            if (rune.Value == '\n' || width + advance > (Width - 18) / 2)
            {
                var current = line.ToString();
                int space = current.LastIndexOf(' ');
                line.Clear();
                if (rune.Value != '\n' && space > 0 && !Rune.IsWhiteSpace(rune))
                {
                    lines.Add(current[..space]);
                    line.Append(current.AsSpan(space + 1));
                }
                else
                {
                    lines.Add(current);
                }
                width = font.GetTextWidth(line.ToString(), size);
                if (Rune.IsWhiteSpace(rune)) continue;
            }
            line.Append(rune);
            width += advance;
        }
        lines.Add(line.ToString());
        return lines;
    }

    internal byte[] Render(byte[] xml, string seller, string buyer, string number, DateOnly issue,
        string secondDate, string currency, Action<LayoutDocument> compose)
    {
        using var pdf = PdfDocument.Create();
        pdf.Info.Title = $"Rechnung {number}";
        pdf.Info.Author = seller;
        pdf.Info.Subject = $"Rechnung an {buyer}";
        pdf.Language = "de-DE";
        var names = HeaderLines(seller, SemiBold, 17);
        var numbers = HeaderLines($"Nr. {number}", bold, 13);
        double top = Margin + Math.Max(names.Count * 21 + 32, numbers.Count * 16 + 39) + 18;
        if (top > PageSize.A4.Height / 2)
            throw new InvalidDataException("Invoice header is too long to repeat on an A4 page.");

        using (var layout = new LayoutDocument(pdf, PageSize.A4, new Thickness(Margin, top, Margin, 64)))
        {
            layout.Header = page =>
            {
                double y = page.PageArea.Top - Margin;
                foreach (var name in names)
                {
                    page.Canvas.DrawText(name, SemiBold, 17, Margin, y - 16, Ink);
                    y -= 21;
                }
                page.Canvas.DrawText("RECHNUNG", bold, 26, Margin, y - 25, Ink);
                y = page.PageArea.Top - Margin;
                foreach (var id in numbers)
                {
                    page.Canvas.DrawText(id, bold, 13, page.ContentArea.Right, y - 13, Ink, TextAlignment.Right);
                    y -= 16;
                }
                foreach (var line in new[] { $"Rechnungsdatum: {Date(issue)}", secondDate, $"Währung: {currency}" })
                    page.Canvas.DrawText(CheckedText(line, regular), regular, 10, page.ContentArea.Right,
                        y -= 13, Ink, TextAlignment.Right);
            };
            layout.Footer = page =>
            {
                var label = $"Rechnung {number}";
                if (numbers.Count == 1 && regular.GetTextWidth(label, 8) <= Width - 90)
                    page.Canvas.DrawText(label, regular, 8, Margin, Margin, Muted);
                page.Canvas.DrawText($"Seite {page.PageNumber} / {page.TotalPages}", regular, 10,
                    page.ContentArea.Right, Margin, Ink, TextAlignment.Right);
            };
            compose(layout);
        }

        FacturX.Attach(pdf, xml, FacturXProfile.EN16931);
        return pdf.ToArray();
    }

    private static Table Columns() => new(1, 1) { BorderWidth = 0, CellPadding = 0, SpacingAfter = 14 };

    internal void Parties(LayoutDocument layout, Cell seller, Cell buyer)
    {
        var table = Columns();
        seller.Padding = new Thickness(0, 0, 12, 0);
        buyer.Padding = new Thickness(12, 0, 0, 0);
        table.AddCell(seller);
        table.AddCell(buyer);
        layout.Add(table);
    }

    internal Cell Party(string label, string name, string street, string postcode, string city, string country) =>
        new Cell().Add(Text(label.ToUpperInvariant(), 8, color: Muted))
            .Add(Text(name, 12, SemiBold)).Add(Text($"{street}\n{postcode} {city}\n{country}"));

    internal Table Items()
    {
        var table = new Table(30, Width - 278, 58, 70, 50, 70)
        {
            Font = regular, HeaderFont = SemiBold, HeaderBackground = Ink,
            CellPadding = new Thickness(6, 8), BorderWidth = 0,
            RepeatHeader = true, SplitRowsAcrossPages = true, SpacingAfter = 16
        };
        foreach (var label in new[] { "Nr.", "Beschreibung", "Menge", "Einzelpreis", "MwSt.", "Netto" })
            table.AddHeaderCell(new Cell { Padding = 6 }.Add(Text(label, 9, SemiBold, PdfColor.White, 0)));
        return table;
    }

    internal void AddDescription(Cell cell, string? description)
    {
        if (string.IsNullOrWhiteSpace(description)) return;
        // Allow a page break between paragraphs even when the first row is taller
        // than a page. miPDFlib only splits an oversized row on an empty page.
        foreach (var paragraph in description.ReplaceLineEndings("\n").Split("\n\n"))
            cell.Add(Text(paragraph, 9, after: 5));
    }

    internal void AddLine(Table table, string id, Cell description, decimal quantity, string unit,
        decimal price, decimal rate, string category, decimal net)
    {
        var content = description.Content;
        int first = Math.Min(2, content.Count);
        var item = new Cell();
        foreach (var block in content.Take(first)) item.Add(block);
        var row = new List<Cell> { new Cell().Add(Text(id, after: 0)), item };
        foreach (var value in new[] { $"{Number(quantity)}\n{unit}", Number(price), $"{Number(rate)}%\n{category}", Money(net) })
            row.Add(new Cell().Add(Text(value, 9, after: 0, alignment: TextAlignment.Right)));
        AddRow(row, true, first == content.Count);
        for (int i = first; i < content.Count; i++)
            AddRow([new Cell(), new Cell().Add(content[i]), new Cell(colSpan: 4)], false, i == content.Count - 1);
        shadeLine = !shadeLine;

        void AddRow(List<Cell> cells, bool start, bool end)
        {
            foreach (var cell in cells)
            {
                cell.Padding = new Thickness(6, start ? 8 : 2, 6, end ? 6 : 0);
                if (shadeLine) cell.Background = PdfColor.FromHex("#F3F6F9");
                table.AddCell(cell);
            }
        }
    }

    internal void Summary(LayoutDocument layout, string currency,
        IEnumerable<(string Category, decimal Rate, decimal Basis, decimal Tax)> taxes,
        IEnumerable<(string Label, decimal Amount)> totals, decimal payable)
    {
        var summary = Columns();
        var vat = new Cell { Padding = new Thickness(0, 0, 12, 0) }.Add(Text("Umsatzsteuer", 12, SemiBold, after: 6));
        foreach (var tax in taxes)
        {
            vat.Add(Text($"{tax.Category} / {Number(tax.Rate)}% auf {Money(tax.Basis)} {currency}"));
            vat.Add(Text($"MwSt.: {Money(tax.Tax)} {currency}", font: SemiBold, after: 6));
        }
        summary.AddCell(vat);
        var amounts = new Table(1, 1) { BorderWidth = 0, CellPadding = 0 };
        foreach (var (label, amount) in totals)
        {
            amounts.AddCell(Text(label, after: 5));
            amounts.AddCell(Text($"{Money(amount)} {currency}", after: 5, alignment: TextAlignment.Right));
        }
        amounts.AddCell(Text("Zahlbetrag", 13, bold).SetSpacing(6, 0));
        amounts.AddCell(Text($"{Money(payable)} {currency}", 13, bold, alignment: TextAlignment.Right).SetSpacing(6, 0));
        summary.AddCell(new Cell { Padding = new Thickness(12, 0, 0, 0) }.Add(amounts));
        layout.Add(summary);
    }
}
