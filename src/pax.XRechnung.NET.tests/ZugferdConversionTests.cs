using System.Text;
using System.Text.Json;
using System.Xml.Linq;
using pax.XRechnung.NET.AnnotatedDtos;
using pax.XRechnung.NET.BaseDtos;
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
    public void SeparateAdviceAndPrecedingReferencesSurvive()
    {
        var invoice = Read(Example());
        invoice.DespatchDocumentReference = new() { Id = new() { Content = "D-23" } };
        invoice.ReceiptDocumentReference = new() { Id = new() { Content = "R-45" } };
        invoice.BillingReferences =
        [
            new() { InvoiceDocumentReference = new() { Id = new() { Content = "A" }, IssueDate = new DateOnly(2025, 1, 23) } },
            new() { InvoiceDocumentReference = new() { Id = new() { Content = "B" } } }
        ];
        var output = Read(ZugferdXmlWriter.Serialize(invoice));
        Assert.AreEqual("D-23", output.DespatchDocumentReference!.Id.Content);
        Assert.AreEqual("R-45", output.ReceiptDocumentReference!.Id.Content);
        Assert.AreEqual("A", output.BillingReferences[0].InvoiceDocumentReference.Id.Content);
        Assert.AreEqual(new DateOnly(2025, 1, 23), output.BillingReferences[0].InvoiceDocumentReference.IssueDate!.Value);
        Assert.AreEqual("B", output.BillingReferences[1].InvoiceDocumentReference.Id.Content);
        Assert.IsNull(output.BillingReferences[1].InvoiceDocumentReference.IssueDate);
        invoice.ProjectReference = new() { ProjectName = "Name without ID" };
        Assert.AreEqual("BT-11", ZugferdXmlWriter.CheckConversion(invoice).Single().Path);
    }

    [TestMethod]
    public void UnmappedFieldIsReported()
    {
        var model = Mixed();
        model.PaymentMeans.Id = new() { Content = "Unsupported payment ID" };
        Assert.AreEqual("BG-16", ZugferdXmlWriter.CheckConversion(model).Single().Path);
    }

    [TestMethod]
    public void PriceBaseUsesExactHalfCentRounding()
    {
        var model = Mixed();
        var line = model.InvoiceLines[0];
        line.InvoicedQuantity.Value = 3;
        line.PriceDetails.PriceBaseQuantity!.Value = 6;
        foreach (var price in new[] { 1.0099999999999999999999999999m, 1.01m, 1.0100000000000000000000000001m })
        {
            line.PriceDetails.PriceAmount.Value = price;
            line.Allowances.Clear();
            line.LineExtensionAmount.Value = price < 1.01m ? 0.50m : 0.51m;
            Assert.IsFalse(ZugferdXmlWriter.CheckConversion(model).Any(d => d.Path == "BG-25[1]"));
        }
        line.PriceDetails.AllowanceCharge = new()
        {
            AllowanceBaseAmount = new() { Value = 2m, CurrencyID = "EUR" },
            AllowanceAmount = new() { Value = 0.99m, CurrencyID = "EUR" }
        };
        Assert.IsTrue(ZugferdXmlWriter.CheckConversion(model).Any(d => d.Path == "BG-25[1]" && d.Message.Contains("BT-147")));
    }

    [TestMethod]
    public void PreservesProjectAndOptionalPaymentInBothDtoFamilies()
    {
        foreach (var example in new[] { "EN16931_Elektron.xml", "EN16931_SEPA_Prenotification.xml", "zugferd-invoice.xml" })
        {
            using var reader = new StreamReader(GetType().Assembly.GetManifestResourceStream(example)!);
            var original = Read(reader.ReadToEnd());
            var plain = new InvoiceMapper();
            var annotated = new InvoiceAnnotationMapper();
            foreach (var invoice in new[]
            {
                plain.ToXml(JsonRoundTrip(plain.FromXml(original))),
                annotated.ToXml(JsonRoundTrip(annotated.FromXml(original)))
            })
            {
                var mapped = Read(ZugferdXmlWriter.Serialize(invoice));
                if (example == "EN16931_Elektron.xml")
                {
                    Assert.AreEqual("13130162", mapped.ProjectReference!.Id.Content);
                    Assert.AreEqual("Projekt", mapped.ProjectReference.ProjectName);
                    Assert.Throws<NotSupportedException>(() => InvoiceWriter.Serialize(mapped, InvoiceFormat.XRechnungUbl));
                }
                else if (example == "EN16931_SEPA_Prenotification.xml")
                {
                    var mandate = mapped.PaymentInstructions.Single().PaymentMandate!;
                    Assert.AreEqual("REF A-123", mandate.Id.Content);
                    Assert.AreEqual("DE21860000000086001055", mandate.PayerFinancialAccount.Id.Content);
                    Assert.AreEqual("DE98ZZZ09999999999", mapped.SellerParty.Party.Identifiers.Single(i => i.Id.SchemeIdentifier == "SEPA").Id.Content);
                }
                else Assert.IsEmpty(mapped.PaymentInstructions);
            }
        }
        Assert.IsFalse(JsonSerializer.Deserialize<InvoiceBaseDto>("{}")!.OmitPaymentInstructions);
        Assert.IsFalse(JsonSerializer.Deserialize<InvoiceAnnotationDto>("{}")!.OmitPaymentInstructions);
    }

    private static T JsonRoundTrip<T>(T value) => JsonSerializer.Deserialize<T>(JsonSerializer.Serialize(value))!;

    [TestMethod]
    [DataRow("3", "5")]
    [DataRow("35", "29")]
    [DataRow("432", "72")]
    public void SeparatesTaxPointObjectAndDocumentRoles(string ublCode, string ciiCode)
    {
        var model = Mixed();
        model.InvoicePeriod = new() { DescriptionCode = ublCode };
        model.ObjectIdentifier = new() { Content = "Object", SchemeIdentifier = "ABT" };
        model.InvoiceLines[0].DocumentReference = new()
        {
            DocumentTypeCode = "130", Id = new() { Content = "Line object", SchemeIdentifier = "ABT" }
        };
        model.AdditionalDocumentReferences.Add(new() { Id = new() { Content = "Document" }, DocumentDescription = "Attachment" });
        model.OriginatorDocumentReference = new() { Id = new() { Content = "Tender" } };
        model.TaxCurrencyCode = "USD";
        model.TaxTotals.Insert(0, new() { TaxAmount = new() { CurrencyID = "USD", Value = 22.11m } });
        var xml = ZugferdXmlWriter.Serialize(model);
        Assert.AreEqual(ciiCode, XDocument.Parse(xml).Descendants(Ram + "DueDateTypeCode").Single().Value);
        var mapper = new InvoiceMapper();
        var output = mapper.ToXml(JsonRoundTrip(mapper.FromXml(Read(xml))));
        Assert.AreEqual(ublCode, output.InvoicePeriod!.DescriptionCode);
        Assert.AreEqual("Object", output.ObjectIdentifier!.Content);
        Assert.AreEqual("ABT", output.ObjectIdentifier.SchemeIdentifier);
        Assert.AreEqual("Line object", output.InvoiceLines[0].ObjectIdentifier);
        Assert.AreEqual("ABT", output.InvoiceLines[0].DocumentReference!.Id.SchemeIdentifier);
        Assert.AreEqual("Tender", output.OriginatorDocumentReference!.Id.Content);
        Assert.AreEqual("Attachment", output.AdditionalDocumentReferences.Single(d => d.Id.Content == "Document").DocumentDescription);
        Assert.AreEqual(22.11m, output.TaxTotals.Single(t => t.TaxAmount.CurrencyID == "USD").TaxAmount.Value);
        Assert.AreEqual(model.TaxTotal.TaxAmount.Value, output.TaxTotal.TaxAmount.Value);
        output.TaxPointDate = new DateOnly(2026, 1, 1);
        Assert.AreEqual("BT-7/8", ZugferdXmlWriter.CheckConversion(output).Single().Path);
    }

    [TestMethod]
    public void ConflictingRemittanceAndCardNetworkAreRejected()
    {
        var invoice = Mixed();
        invoice.PaymentInstructions.Add(new()
        {
            PaymentMeansTypeCode = "58", PaymentId = "other", PayeeFinancialAccount = invoice.PaymentMeans.PayeeFinancialAccount
        });
        Assert.AreEqual("BT-83", ZugferdXmlWriter.CheckConversion(invoice).Single().Path);
        invoice.PaymentInstructions = [new()
        {
            PaymentMeansTypeCode = "48", PaymentCardInformation = new() { Number = "1234", NetworkId = "custom" }
        }];
        Assert.AreEqual("BG-18", ZugferdXmlWriter.CheckConversion(invoice).Single().Path);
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
