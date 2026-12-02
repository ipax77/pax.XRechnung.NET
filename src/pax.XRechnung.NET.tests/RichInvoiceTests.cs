using System.Globalization;
using System.Text;
using System.Xml.Linq;
using pax.XRechnung.CII;
using pax.XRechnung.NET.Invoicing;

namespace pax.XRechnung.NET.tests;

[TestClass]
public sealed class RichInvoiceTests
{
    private static readonly XNamespace Cbc = XmlInvoiceWriter.CommonBasicComponents;
    private static readonly XNamespace Cac = XmlInvoiceWriter.CommonAggregateComponents;
    private static readonly XNamespace Rsm = "urn:un:unece:uncefact:data:standard:CrossIndustryInvoice:100";
    private static readonly XNamespace Ram = "urn:un:unece:uncefact:data:standard:ReusableAggregateBusinessInformationEntity:100";
    private static readonly XNamespace Udt = "urn:un:unece:uncefact:data:standard:UnqualifiedDataType:100";

    [TestMethod]
    [DataRow(false)]
    [DataRow(true)]
    public void MixedVatTotalsMatchIndependentExpectedAmounts(bool lineCharge)
    {
        var invoice = Calculate(RichInvoiceSamples.MixedVat(lineCharge));
        // Expected values are hand-specified, not recomputed using the calculator's algorithm.
        CollectionAssert.AreEqual(new[] { lineCharge ? 48.75m : 47.64m, 27.78m, 75.09m },
            invoice.Lines.Select(line => line.NetAmount).ToArray());
        Assert.AreEqual(lineCharge
            ? new InvoiceTotals(151.62m, 6.33m, 3.27m, 148.56m, 24.95m, 173.51m, 173.51m)
            : new InvoiceTotals(150.51m, 6.33m, 3.27m, 147.45m, 24.73m, 172.18m, 172.18m), invoice.Totals);
        CollectionAssert.AreEquivalent(new[]
        {
            new InvoiceVatBreakdown("S", 7m, 27.32m, 1.91m),
            new InvoiceVatBreakdown("S", 19m, lineCharge ? 121.24m : 120.13m, lineCharge ? 23.04m : 22.82m)
        }, invoice.VatBreakdown.ToArray());
        Assert.AreEqual("DE89370400440532013000", invoice.Details.Payment.Iban);
    }

    [TestMethod]
    public void UnitPricesKeepPrecisionAndHalfCentsRoundAwayFromZero()
    {
        var input = RichInvoiceSamples.MixedVat();
        var template = input.Lines[0] with { Adjustments = [] };
        var invoice = Calculate(input with
        {
            DocumentAdjustments = [],
            Lines =
            [
                template with { Id = "1", Quantity = 1.5m, UnitPrice = 0.335m },
                template with { Id = "2", Quantity = 1m, UnitPrice = 0.505m },
                template with { Id = "3", Quantity = 1m, UnitPrice = 0.045m }
            ]
        });
        CollectionAssert.AreEqual(new[] { 0.50m, 0.51m, 0.05m }, invoice.Lines.Select(line => line.NetAmount).ToArray());
        Assert.AreEqual(new InvoiceTotals(1.06m, 0m, 0m, 1.06m, 0.20m, 1.26m, 1.26m), invoice.Totals);
    }

    [TestMethod]
    public void ExactProductBelowHalfCentIsNotRoundedTwice()
    {
        var input = RichInvoiceSamples.MixedVat();
        var invoice = Calculate(input with
        {
            DocumentAdjustments = [],
            Lines = [input.Lines[0] with
            {
                Adjustments = [], Quantity = 0.9999999999999999999999999999m, UnitPrice = 0.005m
            }]
        });
        // The exact product is 0.0049999999999999999999999999995, below the midpoint.
        Assert.AreEqual(0m, invoice.Lines.Single().NetAmount);
        Assert.AreEqual(0m, invoice.Totals.PayableAmount);
    }

    [TestMethod]
    public void ExactProductNearLargeHalfCentPreservesRoundingDirection()
    {
        var input = RichInvoiceSamples.MixedVat();
        var invoice = Calculate(input with
        {
            DocumentAdjustments = [],
            Lines = [input.Lines[0] with
            {
                Adjustments = [], Quantity = 999999999.9999999999999999999m,
                UnitPrice = 100000000.00000000000500000001m
            }]
        });
        // Exact arithmetic puts the fraction just below 0.005, despite decimal product rounding to it.
        Assert.AreEqual(100000000000000000m, invoice.Lines.Single().NetAmount);
        Assert.AreEqual(119000000000000000m, invoice.Totals.PayableAmount);
    }

    [TestMethod]
    public void NegativeExactNetCannotBeHiddenByIntermediateDecimalRounding()
    {
        var input = RichInvoiceSamples.MixedVat();
        var result = InvoiceCalculator.Calculate(input with
        {
            DocumentAdjustments = [],
            Lines = [input.Lines[0] with
            {
                Quantity = 0.9999999999999999999999999999m, UnitPrice = 0.01m,
                Adjustments = [new InvoiceAdjustmentInput { Amount = 0.01m, Reason = "Full discount" }]
            }]
        });
        AssertInvalid(result);
        Assert.IsTrue(result.Diagnostics.Any(diagnostic => diagnostic.Code == "INV-LINE-NET"));
    }

    [TestMethod]
    public void VatIsRoundedOncePerBucketRatherThanOncePerLine()
    {
        var input = RichInvoiceSamples.MixedVat();
        var template = input.Lines[0] with { Adjustments = [], Quantity = 1m, UnitPrice = 0.50m };
        var invoice = Calculate(input with
        {
            DocumentAdjustments = [],
            Lines = [template with { Id = "1" }, template with { Id = "2" }, template with { Id = "3" }]
        });
        Assert.AreEqual(new InvoiceTotals(1.50m, 0m, 0m, 1.50m, 0.29m, 1.79m, 1.79m), invoice.Totals);
        Assert.AreEqual(0.29m, invoice.VatBreakdown.Single().TaxAmount);
    }

    [TestMethod]
    public void ExactVatBelowHalfCentIsNotRoundedTwice()
    {
        var input = RichInvoiceSamples.MixedVat();
        var invoice = Calculate(input with
        {
            DocumentAdjustments = [],
            Lines = [input.Lines[0] with
            {
                Adjustments = [], Quantity = 1m, UnitPrice = 1m,
                Vat = RichInvoiceSamples.Vat(0.4999999999999999999999999999m)
            }]
        });
        Assert.AreEqual(0m, invoice.Totals.TaxTotal);
        Assert.AreEqual(1m, invoice.Totals.PayableAmount);
    }

    [TestMethod]
    public void LargeSupportedAmountsPreserveACentOfTax()
    {
        var input = RichInvoiceSamples.MixedVat();
        var invoice = Calculate(input with
        {
            DocumentAdjustments = [],
            Lines = [input.Lines[0] with
            {
                Adjustments = [], Quantity = 1m, UnitPrice = 100000000000000000m,
                Vat = RichInvoiceSamples.Vat(0.00000000000000001m)
            }]
        });
        Assert.AreEqual(0.01m, invoice.Totals.TaxTotal);
        Assert.AreEqual(100000000000000000.01m, invoice.Totals.PayableAmount);
    }

    [TestMethod]
    [DataRow("line")]
    [DataRow("adjustment")]
    [DataRow("aggregate")]
    [DataRow("gross")]
    public void AmountsOutsideSupportedRangeCannotSilentlyLoseCents(string testCase)
    {
        var input = RichInvoiceSamples.MixedVat();
        var line = input.Lines[0] with { Adjustments = [], Quantity = 1m };
        input = testCase switch
        {
            "line" => input with { Lines = [line with { UnitPrice = 1000000000000000000m }], DocumentAdjustments = [] },
            "adjustment" => input with { DocumentAdjustments = [input.DocumentAdjustments[0] with { Amount = 1000000000000000000m }] },
            "aggregate" => input with
            {
                DocumentAdjustments = [],
                Lines = [line with { Id = "1", UnitPrice = 500000000000000000m },
                    line with { Id = "2", UnitPrice = 500000000000000000m }]
            },
            "gross" => input with { Lines = [line with { UnitPrice = 999999999999999999.99m }], DocumentAdjustments = [] },
            _ => throw new ArgumentOutOfRangeException(nameof(testCase))
        };
        var result = InvoiceCalculator.Calculate(input);
        AssertInvalid(result);
        Assert.IsTrue(result.Diagnostics.Any(diagnostic => diagnostic.Code == "INV-AMOUNT-RANGE"),
            string.Join("\n", result.Diagnostics.Select(diagnostic => diagnostic.Message)));
    }

    [TestMethod]
    public void GenerationServiceReturnsOnlyValidatedArtifactsFromOneSnapshot()
    {
        var result = InvoiceXmlGenerationService.Generate(RichInvoiceSamples.MixedVat());
        Assert.IsTrue(result.IsValid, result.UblValidation?.Error ?? result.CiiValidation?.Error);
        Assert.IsNotNull(result.Invoice);
        Assert.IsNotNull(result.UblXml);
        Assert.IsNotNull(result.CiiXml);
        Assert.IsEmpty(result.InputDiagnostics);
        Assert.IsNotNull(result.UblValidation);
        Assert.IsNotNull(result.CiiValidation);
        AssertValid(result.UblValidation);
        AssertValid(result.CiiValidation);
        Assert.AreEqual(172.18m, result.Invoice.Totals.PayableAmount);
        Assert.AreEqual(UblInvoiceGenerator.Serialize(result.Invoice), result.UblXml);
        Assert.AreEqual(CiiInvoiceGenerator.Serialize(result.Invoice), result.CiiXml);
    }

    [TestMethod]
    public void GenerationServiceWithholdsArtifactsWhenInputIsInvalid()
    {
        var result = InvoiceXmlGenerationService.Generate(RichInvoiceSamples.MixedVat() with { Number = "" });
        Assert.IsFalse(result.IsValid);
        Assert.IsNull(result.Invoice);
        Assert.IsNull(result.UblXml);
        Assert.IsNull(result.CiiXml);
        Assert.IsNull(result.UblValidation);
        Assert.IsNull(result.CiiValidation);
        Assert.IsTrue(result.InputDiagnostics.Any(diagnostic => diagnostic.Path == "Number"));
    }

    [TestMethod]
    public void GenerationServicePreservesRuleFindingsAndWithholdsBothArtifactsWhenXmlFails()
    {
        var input = RichInvoiceSamples.MixedVat();
        var result = InvoiceXmlGenerationService.Generate(input with
        {
            Seller = input.Seller with { VatId = "ZZ123456789" }
        });
        Assert.IsFalse(result.IsValid);
        Assert.IsNotNull(result.Invoice);
        Assert.IsEmpty(result.InputDiagnostics);
        Assert.IsNull(result.UblXml);
        Assert.IsNull(result.CiiXml);
        Assert.IsNotNull(result.UblValidation);
        Assert.IsNotNull(result.CiiValidation);
        Assert.IsFalse(result.UblValidation.IsValid);
        Assert.IsNull(result.UblValidation.Error);
        var finding = result.UblValidation.Validations.Single(item => item.Code == "BR-CO-09");
        Assert.AreEqual("error", finding.RuleSeverity);
        Assert.IsFalse(string.IsNullOrWhiteSpace(finding.Path));
        Assert.IsFalse(string.IsNullOrWhiteSpace(finding.Message));
    }

    [TestMethod]
    [DataRow(false)]
    [DataRow(true)]
    public async Task BothXmlFormatsValidateAndPreserveExpectedValues(bool lineCharge)
    {
        var invoice = Calculate(RichInvoiceSamples.MixedVat(lineCharge));
        var ublText = UblInvoiceGenerator.Serialize(invoice);
        var ciiText = CiiInvoiceGenerator.Serialize(invoice);
        AssertValid(XmlInvoiceValidator.ValidateXmlText(ublText));
        AssertValid(await XmlInvoiceValidator.ValidateSchematron(ublText));
        AssertValid(ZugferdXmlValidator.Validate(ciiText));

        var ubl = XDocument.Parse(ublText).Root!;
        var cii = XDocument.Parse(ciiText).Root!;
        var transaction = cii.Element(Rsm + "SupplyChainTradeTransaction")!;
        var settlement = transaction.Element(Ram + "ApplicableHeaderTradeSettlement")!;
        var ublTotals = ubl.Element(Cac + "LegalMonetaryTotal")!;
        var ciiTotals = settlement.Element(Ram + "SpecifiedTradeSettlementHeaderMonetarySummation")!;
        var expectedLines = lineCharge ? 151.62m : 150.51m;
        var expectedNet = lineCharge ? 148.56m : 147.45m;
        var expectedTax = lineCharge ? 24.95m : 24.73m;
        var expectedPayable = lineCharge ? 173.51m : 172.18m;
        AssertMoney(expectedLines, ublTotals, Cbc + "LineExtensionAmount");
        AssertMoney(6.33m, ublTotals, Cbc + "AllowanceTotalAmount");
        AssertMoney(3.27m, ublTotals, Cbc + "ChargeTotalAmount");
        AssertMoney(expectedNet, ublTotals, Cbc + "TaxExclusiveAmount");
        AssertMoney(expectedPayable, ublTotals, Cbc + "TaxInclusiveAmount");
        AssertMoney(expectedPayable, ublTotals, Cbc + "PayableAmount");
        AssertMoney(expectedTax, ubl.Element(Cac + "TaxTotal")!, Cbc + "TaxAmount");
        AssertMoney(expectedLines, ciiTotals, Ram + "LineTotalAmount");
        AssertMoney(6.33m, ciiTotals, Ram + "AllowanceTotalAmount");
        AssertMoney(3.27m, ciiTotals, Ram + "ChargeTotalAmount");
        AssertMoney(expectedNet, ciiTotals, Ram + "TaxBasisTotalAmount");
        AssertMoney(expectedTax, ciiTotals, Ram + "TaxTotalAmount");
        AssertMoney(expectedPayable, ciiTotals, Ram + "GrandTotalAmount");
        AssertMoney(expectedPayable, ciiTotals, Ram + "DuePayableAmount");

        var expectedBreakdown = new[]
        {
            new InvoiceVatBreakdown("S", 7m, 27.32m, 1.91m),
            new InvoiceVatBreakdown("S", 19m, lineCharge ? 121.24m : 120.13m, lineCharge ? 23.04m : 22.82m)
        };
        CollectionAssert.AreEquivalent(expectedBreakdown, ubl.Element(Cac + "TaxTotal")!.Elements(Cac + "TaxSubtotal")
            .Select(tax => new InvoiceVatBreakdown(tax.Element(Cac + "TaxCategory")!.Element(Cbc + "ID")!.Value,
                Amount(tax.Element(Cac + "TaxCategory")!, Cbc + "Percent"), Amount(tax, Cbc + "TaxableAmount"), Amount(tax, Cbc + "TaxAmount"))).ToArray());
        CollectionAssert.AreEquivalent(expectedBreakdown, settlement.Elements(Ram + "ApplicableTradeTax")
            .Select(tax => new InvoiceVatBreakdown(tax.Element(Ram + "CategoryCode")!.Value,
                Amount(tax, Ram + "RateApplicablePercent"), Amount(tax, Ram + "BasisAmount"), Amount(tax, Ram + "CalculatedAmount"))).ToArray());

        var ublLines = ubl.Elements(Cac + "InvoiceLine").ToArray();
        var ciiLines = transaction.Elements(Ram + "IncludedSupplyChainTradeLineItem").ToArray();
        Assert.HasCount(3, ublLines);
        Assert.HasCount(3, ciiLines);
        var expectedLineNets = new[] { lineCharge ? 48.75m : 47.64m, 27.78m, 75.09m };
        var expectedQuantities = new[] { 2.5m, 3.125m, 0.75m };
        var expectedPrices = new[] { 19.995m, 8.888m, 100.125m };
        for (var index = 0; index < 3; index++)
        {
            AssertMoney(expectedLineNets[index], ublLines[index], Cbc + "LineExtensionAmount");
            AssertMoney(expectedQuantities[index], ublLines[index], Cbc + "InvoicedQuantity");
            AssertMoney(expectedPrices[index], ublLines[index].Element(Cac + "Price")!, Cbc + "PriceAmount");
            AssertMoney(expectedLineNets[index], ciiLines[index].Element(Ram + "SpecifiedLineTradeSettlement")!
                .Element(Ram + "SpecifiedTradeSettlementLineMonetarySummation")!, Ram + "LineTotalAmount");
            AssertMoney(expectedQuantities[index], ciiLines[index].Element(Ram + "SpecifiedLineTradeDelivery")!, Ram + "BilledQuantity");
            AssertMoney(expectedPrices[index], ciiLines[index].Element(Ram + "SpecifiedLineTradeAgreement")!
                .Element(Ram + "NetPriceProductTradePrice")!, Ram + "ChargeAmount");
        }

        AssertAdjustments(ubl.Elements(Cac + "AllowanceCharge"), settlement.Elements(Ram + "SpecifiedTradeAllowanceCharge"), invoice.Details.DocumentAdjustments);
        AssertAdjustments(ublLines[0].Elements(Cac + "AllowanceCharge"),
            ciiLines[0].Element(Ram + "SpecifiedLineTradeSettlement")!.Elements(Ram + "SpecifiedTradeAllowanceCharge"), invoice.Lines[0].Input.Adjustments);
        Assert.AreEqual(invoice.Details.Number, ubl.Element(Cbc + "ID")!.Value);
        Assert.AreEqual(invoice.Details.Number, cii.Element(Rsm + "ExchangedDocument")!.Element(Ram + "ID")!.Value);
        Assert.AreEqual("2026-12-15", ubl.Element(Cbc + "DueDate")!.Value);
        Assert.AreEqual("20261215", settlement.Element(Ram + "SpecifiedTradePaymentTerms")!.Element(Ram + "DueDateDateTime")!.Element(Udt + "DateTimeString")!.Value);
        Assert.AreEqual("DE89370400440532013000", ubl.Element(Cac + "PaymentMeans")!.Element(Cac + "PayeeFinancialAccount")!.Element(Cbc + "ID")!.Value);
        Assert.AreEqual("DE89370400440532013000", settlement.Element(Ram + "SpecifiedTradeSettlementPaymentMeans")!.Element(Ram + "PayeePartyCreditorFinancialAccount")!.Element(Ram + "IBANID")!.Value);
        Assert.AreEqual(invoice.Details.Lines[0].Description, ublLines[0].Element(Cac + "Item")!.Element(Cbc + "Description")!.Value);
        Assert.AreEqual(invoice.Details.Lines[0].Description, ciiLines[0].Element(Ram + "SpecifiedTradeProduct")!.Element(Ram + "Description")!.Value);
        CollectionAssert.AreEqual(Encoding.UTF8.GetBytes(ciiText), CiiInvoiceGenerator.SerializeUtf8(invoice));
    }

    [TestMethod]
    public void XmlSerializationIsCultureInvariant()
    {
        var invoice = Calculate(RichInvoiceSamples.MixedVat());
        var previous = CultureInfo.CurrentCulture;
        try
        {
            CultureInfo.CurrentCulture = CultureInfo.GetCultureInfo("en-US");
            var ublEnglish = UblInvoiceGenerator.Serialize(invoice);
            var ciiEnglish = CiiInvoiceGenerator.Serialize(invoice);
            CultureInfo.CurrentCulture = CultureInfo.GetCultureInfo("de-DE");
            Assert.AreEqual(ublEnglish, UblInvoiceGenerator.Serialize(invoice));
            Assert.AreEqual(ciiEnglish, CiiInvoiceGenerator.Serialize(invoice));
        }
        finally
        {
            CultureInfo.CurrentCulture = previous;
        }
    }

    [TestMethod]
    public void SnapshotIsDetachedFromCallerOwnedCollections()
    {
        var sample = RichInvoiceSamples.MixedVat();
        var adjustments = sample.Lines[0].Adjustments.ToList();
        var lines = sample.Lines.ToList();
        lines[0] = lines[0] with { Adjustments = adjustments };
        var documentAdjustments = sample.DocumentAdjustments.ToList();
        var invoice = Calculate(sample with { Lines = lines, DocumentAdjustments = documentAdjustments });
        var before = UblInvoiceGenerator.Serialize(invoice);
        adjustments.Clear();
        documentAdjustments.Clear();
        lines.Clear();
        Assert.HasCount(3, invoice.Lines);
        Assert.HasCount(3, invoice.Details.Lines);
        Assert.HasCount(1, invoice.Lines[0].Input.Adjustments);
        Assert.HasCount(4, invoice.Details.DocumentAdjustments);
        Assert.AreEqual(before, UblInvoiceGenerator.Serialize(invoice));
        if (invoice.Details.Lines is IList<InvoiceLineInput> writableLines)
            Assert.Throws<NotSupportedException>(() => writableLines[0] = sample.Lines[1]);
        if (invoice.Lines[0].Input.Adjustments is IList<InvoiceAdjustmentInput> writableAdjustments)
            Assert.Throws<NotSupportedException>(() => writableAdjustments.Clear());
    }

    [TestMethod]
    [DataRow("missing-number", "Number")]
    [DataRow("missing-seller", "Seller")]
    [DataRow("missing-buyer", "Buyer")]
    [DataRow("missing-payment", "Payment")]
    [DataRow("missing-seller-contact", "Seller")]
    [DataRow("missing-seller-vat", "Seller")]
    [DataRow("missing-endpoint", "Buyer")]
    [DataRow("bad-currency", "CurrencyCode")]
    [DataRow("bad-country", "Seller")]
    [DataRow("bad-date", "DueDate")]
    [DataRow("missing-date", "IssueDate")]
    [DataRow("bad-iban", "Payment")]
    [DataRow("unsupported-payment", "Payment")]
    [DataRow("null-lines", "Lines")]
    [DataRow("empty-lines", "Lines")]
    [DataRow("null-line", "Lines")]
    [DataRow("duplicate-id", "Lines")]
    [DataRow("zero-quantity", "Lines")]
    [DataRow("negative-price", "Lines")]
    [DataRow("bad-unit", "Lines")]
    [DataRow("zero-vat", "Vat")]
    [DataRow("exempt-vat", "Vat")]
    [DataRow("missing-vat", "Vat")]
    [DataRow("null-line-adjustments", "Adjustments")]
    [DataRow("null-line-adjustment", "Adjustments")]
    [DataRow("negative-line-net", "Lines")]
    [DataRow("line-vat-mismatch", "Vat")]
    [DataRow("null-document-adjustments", "DocumentAdjustments")]
    [DataRow("null-document-adjustment", "DocumentAdjustments")]
    [DataRow("missing-document-vat", "Vat")]
    [DataRow("negative-adjustment", "Amount")]
    [DataRow("fractional-cent-adjustment", "Amount")]
    [DataRow("missing-adjustment-reason", "Reason")]
    [DataRow("negative-tax-bucket", "DocumentAdjustments")]
    public void InvalidInputsReturnActionableFindingsWithoutASnapshot(string testCase, string expectedPath)
    {
        var input = RichInvoiceSamples.MixedVat();
        var firstLine = input.Lines[0];
        var firstAdjustment = input.DocumentAdjustments[0];
        input = testCase switch
        {
            "missing-number" => input with { Number = " " },
            "missing-seller" => input with { Seller = null! },
            "missing-buyer" => input with { Buyer = null! },
            "missing-payment" => input with { Payment = null! },
            "missing-seller-contact" => input with { Seller = input.Seller with { ContactName = null } },
            "missing-seller-vat" => input with { Seller = input.Seller with { VatId = null } },
            "missing-endpoint" => input with { Buyer = input.Buyer with { EndpointValue = "" } },
            "bad-currency" => input with { CurrencyCode = "ZZZ" },
            "bad-country" => input with { Seller = input.Seller with { CountryCode = "ZZ" } },
            "bad-date" => input with { DueDate = input.IssueDate.AddDays(-1) },
            "missing-date" => input with { IssueDate = default },
            "bad-iban" => input with { Payment = input.Payment with { Iban = "DE00370400440532013000" } },
            "unsupported-payment" => input with { Payment = input.Payment with { MeansCode = "10" } },
            "null-lines" => input with { Lines = null! },
            "empty-lines" => input with { Lines = [] },
            "null-line" => input with { Lines = [null!] },
            "duplicate-id" => input with { Lines = [firstLine, firstLine] },
            "zero-quantity" => input with { Lines = [firstLine with { Quantity = 0m }] },
            "negative-price" => input with { Lines = [firstLine with { UnitPrice = -1m }] },
            "bad-unit" => input with { Lines = [firstLine with { UnitCode = "INVALID" }] },
            "zero-vat" => input with { Lines = [firstLine with { Vat = RichInvoiceSamples.Vat(0m) }] },
            "exempt-vat" => input with { Lines = [firstLine with { Vat = new InvoiceVat { CategoryCode = "E", Rate = 0m } }] },
            "missing-vat" => input with { Lines = [firstLine with { Vat = null! }] },
            "null-line-adjustments" => input with { Lines = [firstLine with { Adjustments = null! }] },
            "null-line-adjustment" => input with { Lines = [firstLine with { Adjustments = [null!] }] },
            "negative-line-net" => input with { Lines = [firstLine with { Adjustments = [new() { Amount = 100m, Reason = "Too large" }] }] },
            "line-vat-mismatch" => input with { Lines = [firstLine with { Adjustments = [new() { Amount = 1m, Reason = "Mismatch", Vat = RichInvoiceSamples.Vat(7m) }] }] },
            "null-document-adjustments" => input with { DocumentAdjustments = null! },
            "null-document-adjustment" => input with { DocumentAdjustments = [null!] },
            "missing-document-vat" => input with { DocumentAdjustments = [firstAdjustment with { Vat = null }] },
            "negative-adjustment" => input with { DocumentAdjustments = [firstAdjustment with { Amount = -1m }] },
            "fractional-cent-adjustment" => input with { DocumentAdjustments = [firstAdjustment with { Amount = 0.001m }] },
            "missing-adjustment-reason" => input with { DocumentAdjustments = [firstAdjustment with { Reason = "" }] },
            "negative-tax-bucket" => input with { DocumentAdjustments = [firstAdjustment with { Amount = 30m, Vat = RichInvoiceSamples.Vat(7m) }] },
            _ => throw new ArgumentOutOfRangeException(nameof(testCase))
        };
        AssertInvalid(InvoiceCalculator.Calculate(input), expectedPath);
    }

    [TestMethod]
    public void NullInvoiceAndDecimalOverflowAreReportedWithoutThrowing()
    {
        AssertInvalid(InvoiceCalculator.Calculate(null));
        var input = RichInvoiceSamples.MixedVat();
        AssertInvalid(InvoiceCalculator.Calculate(input with
        {
            Lines = [input.Lines[0] with { Quantity = decimal.MaxValue, UnitPrice = 2m }]
        }));
    }

    private static CalculatedInvoice Calculate(InvoiceInput input)
    {
        var result = InvoiceCalculator.Calculate(input);
        Assert.IsTrue(result.IsValid, string.Join("\n", result.Diagnostics.Select(d => $"{d.Code}: {d.Path}: {d.Message}")));
        Assert.IsEmpty(result.Diagnostics);
        Assert.IsNotNull(result.Invoice);
        return result.Invoice;
    }

    private static void AssertInvalid(InvoiceCalculationResult result, string? expectedPath = null)
    {
        Assert.IsFalse(result.IsValid);
        Assert.IsNull(result.Invoice);
        Assert.IsNotEmpty(result.Diagnostics);
        Assert.IsTrue(result.Diagnostics.All(d => !string.IsNullOrWhiteSpace(d.Code) &&
            !string.IsNullOrWhiteSpace(d.Path) && !string.IsNullOrWhiteSpace(d.Message) && d.Severity == "error"));
        if (expectedPath is not null)
            Assert.IsTrue(result.Diagnostics.Any(d => d.Path.Contains(expectedPath, StringComparison.Ordinal)),
                string.Join("\n", result.Diagnostics.Select(d => $"{d.Path}: {d.Message}")));
    }

    private static void AssertValid(InvoiceValidationResult result) => Assert.IsTrue(result.IsValid,
        result.Error ?? string.Join("\n", result.Validations.Select(finding => $"{finding.Code}: {finding.Path}: {finding.Message}")));
    private static decimal Amount(XElement parent, XName name) => decimal.Parse(parent.Element(name)!.Value, CultureInfo.InvariantCulture);
    private static void AssertMoney(decimal expected, XElement parent, XName name) => Assert.AreEqual(expected, Amount(parent, name), name.LocalName);

    private static void AssertAdjustments(IEnumerable<XElement> ubl, IEnumerable<XElement> cii, IReadOnlyList<InvoiceAdjustmentInput> expected)
    {
        var ublItems = ubl.ToArray();
        var ciiItems = cii.ToArray();
        Assert.HasCount(expected.Count, ublItems);
        Assert.HasCount(expected.Count, ciiItems);
        for (var index = 0; index < expected.Count; index++)
        {
            Assert.AreEqual(expected[index].IsCharge, bool.Parse(ublItems[index].Element(Cbc + "ChargeIndicator")!.Value));
            Assert.AreEqual(expected[index].IsCharge, bool.Parse(ciiItems[index].Element(Ram + "ChargeIndicator")!.Element(Udt + "Indicator")!.Value));
            AssertMoney(expected[index].Amount, ublItems[index], Cbc + "Amount");
            AssertMoney(expected[index].Amount, ciiItems[index], Ram + "ActualAmount");
            Assert.AreEqual(expected[index].Reason, ublItems[index].Element(Cbc + "AllowanceChargeReason")!.Value);
            Assert.AreEqual(expected[index].Reason, ciiItems[index].Element(Ram + "Reason")!.Value);
            if (expected[index].Vat is { } vat)
            {
                AssertMoney(vat.Rate, ublItems[index].Element(Cac + "TaxCategory")!, Cbc + "Percent");
                AssertMoney(vat.Rate, ciiItems[index].Element(Ram + "CategoryTradeTax")!, Ram + "RateApplicablePercent");
            }
        }
    }
}
