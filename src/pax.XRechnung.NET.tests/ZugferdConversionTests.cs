using System.Text;
using System.Text.Json;
using System.Xml.Linq;
using pax.XRechnung.NET.AnnotatedDtos;
using pax.XRechnung.NET.Invoicing;
using pax.XRechnung.NET.XmlModels;

namespace pax.XRechnung.NET.tests;

[TestClass]
public sealed class ZugferdConversionTests
{
    private static readonly XNamespace Ram = "urn:un:unece:uncefact:data:standard:ReusableAggregateBusinessInformationEntity:100";

    private static string Example()
    {
        using var stream = typeof(ZugferdConversionTests).Assembly.GetManifestResourceStream("zugferd-invoice.xml")!;
        using var reader = new StreamReader(stream);
        return reader.ReadToEnd();
    }

    private static XmlInvoice Read(string xml)
    {
        var result = ZugferdXmlReader.Read(xml);
        Assert.IsTrue(result.IsSuccess, result.Validation.Error ?? string.Join("\n",
            result.Diagnostics.Select(d => $"{d.Path}: {d.Message}").Concat(result.Validation.Validations.Select(f => f.Message))));
        return result.Invoice!;
    }

    private static XmlInvoice Mixed() => UblInvoiceGenerator.Map(InvoiceCalculator.Calculate(RichInvoiceSamples.MixedVat(true)).Invoice!);

    [TestMethod]
    public void OfficialSamplePreservesTermsWithoutInventingPaymentOrEndpoints()
    {
        var original = Example();
        var invoice = Read(original);
        var xml = ZugferdXmlWriter.Serialize(invoice);
        var output = Read(xml);
        Assert.IsEmpty(invoice.PaymentInstructions);
        Assert.IsEmpty(output.PaymentInstructions);
        Assert.IsFalse(xml.Contains("URIUniversalCommunication", StringComparison.Ordinal));
        Assert.IsFalse(xml.Contains("BusinessProcessSpecifiedDocumentContextParameter", StringComparison.Ordinal));
        Assert.HasCount(2, output.TaxTotal.TaxSubTotal);
        Assert.AreEqual(529.87m, output.LegalMonetaryTotal.PayableAmount.Value);
        Assert.AreEqual(56.87m, output.TaxTotal.TaxAmount.Value);
        Assert.AreEqual("0088", output.SellerParty.Party.Identifiers[1].Id.SchemeIdentifier);
        Assert.AreEqual("4012345001235", output.InvoiceLines[0].Item.StandardIdentifier!.Id.Content);
        Assert.AreEqual(9.90m, output.InvoiceLines[0].PriceDetails.GrossPrice!.Value);
        Assert.StartsWith("#REG#", output.Notes[1]);
        Assert.AreEqual(new DateOnly(2018, 3, 5), output.Delivery!.ActualDeliveryDate!.Value);
        // Compare every leaf and attribute of the independent fixture, ignoring numeric scale.
        static string[] Terms(string text) => XDocument.Parse(text).Descendants().Where(e => !e.HasElements).Select(e =>
        {
            var value = e.Name.LocalName.EndsWith("Amount", StringComparison.Ordinal) ||
                e.Name.LocalName is "RateApplicablePercent" or "BilledQuantity"
                ? ((decimal)e).ToString("G29", System.Globalization.CultureInfo.InvariantCulture) : e.Value;
            return string.Join("/", e.AncestorsAndSelf().Reverse().Select(a => a.Name.LocalName)) +
                string.Join(",", e.Attributes()) + "=" + value;
        }).ToArray();
        CollectionAssert.AreEqual(Terms(original), Terms(xml));
    }

    [TestMethod]
    [DataRow(-1)]
    [DataRow(0)]
    [DataRow(1)]
    public void PreservesDeclaredValuesAcrossCiiDtoAndJson(int cents)
    {
        var invoice = Mixed();
        var line = invoice.InvoiceLines[0];
        line.Id.Content = "work-A";
        line.InvoicePeriod = new() { StartDate = new DateOnly(2026, 12, 1) };
        line.PriceDetails.PriceAmount.Value *= 10m;
        line.PriceDetails.PriceBaseQuantity!.Value = 10m;
        line.PriceDetails.AllowanceCharge = new()
        {
            AllowanceBaseAmount = new() { Value = 200m, CurrencyID = "EUR" },
            AllowanceAmount = new() { Value = 0.05m, CurrencyID = "EUR" }
        };
        var totals = invoice.LegalMonetaryTotal;
        totals.PrepaidAmount = new() { Value = cents == 0 ? 173.51m : 50m, CurrencyID = "EUR" };
        totals.PayableRoundingAmount = new() { Value = cents / 100m, CurrencyID = "EUR" };
        totals.PayableAmount.Value = cents == 0 ? 0m : 123.51m + cents / 100m;
        var xml = ZugferdXmlWriter.Serialize(invoice);
        CollectionAssert.AreEqual(Encoding.UTF8.GetBytes(xml), ZugferdXmlWriter.SerializeUtf8(invoice));
        var mapper = new InvoiceAnnotationMapper();
        var dto = mapper.FromXml(Read(xml));
        var stored = JsonSerializer.Deserialize<InvoiceAnnotationDto>(JsonSerializer.Serialize(dto))!;
        var output = Read(ZugferdXmlWriter.Serialize(mapper.ToXml(stored)));
        Assert.AreEqual(totals.PayableAmount.Value, output.LegalMonetaryTotal.PayableAmount.Value);
        Assert.AreEqual(totals.PayableRoundingAmount.Value, output.LegalMonetaryTotal.PayableRoundingAmount!.Value);
        Assert.AreEqual(totals.PrepaidAmount.Value, output.LegalMonetaryTotal.PrepaidAmount!.Value);
        Assert.HasCount(4, output.AllowanceCharges);
        Assert.HasCount(2, output.TaxTotal.TaxSubTotal);
        Assert.HasCount(2, output.InvoiceLines[0].Allowances);
        Assert.AreEqual("work-A", output.InvoiceLines[0].Id.Content);
        Assert.AreEqual(10m, output.InvoiceLines[0].PriceDetails.PriceBaseQuantity!.Value);
        Assert.AreEqual(200m, output.InvoiceLines[0].PriceDetails.AllowanceCharge!.AllowanceBaseAmount!.Value);
        Assert.AreEqual(199.95m, output.InvoiceLines[0].PriceDetails.PriceAmount.Value);
        Assert.IsNull(output.InvoiceLines[0].InvoicePeriod!.EndDate);
        Assert.AreEqual("KUNDE-42", output.PaymentMeans.PaymentId);
    }

    [TestMethod]
    public void InvalidCodesAndForeignAmountsAreReportedBeforeWriting()
    {
        var model = Mixed();
        model.InvoiceTypeCode = "999";
        model.InvoiceLines[0].InvoicedQuantity.UnitCode = "unknown";
        model.LegalMonetaryTotal.PayableAmount.CurrencyID = "USD";
        var issues = ZugferdXmlWriter.CheckConversion(model);
        Assert.IsTrue(issues.Any(i => i.Path == "BT-3"));
        Assert.IsTrue(issues.Any(i => i.Path.EndsWith("BT-130", StringComparison.Ordinal)));
        Assert.IsTrue(issues.Any(i => i.Path == "BG-22"));
    }

    [TestMethod]
    public void PreservesNamesAddressesAndNonEmailEndpoints()
    {
        var model = Mixed();
        model.PaymentMeans.PaymentMeansTypeCode = "58";
        var seller = model.SellerParty.Party;
        seller.PartyName.Name = "Trading name";
        seller.PartyLegalEntity.CompanyIdentifier = new() { Content = "123456789", SchemeIdentifier = "0002" };
        seller.PostalAddress.AdditionalStreetName = "Building A";
        seller.PostalAddress.BlockName = "Third floor";
        seller.EndpointId = new() { SchemeId = "0088", Content = "4000001123452" };
        var output = Read(ZugferdXmlWriter.Serialize(model));
        var party = output.SellerParty.Party;
        Assert.AreEqual("58", output.PaymentMeans.PaymentMeansTypeCode);
        Assert.AreEqual("0088", party.EndpointId.SchemeId);
        Assert.AreEqual("4000001123452", party.EndpointId.Content);
        Assert.AreEqual("rechnung@example.com", party.Contact!.Email);
        Assert.AreEqual("Trading name", party.PartyName.Name);
        Assert.AreEqual("Musterlösungen GmbH", party.PartyLegalEntity.RegistrationName);
        Assert.AreEqual("0002", party.PartyLegalEntity.CompanyIdentifier!.SchemeIdentifier);
        Assert.AreEqual("Building A", party.PostalAddress.AdditionalStreetName);
        Assert.AreEqual("Third floor", party.PostalAddress.BlockName);
    }

    [TestMethod]
    public void RefusesInconsistentOrUnsupportedDeclarations()
    {
        var invoice = Mixed();
        invoice.LegalMonetaryTotal.PayableAmount.Value += 0.01m;
        invoice.InvoiceLines[0].PriceDetails.PriceAmount.Value += 1m;
        invoice.TaxTotal.TaxSubTotal[0].TaxableAmount.Value += 1m;
        invoice.PaymentMeans.PaymentMeansTypeCode = "48";
        var issues = ZugferdXmlWriter.CheckConversion(invoice);
        foreach (var path in new[] { "BT-115", "BG-25[1]", "BG-23", "BG-16" })
            Assert.IsTrue(issues.Any(i => i.Path == path), path);
        Assert.Throws<NotSupportedException>(() => ZugferdXmlWriter.Serialize(invoice));
    }

    [TestMethod]
    public void ValidButUnmappedBusinessDataIsReported()
    {
        var xml = XDocument.Parse(Example());
        xml.Descendants(Ram + "ApplicableHeaderTradeDelivery").Single().Add(
            new XElement(Ram + "DespatchAdviceReferencedDocument", new XElement(Ram + "IssuerAssignedID", "A-23")));
        var result = ZugferdXmlReader.Read(xml.ToString());
        Assert.IsTrue(result.Validation.IsValid);
        Assert.IsFalse(result.IsSuccess);
        Assert.IsNull(result.Invoice);
        Assert.IsTrue(result.Diagnostics.Any(d => d.Path.Contains("DespatchAdviceReferencedDocument", StringComparison.Ordinal)));
    }

    [TestMethod]
    public void RejectsInvalidInputBeforeMapping()
    {
        foreach (var input in new[] { "<bad", "<!DOCTYPE x><x/>", Example().Replace("urn:cen.eu:en16931:2017", "unsupported") })
        {
            var result = ZugferdXmlReader.Read(input);
            Assert.IsFalse(result.Validation.IsValid);
            Assert.IsNull(result.Invoice);
        }
        var xml = XDocument.Parse(Example());
        xml.Descendants(Ram + "DuePayableAmount").Single().Value = "1.00";
        var invalid = ZugferdXmlReader.Read(xml.ToString());
        Assert.IsNull(invalid.Invoice);
        Assert.IsTrue(invalid.Validation.Validations.Any(f => f.Message.Contains("BR-CO-16", StringComparison.Ordinal)));
    }
}
