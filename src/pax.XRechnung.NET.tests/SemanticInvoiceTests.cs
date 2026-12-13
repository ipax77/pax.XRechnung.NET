using System.ComponentModel.DataAnnotations;
using System.Text;
using System.Xml.Linq;
using pax.XRechnung.NET.AnnotatedDtos;
using pax.XRechnung.NET.Invoicing;
using pax.XRechnung.NET.Semantics;

namespace pax.XRechnung.NET.tests;

[TestClass]
public sealed class SemanticInvoiceTests
{
    private static InvoiceDraft Draft()
    {
        var input = RichInvoiceSamples.MixedVat();
        var draft = new InvoiceDraft
        {
            Number = input.Number, IssueDate = input.IssueDate, DueDate = input.DueDate,
            CurrencyCode = input.CurrencyCode, Seller = input.Seller, Buyer = input.Buyer,
            Payment = input.Payment, Note = input.Note, PaymentTerms = input.PaymentTerms,
            BuyerReferences = { new(input.BuyerReference) }
        };
        draft.DocumentAdjustments.AddRange(input.DocumentAdjustments);
        foreach (var line in input.Lines)
        {
            var item = new InvoiceLineDraft
            {
                Id = line.Id, Name = line.Name, Description = line.Description, UnitCode = line.UnitCode,
                Quantity = line.Quantity, UnitPrice = line.UnitPrice, Vat = line.Vat
            };
            item.Adjustments.AddRange(line.Adjustments);
            draft.Lines.Add(item);
        }
        return draft;
    }

    private static InvoiceModel Build(InvoiceDraft draft)
    {
        var result = draft.Calculate();
        Assert.IsNotNull(result.Model, string.Join("\n", result.Diagnostics));
        return result.Model;
    }

    private static InvoiceModel RoundTrip(InvoiceModel model, InvoiceTarget target)
    {
        var result = InvoiceWriter.Export(model, target);
        Assert.IsNotNull(result.Xml, string.Join("\n", result.Diagnostics));
        var read = InvoiceReader.ReadModel(result.Xml, target);
        Assert.IsNotNull(read.Model, string.Join("\n", read.Diagnostics));
        return read.Model;
    }

    [TestMethod]
    public void ExemptDraftPreservesBreakdownAcrossBindings()
    {
        var draft = Draft();
        var exempt = new InvoiceVat { CategoryCode = "E", ExemptionReason = "Exempt supply" };
        foreach (var line in draft.Lines) line.Vat = exempt;
        draft.DocumentAdjustments.Clear();
        draft.DocumentAdjustments.Add(new() { Vat = exempt, Amount = 2m, Reason = "Discount" });
        var snapshot = Build(draft);
        foreach (var target in new[] { InvoiceTargets.XRechnung.V302.Ubl,
            InvoiceTargets.Zugferd.V233.En16931, InvoiceTargets.Zugferd.V26.En16931 })
        {
            var invoice = RoundTrip(snapshot, target);
            Assert.AreEqual(snapshot.Totals, invoice.Totals);
            var vat = invoice.TaxTotals.Single().Subtotals.Single();
            Assert.AreEqual(0m, vat.TaxAmount.Value);
            Assert.AreEqual("E", vat.TaxCategory.Id.Content);
            Assert.AreEqual(exempt.ExemptionReason, vat.TaxCategory.ExemptionReason);
        }
        foreach (var invalid in new[] { exempt with { ExemptionReason = null }, exempt with { Rate = 1 },
            exempt with { ExemptionReason = "Conflicting" }, exempt with { CategoryCode = "Z" },
            exempt with { CategoryCode = "S", Rate = 19 }, RichInvoiceSamples.Vat(0) })
        {
            draft.Lines[0].Vat = invalid;
            Assert.IsNull(draft.Calculate().Model);
        }
        var legacy = RichInvoiceSamples.MixedVat();
        Assert.IsNull(InvoiceCalculator.Calculate(legacy with { Lines = [legacy.Lines[0] with { Vat = exempt }] }).Invoice);
    }

    [TestMethod]
    public void SameCalculationAcrossTargetsAndLegacyContract()
    {
        var draft = Draft();
        var model = Build(draft);
        var legacy = InvoiceCalculator.Calculate(RichInvoiceSamples.MixedVat()).Invoice!;
        Assert.AreEqual(legacy.ToModel(), model);
        draft.Lines[0].Quantity = 100;
        draft.Lines[0].Adjustments.Clear();
        draft.BuyerReferences.Clear();
        Assert.AreEqual(legacy.ToModel(), model);
        foreach (var target in new[] { InvoiceTargets.XRechnung.V302.Ubl, InvoiceTargets.XRechnung.V302.Cii,
            InvoiceTargets.Zugferd.V233.En16931, InvoiceTargets.Zugferd.V26.En16931 })
            Assert.AreEqual(model.Totals, RoundTrip(model, target).Totals);
    }

    [TestMethod]
    public void EmptyHeaderDeliveryIsOptionalOnlyInZugferd26()
    {
        var model = Build(Draft());
        var target = InvoiceTargets.Zugferd.V26.En16931;
        var result = InvoiceWriter.Export(model, target);
        Assert.IsNotNull(result.Xml, string.Join("\n", result.Diagnostics));
        Assert.DoesNotContain("ApplicableHeaderTradeDelivery", result.Xml);
        Assert.IsFalse(result.Diagnostics.Any(d => d.RuleId == "PEPPOL-EN16931-R008"));
        Assert.AreEqual(result.Xml, Encoding.UTF8.GetString(ZugferdXmlWriter.SerializeModelUtf8(model, target)));

        var read = InvoiceReader.ReadModel(result.Xml, target);
        Assert.IsNotNull(read.Model, string.Join("\n", read.Diagnostics));
        Assert.IsNull(read.Model.Delivery);
        Assert.IsFalse(InvoiceReader.ReadModel(result.Xml, InvoiceTargets.Zugferd.V233.En16931).IsSuccess);

        foreach (var required in new[] { InvoiceTargets.Zugferd.V233.En16931, InvoiceTargets.XRechnung.V302.Cii })
        {
            var legacy = InvoiceWriter.Export(model, required);
            Assert.IsNotNull(legacy.Xml, string.Join("\n", legacy.Diagnostics));
            Assert.Contains("ApplicableHeaderTradeDelivery", legacy.Xml);
            Assert.IsTrue(InvoiceReader.ReadModel(legacy.Xml, required).IsSuccess);
        }
    }

    [TestMethod]
    public void Zugferd26KeepsDeliveryReferencesWithoutDeliveryDateOrParty()
    {
        var target = InvoiceTargets.Zugferd.V26.En16931;
        var xml = XElement.Parse(Version26Tests.Fixture("E05_01_Einfach.xml"));
        var ram = xml.GetNamespaceOfPrefix("ram")!;
        xml.Descendants(ram + "ApplicableHeaderTradeDelivery").Single().ReplaceNodes(
            new XElement(ram + "DespatchAdviceReferencedDocument", new XElement(ram + "IssuerAssignedID", "D1")),
            new XElement(ram + "ReceivingAdviceReferencedDocument", new XElement(ram + "IssuerAssignedID", "R1")));
        var read = InvoiceReader.ReadModel(xml.ToString(), target);
        Assert.IsNotNull(read.Model, string.Join("\n", read.Diagnostics));
        Assert.IsNull(read.Model.Delivery);
        var again = RoundTrip(read.Model, target);
        Assert.AreEqual("D1", again.DespatchDocumentReference?.Id.Content);
        Assert.AreEqual("R1", again.ReceiptDocumentReference?.Id.Content);
    }

    [TestMethod]
    public void BlankInputsDifferFromZeroAndLeapDaySurvivesLegacyMapping()
    {
        var draft = Draft();
        draft.DueDate = null;
        draft.IssueDate = null;
        Assert.IsNull(draft.Calculate().Model);
        draft.IssueDate = new(2024, 2, 29);
        draft.Lines[1].UnitPrice = null;
        Assert.AreEqual("BT-146", draft.Calculate().Diagnostics.Single().Term);
        var next = Draft();
        next.IssueDate = draft.IssueDate;
        next.DueDate = null;
        var model = Build(next);
        var form = InvoiceForms.OpenBase(model);
        Assert.AreEqual(new DateTime(2024, 2, 29), form.Data.IssueDate);
        Assert.IsNull(form.Data.DueDate);
        Assert.AreEqual(model, form.Build().Model);
        Assert.AreEqual(model.IssueDate, RoundTrip(model, InvoiceTargets.XRechnung.V302.Ubl).IssueDate);
    }

    [TestMethod]
    public void ReferenceRequirementsAreEvaluatedWithoutMutatingTheForm()
    {
        var draft = Draft();
        draft.BuyerReferences.Clear();
        var model = Build(draft);
        Assert.IsTrue(InvoiceWriter.Export(model, InvoiceTargets.Zugferd.V26.En16931).IsSuccess);
        Assert.IsTrue(InvoiceWriter.Export(model, InvoiceTargets.XRechnung.V302.Ubl).Diagnostics.Any(d => d.Term == "BT-10"));
        var form = InvoiceForms.Open(model);
        form.BuyerReferences.AddRange([new("A", "0204"), new("B")]);
        var preview = InvoiceTargets.XRechnung.V400Preview.Cii;
        Assert.IsEmpty(InvoiceMetadata.For(preview).CheckReferences(form.BuyerReferences));
        Assert.IsNotEmpty(InvoiceMetadata.For(InvoiceTargets.XRechnung.V302.Cii).CheckReferences(form.BuyerReferences));
        var edited = form.Build().Model!;
        Assert.HasCount(2, edited.BuyerReferences);
        Assert.AreEqual("0204", edited.BuyerReferences[0].SchemeId);
        Assert.IsEmpty(InvoiceMetadata.For(preview).Check(edited));
        Assert.IsNull(InvoiceWriter.Export(edited, preview).Xml);
        Assert.Throws<NotSupportedException>(() => InvoiceForms.ToLegacy(edited));
        Assert.IsEmpty(model.BuyerReferences);
    }

    [TestMethod]
    public void PaidBalanceAndStaleDeclarations()
    {
        using var reader = new StreamReader(GetType().Assembly.GetManifestResourceStream(
            "pax.XRechnung.NET.tests.Resources.standard.02.03a-INVOICE_ubl.xml")!);
        var original = InvoiceReader.ReadModel(reader.ReadToEnd()).Model!;
        var form = InvoiceForms.Open(original);
        form.Data.BuyerParty.BuyerReference = "new reference";
        var edited = form.Build().Model!;
        Assert.AreEqual(0m, edited.Totals.PayableAmount.Value);
        Assert.AreEqual(12829.69m, edited.Totals.PrepaidAmount!.Value);
        Assert.AreEqual("new reference", edited.BuyerReferences.Single().Value);
        form.Data.InvoiceLines[0].UnitPrice += 1;
        Assert.IsNull(form.Build().Model);
        Assert.AreEqual(0m, original.Totals.PayableAmount.Value);
    }

    [TestMethod]
    public void NonFinancialEditsPreserveUnrepresentedFields()
    {
        var draft = Draft();
        draft.IssueTime = TimeOnly.MinValue;
        var attachment = Convert.ToBase64String("<document>ö</document>"u8);
        draft.Documents.Add(new()
        {
            Id = new() { Content = "xml" },
            Attachment = new() { EmbeddedFile = new() { FileName = "document.xml", MimeCode = "application/xml", Content = attachment } }
        });
        draft.Lines[0].PurchaseOrderId = "PO-123";
        draft.Lines[0].Delivery = new() { ActualDeliveryDate = new(2026, 12, 1) };
        draft.EarlyPaymentDiscounts.Add(new(draft.IssueDate!.Value.AddDays(7), 2));
        draft.ThirdPartyCharges.Add(new("Collection", 7.25m));
        var model = Build(draft);
        var form = InvoiceForms.Open(model);
        form.Data.BuyerParty.BuyerReference = "new";
        var changed = form.Build().Model!;
        Assert.AreEqual(attachment, changed.Documents[0].Attachment!.EmbeddedFile!.Content);
        Assert.AreEqual(TimeOnly.MinValue, changed.IssueTime);
        Assert.AreEqual(model.Totals.TaxInclusiveAmount.Value + 7.25m, changed.Totals.PayableAmount.Value);
        Assert.AreEqual(model.ThirdPartyCharges, changed.ThirdPartyCharges);
        Assert.IsEmpty(InvoiceMetadata.For(InvoiceTargets.XRechnung.V400Preview.Ubl).Check(changed));
        Assert.AreEqual(model.Lines, changed.Lines);
        Assert.AreEqual(model.EarlyPaymentDiscounts, changed.EarlyPaymentDiscounts);
        Assert.IsNull(form.Recalculate().Model);
        var issues = InvoiceMetadata.For(InvoiceTargets.XRechnung.V302.Ubl).Check(changed);
        foreach (var term in new[] { "BT-166", "BT-188", "BG-37", "BG-35", "BG-34" })
            Assert.IsTrue(issues.Any(i => i.Term == term), term);
    }

    [TestMethod]
    public void AmbiguousReleaseRequiresSelectionAndMismatchFailsClosed()
    {
        var xml = Version26Tests.Fixture("E05_01_Einfach.xml");
        var read = InvoiceReader.ReadModel(xml);
        Assert.HasCount(2, read.Candidates);
        Assert.IsNull(read.Model);
        Assert.AreEqual("INV-AMBIGUOUS", read.Diagnostics.Single().Code);
        Assert.IsFalse(InvoiceReader.ReadModel(xml, InvoiceTargets.Zugferd.V26.Basic).IsSuccess);
        Assert.IsTrue(InvoiceReader.ReadModel(xml, InvoiceTargets.Zugferd.V26.En16931).IsSuccess);
        Assert.IsFalse(InvoiceReader.ReadModel("<!DOCTYPE x><x/>").IsSuccess);
    }

    [TestMethod]
    public void ProjectNameBlocksUblWithoutAffectingCii()
    {
        var target = InvoiceTargets.Zugferd.V233.En16931;
        using var reader = new StreamReader(GetType().Assembly.GetManifestResourceStream("EN16931_Elektron.xml")!);
        var model = InvoiceReader.ReadModel(reader.ReadToEnd(), target).Model!;
        Assert.IsTrue(InvoiceWriter.Export(model, InvoiceTargets.XRechnung.V302.Ubl).Diagnostics.Any(d => d.Term == "BT-11"));
        Assert.AreEqual(model, RoundTrip(model, target));
    }

    [TestMethod]
    public void VatInclusivePriceIsSeparateFromPreDiscountGrossPrice()
    {
        var draft = Draft();
        draft.Lines[0].VatInclusiveUnitPrice = 23.79m;
        var model = Build(draft);
        var again = RoundTrip(model, InvoiceTargets.Zugferd.V26.Extended);
        Assert.AreEqual(23.79m, again.Lines[0].VatInclusiveUnitPrice);
        Assert.IsNull(again.Lines[0].PriceDetails.GrossPrice);
        Assert.IsNull(InvoiceWriter.Export(model, InvoiceTargets.Zugferd.V233.Extended).Xml);
        Assert.IsNull(InvoiceWriter.Export(model, InvoiceTargets.Zugferd.V26.En16931).Xml);
    }

    [TestMethod]
    public void NegativeUnitPriceRequiresNewExtendedTarget()
    {
        var draft = Draft();
        draft.Lines.Add(new() { Id = "4", Name = "Credit", UnitCode = "H87", Quantity = 1, UnitPrice = -1m, Vat = draft.Lines[0].Vat });
        var model = Build(draft);
        Assert.IsNull(InvoiceWriter.Export(model, InvoiceTargets.Zugferd.V233.Extended).Xml);
        Assert.AreEqual(-1m, RoundTrip(model, InvoiceTargets.Zugferd.V26.Extended).Lines[^1].PriceDetails.PriceAmount.Value);
    }

    [TestMethod]
    public void ReconcileNewAndExistingForms()
    {
        var model = Build(Draft());
        var form = InvoiceForms.Open(model);
        form.Data.InvoiceLines[0].UnitPrice += 10;
        Assert.IsNull(form.Build().Model);
        var recalculated = form.Recalculate();
        Assert.IsNotNull(recalculated.Model, string.Join("\n", recalculated.Diagnostics));
        Assert.AreEqual(model.Totals.LineExtensionAmount.Value + 25m, recalculated.Model.Totals.LineExtensionAmount.Value);
        Assert.IsNull(InvoiceForms.Calculate(form.Data).Model);
        form.Data.LegalMonetaryTotal = null;
        form.Data.TaxTotals.Clear();
        foreach (var line in form.Data.InvoiceLines) line.LineExtensionAmount = null;
        var fresh = InvoiceForms.Calculate(form.Data);
        Assert.AreEqual(recalculated.Model, fresh.Model);
    }

    [TestMethod]
    public void UblAndCiiCannotReinterpretPaymentReference()
    {
        var source = InvoiceTargets.Zugferd.V26.En16931;
        var read = InvoiceReader.ReadModel(Version26Tests.Fixture("E26_01_Bruttopreisrechnung Hotel .xml"), source);
        Assert.IsNotNull(read.Model?.StandalonePaymentReference);
        Assert.IsEmpty(read.Model.Payments);
        Assert.IsNull(InvoiceWriter.Export(read.Model, InvoiceTargets.XRechnung.V302.Ubl).Xml);
        Assert.Throws<NotSupportedException>(() => InvoiceForms.ToLegacy(read.Model));
        Assert.AreEqual(read.Model, RoundTrip(read.Model, source));
    }

    [TestMethod]
    public void DataAnnotationsUseTheSelectedTargetAndKeepLegacyDefaults()
    {
        var buyer = new BuyerAnnotationDto();
        var context = new ValidationContext(buyer) { MemberName = nameof(buyer.BuyerReference) };
        Assert.IsFalse(Validator.TryValidateProperty("", context, null));
        context.Items[typeof(InvoiceTarget)] = InvoiceTargets.Zugferd.V26.En16931;
        Assert.IsTrue(Validator.TryValidateProperty("", context, null));
        context.Items[typeof(InvoiceTarget)] = InvoiceTargets.XRechnung.V302.Cii;
        Assert.IsFalse(Validator.TryValidateProperty("", context, null));
    }

    [TestMethod]
    public void EmbeddedBytesAndValidationRulesRemainSeparate()
    {
        var target = InvoiceTargets.Zugferd.V26.En16931;
        var xml = Version26Tests.Fixture("E08_01_Elektron_Anlage_XML.xml");
        var read = InvoiceReader.ReadModel(xml, target);
        Assert.IsNotNull(read.Model);
        var again = RoundTrip(read.Model, target);
        var attachment = read.Model.Documents.Single(d => d.Attachment?.EmbeddedFile != null);
        var bytes = Convert.FromBase64String(attachment.Attachment!.EmbeddedFile!.Content);
        Assert.IsNotEmpty(bytes);
        CollectionAssert.AreEqual(bytes, Convert.FromBase64String(
            again.Documents.Single(d => d.Id == attachment.Id).Attachment!.EmbeddedFile!.Content));
        var invalid = InvoiceReader.ReadModel(xml.Replace(">EUR<", ">ZZZ<", StringComparison.Ordinal), target);
        Assert.IsNull(invalid.Model);
        Assert.IsTrue(invalid.Diagnostics.Any(d => d.Stage == InvoiceStage.Xml && d.RuleId != null && d.XmlPath != null));
    }
}
