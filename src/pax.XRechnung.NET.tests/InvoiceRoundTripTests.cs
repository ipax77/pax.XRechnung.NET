using System.Reflection;
using System.Text.Json;
using System.Xml.Linq;
using System.Xml.Serialization;
using pax.XRechnung.NET.AnnotatedDtos;
using pax.XRechnung.NET.BaseDtos;
using pax.XRechnung.NET.Invoicing;
using pax.XRechnung.NET.XmlModels;

namespace pax.XRechnung.NET.tests;

[TestClass]
public sealed class InvoiceRoundTripTests
{
    private static readonly XmlSerializer Serializer = new(typeof(XmlInvoice));
    private static readonly XNamespace Cbc = XmlInvoiceWriter.CommonBasicComponents;
    private static readonly XNamespace Cac = XmlInvoiceWriter.CommonAggregateComponents;

    private static XmlInvoice Read(XDocument document)
    {
        using var reader = document.CreateReader();
        return (XmlInvoice)Serializer.Deserialize(reader)!;
    }

    private static XDocument Fixture(string resource)
    {
        using var stream = Assembly.GetExecutingAssembly().GetManifestResourceStream(resource)!;
        return XDocument.Load(stream);
    }

    // Compare ordered elements, attributes and leaf values. Ignore formatting,
    // comments, namespace prefixes and insignificant decimal scale.
    private static void Compare(XElement expected, XElement actual, string path)
    {
        Assert.AreEqual(expected.Name, actual.Name, path);
        var attributes = expected.Attributes().Where(a => !a.IsNamespaceDeclaration).ToArray();
        Assert.AreEqual(attributes.Length, actual.Attributes().Count(a => !a.IsNamespaceDeclaration), path);
        foreach (var attribute in attributes)
            Assert.AreEqual(attribute.Value, (string?)actual.Attribute(attribute.Name), path + "/@" + attribute.Name);

        var children = expected.Elements().ToArray();
        var output = actual.Elements().ToArray();
        Assert.AreEqual(children.Length, output.Length, path);
        for (int i = 0; i < children.Length; i++)
            Compare(children[i], output[i], $"{path}/{children[i].Name.LocalName}[{i}]");

        if (expected.HasElements) return;
        if (expected.Attribute("currencyID") != null || expected.Name.LocalName is
            "Percent" or "MultiplierFactorNumeric" or "InvoicedQuantity" or "BaseQuantity")
            Assert.AreEqual((decimal)expected, (decimal)actual, path);
        else if (expected.Name == Cbc + "ChargeIndicator")
            Assert.AreEqual((bool)expected, (bool)actual, path);
        else
            Assert.AreEqual(expected.Value, actual.Value, path);
    }

    [TestMethod]
    [DynamicData(nameof(LocalValidationTests.InvoiceResources), typeof(LocalValidationTests))]
    public async Task StandardInvoicePreservesValuesAndValidates(string name)
    {
        var original = Fixture(name);
        var semantic = InvoiceReader.ReadModel(original.ToString());
        Assert.IsNotNull(semantic.Model, string.Join("\n", semantic.Diagnostics));
        var output = InvoiceWriter.Export(semantic.Model, InvoiceTargets.XRechnung.V302.Ubl);
        Assert.IsNotNull(output.Xml, string.Join("\n", output.Diagnostics));
        Compare(original.Root!, XDocument.Parse(output.Xml).Root!, "semantic");
        var invoice = Read(original);
        var mapper = new InvoiceMapper();
        var annotated = new InvoiceAnnotationMapper();
        var dto = mapper.FromXml(invoice);
        var persisted = JsonSerializer.Deserialize<InvoiceBaseDto>(JsonSerializer.Serialize(dto))!;
        foreach (var (stage, model) in new[]
        {
            ("model", invoice),
            ("DTO", mapper.ToXml(dto)),
            ("JSON", mapper.ToXml(persisted)),
            ("annotated", annotated.ToXml(annotated.FromXml(invoice)))
        })
        {
            var xml = XmlInvoiceWriter.Serialize(model);
            Compare(original.Root!, XDocument.Parse(xml).Root!, stage);
            if (stage is "model" or "DTO")
            {
                var result = await XmlInvoiceValidator.ValidateSchematron(xml);
                Assert.IsTrue(result.IsValid, result.Error ?? string.Join("\n", result.Validations.Select(m => m.Message)));
            }
        }
    }

    [TestMethod]
    [DataRow("01.17a", "336.91")]
    [DataRow("01.21a", "233.00")]
    [DataRow("02.03a", "0")]
    [DataRow("02.05a", "2576.41")]
    [DataRow("03.01a", "-225.14")]
    [DataRow("03.04a", "1997.62")]
    [DataRow("03.05a", "53171.59")]
    [DataRow("03.06a", "1804.00")]
    public void EditingReferenceKeepsDeclaredBalance(string sample, string due)
    {
        var invoice = Read(Fixture($"pax.XRechnung.NET.tests.Resources.standard.{sample}-INVOICE_ubl.xml"));
        var mapper = new InvoiceMapper();
        var dto = mapper.FromXml(invoice);
        dto.BuyerParty.BuyerReference = "new reference";
        var output = mapper.ToXml(dto);
        Assert.AreEqual("new reference", output.BuyerReference);
        Assert.AreEqual(decimal.Parse(due, System.Globalization.CultureInfo.InvariantCulture),
            output.LegalMonetaryTotal.PayableAmount.Value);
        if (sample == "02.03a")
            Assert.AreEqual(12829.69m, output.LegalMonetaryTotal.PrepaidAmount?.Value);
    }

    private static XmlInvoice MapAndCompare(XmlInvoice invoice)
    {
        var original = XDocument.Parse(XmlInvoiceWriter.Serialize(invoice));
        var mapper = new InvoiceMapper();
        var result = mapper.ToXml(mapper.FromXml(Read(original)));
        var output = XmlInvoiceWriter.Serialize(result);
        var schema = XmlInvoiceValidator.ValidateXmlText(output);
        Assert.IsTrue(schema.IsValid, schema.Error ?? string.Join(", ", schema.Validations.Select(m => m.Message)));
        Compare(original.Root!, XDocument.Parse(output).Root!, "round trip");
        return result;
    }

    [TestMethod]
    public void ReferencesAndAddressesUseStandardPaths()
    {
        var invoice = SchematronValidationTests.GetStandardXmlInvoice();
        invoice.BuyerAccountingReference = "account";
        invoice.DespatchDocumentReference = new() { Id = new() { Content = "sent" } };
        invoice.ReceiptDocumentReference = new() { Id = new() { Content = "received" } };
        invoice.InvoicePeriod = new() { DescriptionCode = "35", StartDate = new DateOnly(2024, 6, 1) };
        invoice.BillingReferences =
        [
            new() { InvoiceDocumentReference = new() { Id = new() { Content = "first" } } },
            new() { InvoiceDocumentReference = new() { Id = new() { Content = "second" }, IssueDate = new DateOnly(2024, 5, 1) } }
        ];
        invoice.ObjectIdentifier = new() { Content = "header-object", SchemeIdentifier = "ABT" };
        invoice.AdditionalDocumentReferences.Add(new()
        {
            Id = new() { Content = "support" },
            Attachment = new() { ExternalReference = new() { Uri = "https://example.org/document" } }
        });
        invoice.PayeeParty = new()
        {
            PartyName = new() { Name = "Payee" },
            PartyLegalEntity = new() { CompanyIdentifier = new() { Content = "123", SchemeIdentifier = "0088" } },
            Identifiers = [new() { Id = new() { Content = "creditor", SchemeIdentifier = "SEPA" } }]
        };
        invoice.TaxRepresentativeParty = new()
        {
            PartyName = new() { Name = "Representative" },
            PartyTaxScheme = new() { CompanyId = "DE123456789", TaxScheme = new() { Id = new() { Content = "VAT" } } },
            PostalAddress = new()
            {
                StreetName = "street", AdditionalStreetName = "building", BlockName = "representative",
                City = "Berlin", CountrySubentity = "Berlin", PostCode = "10115"
            }
        };
        invoice.Delivery = new()
        {
            DeliveryLocation = new() { Address = new() { BlockName = "delivery", City = "Berlin", PostCode = "10115" } }
        };
        invoice.SellerParty.Party.PostalAddress.BlockName = "seller";
        invoice.SellerParty.Party.PostalAddress.CountrySubentity = "Berlin";
        invoice.BuyerParty.Party.PostalAddress.BlockName = "buyer";
        invoice.BuyerParty.Party.PostalAddress.CountrySubentity = "Berlin";
        invoice.PaymentMeans.PaymentMeansText = "Transfer";
        var line = invoice.InvoiceLines.Single();
        line.ObjectIdentifier = "line-object";
        line.BuyerAccountingReference = "cost centre";
        line.InvoicePeriod = new() { EndDate = new DateOnly(2024, 6, 30) };
        var result = MapAndCompare(invoice);
        var root = XDocument.Parse(XmlInvoiceWriter.Serialize(result)).Root!;
        Assert.AreEqual("header-object", result.ObjectIdentifier?.Content);
        Assert.AreEqual("130", root.Elements(Cac + "AdditionalDocumentReference").First().Element(Cbc + "DocumentTypeCode")?.Value);
        Assert.AreEqual("130", root.Descendants(Cac + "DocumentReference").Single().Element(Cbc + "DocumentTypeCode")?.Value);
        Assert.AreEqual("https://example.org/document", root.Descendants(Cbc + "URI").Single().Value);
        Assert.IsFalse(root.Descendants(Cbc + "EmbeddedDocumentBinaryObject").Any());
        Assert.AreEqual("Transfer", (string?)root.Descendants(Cbc + "PaymentMeansCode").Single().Attribute("name"));
        Assert.HasCount(4, root.Descendants(Cac + "AddressLine").Elements(Cbc + "Line"));
        Assert.HasCount(1, root.Elements(Cac + "BillingReference").Descendants(Cbc + "IssueDate"));
        Assert.IsFalse(root.Descendants().Any(e => e.Name.LocalName is
            "BlockName" or "InstructionNote" or "UUID" or "StartTime" or "EndTime"));
    }

    [TestMethod]
    public void LinePricesAndAdjustmentsRemainIndependent()
    {
        var invoice = SchematronValidationTests.GetStandardXmlInvoice();
        var line = invoice.InvoiceLines.Single();
        line.InvoicedQuantity.Value = 2.1234567890123456789m;
        line.PriceDetails.PriceAmount.Value = 10.1234567890123456789m;
        line.PriceDetails.PriceBaseQuantity = new() { Value = 2 };
        line.PriceDetails.AllowanceCharge = new()
        {
            AllowanceAmount = new() { Value = 1, CurrencyID = "EUR" },
            AllowanceBaseAmount = new() { Value = 11.1234567890123456789m, CurrencyID = "EUR" }
        };
        foreach (bool charge in new[] { false, true, false, true })
        {
            line.Allowances.Add(new()
            {
                ChargeIndicator = charge,
                AllowanceReason = charge ? "service" : "discount",
                AllowanceReasonCode = charge ? "FC" : "95",
                AllowancePercentage = 10,
                AllowanceAmount = new() { Value = 1, CurrencyID = "EUR" },
                AllowanceBaseAmount = new() { Value = 10, CurrencyID = "EUR" }
            });
        }
        line.Item.BuyersIdentifier = new() { Id = new() { Content = "buyer-item" } };
        line.Item.StandardIdentifier = new() { Id = new() { Content = "standard", SchemeIdentifier = "0160" } };
        line.Item.CountryOfOrigin = new() { IdentificationCode = "FR" };
        line.Item.CommodityClassifications =
        [
            new() { ItemClassificationCode = new() { Content = "001", ListId = "STI", ListVersionId = "v1" } },
            new() { ItemClassificationCode = new() { Content = "002", ListId = "STI" } }
        ];
        line.Item.Attributes = [new() { Name = "colour", Value = "red" }, new() { Name = "size", Value = "M" }];

        var result = MapAndCompare(invoice);
        var root = XDocument.Parse(XmlInvoiceWriter.Serialize(result)).Root!;
        Assert.HasCount(4, root.Element(Cac + "InvoiceLine")!.Elements(Cac + "AllowanceCharge"));
        Assert.HasCount(1, root.Descendants(Cac + "Price").Elements(Cac + "AllowanceCharge"));
        Assert.IsNull(root.Descendants(Cbc + "BaseQuantity").Single().Attribute("unitCode"));
        Assert.HasCount(2, root.Descendants(Cac + "CommodityClassification").Elements(Cbc + "ItemClassificationCode"));
        Assert.AreEqual("v1", (string?)root.Descendants(Cbc + "ItemClassificationCode").First().Attribute("listVersionID"));
        Assert.AreEqual(10.1234567890123456789m, result.InvoiceLines.Single().PriceDetails.PriceAmount.Value);
    }

    [TestMethod]
    public void DecimalPricesAndTaxStayBelowRoundingMidpointsAcrossDtoMappings()
    {
        var dto = BaseDtoExtensionTests.GetInvoiceBaseDto();
        var line = dto.InvoiceLines.Single();
        line.Quantity = 1.00000000000000001m;
        line.UnitPrice = 1.0049999999999999m;
        dto.GlobalTax = 19.4999999999999999m;

        var custom = new InvoiceExtendedMapper();
        var xml = custom.ToXml(dto);
        Assert.AreEqual(1.00m, xml.InvoiceLines.Single().LineExtensionAmount.Value);
        Assert.AreEqual(0.19m, xml.TaxTotal.TaxAmount.Value);

        IInvoiceBaseDto[] invoices =
        [
            custom.FromXml(xml),
            new InvoiceMapper().FromXml(xml),
            new InvoiceAnnotationMapper().FromXml(xml)
        ];
        foreach (var invoice in invoices)
        {
            var imported = invoice.InvoiceLines.Single();
            Assert.AreEqual(line.Quantity, imported.Quantity);
            Assert.AreEqual(line.UnitPrice, imported.UnitPrice);
            Assert.AreEqual(1.00m, imported.LineTotal);
            Assert.AreEqual(dto.GlobalTax, invoice.GlobalTax);
            Assert.AreEqual(1.19m, invoice.PayableAmount);
        }
    }

    [TestMethod]
    public void EditingLargeDeclaredBalancePreservesIndividualCents()
    {
        var xml = SchematronValidationTests.GetStandardXmlInvoice();
        xml.LegalMonetaryTotal.PayableAmount.Value = 1000000000000000.01m;
        var dto = new InvoiceMapper().FromXml(xml);

        Assert.AreEqual(1000000000000000.01m, dto.PayableAmount);
        dto.PayableAmount += 0.01m;
        Assert.AreEqual(1000000000000000.02m, dto.LegalMonetaryTotal!.PayableAmount.Value);
    }

    [TestMethod]
    public void NewDtoUsesExactPricesAndGroupsLineAndDocumentVat()
    {
        var dto = BaseDtoTests.GetInvoiceBaseDto();
        var line = dto.InvoiceLines.Single();
        line.ExactQuantity = 2.005m;
        line.ExactUnitPrice = 100.005m;
        line.PriceBaseQuantity = new() { Value = 10 };
        line.Allowances.Add(new() { AllowanceAmount = new() { Value = 1, CurrencyID = "EUR" } });
        var reduced = new XmlTaxCategory
        {
            Id = new() { Content = "S" }, Percent = 7, TaxScheme = new() { Id = new() { Content = "VAT" } }
        };
        dto.InvoiceLines.Add(new() { Quantity = 1, UnitPrice = 90, ClassifiedTaxCategory = reduced });
        dto.AllowanceCharges.Add(new()
        {
            ChargeIndicator = true, AllowanceAmount = new() { Value = 10, CurrencyID = "EUR" }, TaxCategory = reduced
        });
        var output = new InvoiceMapper().ToXml(dto);
        Assert.AreEqual(19.05m, output.InvoiceLines[0].LineExtensionAmount.Value);
        Assert.AreEqual(100.005m, output.InvoiceLines[0].PriceDetails.PriceAmount.Value);
        Assert.HasCount(2, output.TaxTotal.TaxSubTotal);
        Assert.AreEqual(10.62m, output.TaxTotal.TaxAmount.Value);
        Assert.AreEqual(129.67m, output.LegalMonetaryTotal.PayableAmount.Value);
    }

    [TestMethod]
    public void EditingPartyPreservesIndependentIdentifiers()
    {
        var invoice = SchematronValidationTests.GetStandardXmlInvoice();
        invoice.BuyerParty.Party.EndpointId = new() { Content = "04011000-12345-34", SchemeId = "0204" };
        invoice.SellerParty.Party.PartyTaxSchemes =
        [
            new() { CompanyId = "registration", TaxScheme = new() { Id = new() { Content = "FC" } } },
            new() { CompanyId = "DE123456789", TaxScheme = new() { Id = new() { Content = "VAT" } } }
        ];
        var mapper = new InvoiceMapper();
        var dto = mapper.FromXml(invoice);
        Assert.AreEqual("DE123456789", dto.SellerParty.TaxId);
        dto.SellerParty.TaxId = "DE987654321";
        dto.BuyerParty.Email = "other@example.org";
        dto.BuyerParty.RegistrationName = "Changed";
        var output = mapper.ToXml(dto);
        Assert.AreEqual("04011000-12345-34", output.BuyerParty.Party.EndpointId.Content);
        Assert.AreEqual("0204", output.BuyerParty.Party.EndpointId.SchemeId);
        Assert.AreEqual("DE123456789", invoice.SellerParty.Party.PartyTaxSchemes[1].CompanyId);
        Assert.AreEqual("registration", output.SellerParty.Party.PartyTaxSchemes[0].CompanyId);
        Assert.AreEqual("DE987654321", output.SellerParty.Party.PartyTaxSchemes[1].CompanyId);
    }

    [TestMethod]
    public void StaleDeclaredAmountsCannotBeReissued()
    {
        var mapper = new InvoiceMapper();
        var original = SchematronValidationTests.GetStandardXmlInvoice();
        var dto = mapper.FromXml(original);
        dto.InvoiceLines[0].Quantity = 2;
        Assert.ThrowsExactly<InvalidOperationException>(() => mapper.ToXml(dto));

        dto = mapper.FromXml(original);
        dto.InvoiceLines[0].ExactUnitPrice = 120.45m;
        Assert.ThrowsExactly<InvalidOperationException>(() => mapper.ToXml(dto));

        dto = mapper.FromXml(original);
        dto.PayableAmount = 0;
        Assert.ThrowsExactly<InvalidOperationException>(() => mapper.ToXml(dto));
        Assert.AreEqual(119m, original.LegalMonetaryTotal.PayableAmount.Value);
        dto.LegalMonetaryTotal!.PrepaidAmount = new() { Value = 119, CurrencyID = "EUR" };
        Assert.AreEqual(0m, mapper.ToXml(dto).LegalMonetaryTotal.PayableAmount.Value);
    }

    [TestMethod]
    public void NoteSubjectIsPartOfTheNoteText()
    {
        var invoice = SchematronValidationTests.GetStandardXmlInvoice();
        var note = new XmlInvoiceNote { SubjectCode = "ADU", Note = "Terms" };
        invoice.Notes.Add(note.Content);
        var result = MapAndCompare(invoice);
        Assert.AreEqual("#ADU#Terms", result.Notes[1]);
        var parsed = new XmlInvoiceNote { Content = result.Notes[1] };
        Assert.AreEqual("ADU", parsed.SubjectCode);
        Assert.AreEqual("Terms", parsed.Note);
        Assert.AreEqual("Test Note", result.Note);
    }

    [TestMethod]
    public async Task OriginalOutsideScopeRateIsAbsentAndExplicitRateFails()
    {
        var invoice = Read(Fixture("pax.XRechnung.NET.tests.Resources.standard.01.04a-INVOICE_ubl.xml"));
        var category = invoice.InvoiceLines.First().Item.ClassifiedTaxCategory;
        Assert.AreEqual("O", category.Id.Content);
        Assert.IsNull(category.Percent);
        category.Percent = 19m;
        var result = await XmlInvoiceValidator.ValidateSchematron(invoice);
        Assert.IsFalse(result.IsValid);
        Assert.IsTrue(result.Validations.Any(m => m.Code == "BR-O-05"));
    }

    [TestMethod]
    [DataRow("03.01a", "BR-DE-25-a")]
    [DataRow("03.02a", "BR-DE-24-a")]
    public async Task RemovingRequiredPaymentGroupIsAnError(string sample, string rule)
    {
        var invoice = Read(Fixture($"pax.XRechnung.NET.tests.Resources.standard.{sample}-INVOICE_ubl.xml"));
        var mapper = new InvoiceMapper();
        var dto = mapper.FromXml(invoice);
        dto.PaymentMeans.PaymentCardInformation = null;
        dto.PaymentMeans.PaymentMandate = null;
        var output = mapper.ToXml(dto);
        Assert.IsNull(output.PaymentMeans.PayeeFinancialAccount);
        var result = await XmlInvoiceValidator.ValidateSchematron(output);
        Assert.IsFalse(result.IsValid);
        Assert.IsTrue(result.Validations.Any(m => m.Code == rule));
    }

    [TestMethod]
    public async Task CalculatedMixedVatAndAdjustmentsSurviveDtoRoundTrip()
    {
        var calculated = InvoiceCalculator.Calculate(RichInvoiceSamples.MixedVat(lineCharge: true)).Invoice;
        Assert.IsNotNull(calculated);
        var output = MapAndCompare(UblInvoiceGenerator.Map(calculated));
        Assert.HasCount(2, output.TaxTotal.TaxSubTotal);
        Assert.HasCount(4, output.AllowanceCharges);
        Assert.HasCount(2, output.InvoiceLines[0].Allowances);
        var result = await XmlInvoiceValidator.ValidateSchematron(output);
        Assert.IsTrue(result.IsValid, result.Error);
    }

    [TestMethod]
    public async Task InvalidEmbeddedContentFailsSchemaValidation()
    {
        var invoice = SchematronValidationTests.GetStandardXmlInvoice();
        invoice.AdditionalDocumentReferences.Add(new()
        {
            Id = new() { Content = "document" },
            Attachment = new() { EmbeddedDocumentBinaryObject = new() { FileName = "info.pdf", Content = "invalid!" } }
        });
        var result = await XmlInvoiceValidator.ValidateSchematron(invoice);
        Assert.IsFalse(result.IsValid);
        Assert.IsTrue(result.Validations.Any(m => m.Code is null));
    }
}
