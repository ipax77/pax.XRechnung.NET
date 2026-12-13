using Microsoft.VisualStudio.TestTools.UnitTesting;
using pax.XRechnung.CII;
using pax.XRechnung.NET.Invoicing;
using pax.XRechnung.NET.tests;
using pax.XRechnung.Pdf;

namespace pax.XRechnung.Mcp.tests;

[TestClass]
public sealed class InvoicePdfRendererTests
{
    [TestMethod]
    public void Multipage_invoice_preserves_text_and_exact_validated_xml()
    {
        var input = RichInvoiceSamples.MixedVat();
        var paragraphs = Enumerable.Range(1, 50).Select(i =>
            $"Abschnitt{i:D2} Überprüfung der Qualität und der vereinbarten Leistungen für München.").ToArray();
        var invoice = InvoiceCalculator.Calculate(input with
        {
            Lines = [input.Lines[0] with { Description = string.Join("\n\n", paragraphs) }, .. input.Lines.Skip(1)]
        }).Invoice!;
        var pdf = InvoicePdfRenderer.Render(invoice);
        CollectionAssert.AreEqual(CiiInvoiceGenerator.SerializeUtf8(invoice), InvoicePdfRenderer.ExtractInvoice(pdf));

        using var document = UglyToad.PdfPig.PdfDocument.Open(pdf);
        Assert.IsTrue(document.NumberOfPages > 1);
        var pages = document.GetPages().Select(page => page.Text).ToArray();
        for (int i = 0; i < pages.Length; i++)
        {
            StringAssert.Contains(pages[i], "RECHNUNG");
            StringAssert.Contains(pages[i], $"Seite {i + 1} / {pages.Length}");
            if (pages[i].Contains("Abschnitt", StringComparison.Ordinal))
                StringAssert.Contains(pages[i], "Beschreibung");
        }
        var text = string.Concat(pages);
        foreach (var i in Enumerable.Range(1, paragraphs.Length))
            StringAssert.Contains(text, $"Abschnitt{i:D2}");
        StringAssert.Contains(text, "Überprüfung");
        StringAssert.Contains(text, "Zahlbetrag");
    }

    [TestMethod]
    public void Unsupported_glyph_fails_instead_of_printing_a_placeholder()
    {
        var input = RichInvoiceSamples.MixedVat() with { Note = "Invoice \U0001F680" };
        var invoice = InvoiceCalculator.Calculate(input).Invoice!;
        var error = Assert.ThrowsExactly<InvalidDataException>(() => InvoicePdfRenderer.Render(invoice));
        StringAssert.Contains(error.Message, "U+1F680");
    }

    [TestMethod]
    public void Extraction_requires_exactly_one_case_insensitive_factur_x_name()
    {
        using var document = MiPdf.PdfDocument.Create();
        document.AddPage();
        document.AddAttachment("other.xml", [0]);
        Assert.ThrowsExactly<InvalidDataException>(() => InvoicePdfRenderer.ExtractInvoice(document.ToArray()));
        byte[] expected = [0xef, 0xbb, 0xbf, 65, 13, 10];
        document.AddAttachment("FACTUR-X.XML", expected);
        CollectionAssert.AreEqual(expected, InvoicePdfRenderer.ExtractInvoice(document.ToArray()));
        document.AddAttachment("factur-x.xml", [1]);
        Assert.ThrowsExactly<InvalidDataException>(() => InvoicePdfRenderer.ExtractInvoice(document.ToArray()));
    }
}
