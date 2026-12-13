using System.Globalization;
using System.Text;
using System.Xml;
using System.Xml.Linq;
using pax.XRechnung.NET.Semantics;
using static pax.XRechnung.NET.CiiNames;

namespace pax.XRechnung.NET;

/// <summary>Writes EN16931 CII from a declared invoice. The default release is ZUGFeRD 2.3.3.</summary>
public static partial class ZugferdXmlWriter
{
    private static readonly UTF8Encoding Utf8 = new(false, true);

    /// <summary>Serializes without running Schematron. Use ZugferdXmlValidator on the result before delivery.</summary>
    public static string Serialize(XmlModels.XmlInvoice invoice) => Utf8.GetString(SerializeUtf8(invoice));

    /// <summary>Serializes deterministic UTF-8 bytes without a BOM. Unsupported conversions throw NotSupportedException.</summary>
    public static byte[] SerializeUtf8(XmlModels.XmlInvoice invoice) => SerializeUtf8(invoice, InvoiceTargets.Zugferd.V233.En16931);

    /// <summary>Write a calculated Comfort invoice without a UBL intermediate.</summary>
    public static byte[] SerializeModelUtf8(InvoiceModel invoice) =>
        SerializeModelUtf8(invoice, InvoiceTargets.Zugferd.V233.En16931);

    /// <summary>Preview an EN16931 CII invoice with release-specific conversion checks and no XML validation.</summary>
    public static byte[] SerializeModelUtf8(InvoiceModel invoice, InvoiceTarget target)
    {
        ArgumentNullException.ThrowIfNull(target);
        if (target.Format != InvoiceFormat.ZugferdEn16931)
            throw new ArgumentException("Select a ZUGFeRD EN16931 release.", nameof(target));
        var issues = InvoiceMetadata.For(target).Check(invoice);
        if (issues.Count > 0) throw new NotSupportedException(issues[0].Message);
        return WriteChecked(invoice, target);
    }

    internal static byte[] SerializeUtf8(XmlModels.XmlInvoice invoice, InvoiceTarget target)
    {
        ArgumentNullException.ThrowIfNull(invoice);
        var model = UblMapper.FromXml(invoice);
        var issues = CheckConversion(model, target.Format == InvoiceFormat.ZugferdExtended);
        if (issues.Count > 0)
            throw new NotSupportedException(string.Join(Environment.NewLine, issues.Select(d => $"{d.Path}: {d.Message}")));
        return WriteChecked(model, target);
    }

    // The target or the legacy entry point has already checked conversion eligibility.
    internal static byte[] WriteChecked(InvoiceModel invoice, InvoiceTarget target)
    {
        var root = new XElement(Rsm + "CrossIndustryInvoice",
            new XAttribute(XNamespace.Xmlns + "rsm", Rsm.NamespaceName),
            new XAttribute(XNamespace.Xmlns + "ram", Ram.NamespaceName),
            new XAttribute(XNamespace.Xmlns + "udt", Udt.NamespaceName),
            new XAttribute(XNamespace.Xmlns + "qdt", Qdt.NamespaceName),
            new XElement(Rsm + "ExchangedDocumentContext",
                Container("BusinessProcessSpecifiedDocumentContextParameter", Optional("ID", invoice.BusinessProcessId)),
                Element("GuidelineSpecifiedDocumentContextParameter", Element("ID", target.SpecificationId))),
            new XElement(Rsm + "ExchangedDocument",
                Id("ID", invoice.Id), Element("TypeCode", invoice.InvoiceTypeCode),
                Date("IssueDateTime", invoice.IssueDate), invoice.Notes.Select(Note)),
            new XElement(Rsm + "SupplyChainTradeTransaction",
                invoice.Lines.Select(Line), Agreement(invoice), Delivery(invoice, target.Is26), Settlement(invoice)));
        var xml = new CiiInvoiceXml(root, target.Is26);

        using var stream = new MemoryStream();
        using (var writer = XmlWriter.Create(stream, new XmlWriterSettings
        {
            Encoding = Utf8, Indent = true, NewLineChars = "\n", NewLineHandling = NewLineHandling.Entitize
        }))
            new XDocument(xml.Root).Save(writer);
        return stream.ToArray();
    }

    private static XElement Agreement(InvoiceModel invoice) => Element("ApplicableHeaderTradeAgreement",
        Optional("BuyerReference", invoice.BuyerReferences.Count == 0 ? null : invoice.BuyerReferences[0].Value),
        Party("SellerTradeParty", invoice.Seller),
        Party("BuyerTradeParty", invoice.Buyer),
        invoice.TaxRepresentativeParty is { } representative ? Element("SellerTaxRepresentativeTradeParty",
            Element("Name", representative.PartyName.Name), Address(representative.PostalAddress),
            Element("SpecifiedTaxRegistration", Element("ID", new XAttribute("schemeID", "VA"),
                representative.PartyTaxScheme.CompanyIdentifier.Content))) : null,
        Container("SellerOrderReferencedDocument", Optional("IssuerAssignedID", invoice.OrderReference?.SalesOrderId)),
        Container("BuyerOrderReferencedDocument", Id("IssuerAssignedID", invoice.OrderReference?.Id)),
        Container("ContractReferencedDocument", Id("IssuerAssignedID", invoice.ContractDocumentReference?.Id)),
        invoice.OriginatorDocumentReference is { } tender ? Element("AdditionalReferencedDocument",
            Id("IssuerAssignedID", tender.Id), Element("TypeCode", "50")) : null,
        invoice.Documents.Select(Document),
        invoice.ProjectReference is { } project && !string.IsNullOrWhiteSpace(project.Id.Content) ? Element("SpecifiedProcuringProject",
            Id("ID", project.Id), Element("Name", string.IsNullOrWhiteSpace(project.ProjectName) ? project.Id.Content : project.ProjectName)) : null);

    private static XElement Document(DocumentReference document)
    {
        if (document.DocumentTypeCode == "130")
            return Element("AdditionalReferencedDocument", Element("IssuerAssignedID", document.Id.Content),
                Element("TypeCode", "130"), Optional("ReferenceTypeCode", document.Id.SchemeIdentifier));
        var binary = document.Attachment?.EmbeddedFile;
        return Element("AdditionalReferencedDocument", Id("IssuerAssignedID", document.Id),
            Optional("URIID", document.Attachment?.ExternalReference?.Location),
            Element("TypeCode", document.DocumentTypeCode ?? "916"), Optional("Name", document.DocumentDescription),
            binary is null ? null : Element("AttachmentBinaryObject", new XAttribute("mimeCode", binary.MimeCode),
                new XAttribute("filename", binary.FileName), binary.Content));
    }

    private static XElement Party(string name, Party party)
    {
        var legal = party.LegalEntity;
        var contact = party.Contact;
        return Element(name,
            party.Identifiers.Select(i => i.Id).Where(id => id.SchemeIdentifier != "SEPA").OrderBy(i => i.SchemeIdentifier is not null)
                .Select(i => Id(i.SchemeIdentifier is null ? "ID" : "GlobalID", i)),
            Optional("Name", legal.RegistrationName), Optional("Description", legal.CompanyLegalForm),
            Container("SpecifiedLegalOrganization", Id("ID", legal.CompanyIdentifier),
                Optional("TradingBusinessName", party.PartyName.Name)),
            Container("DefinedTradeContact", Optional("PersonName", contact?.Name),
                Container("TelephoneUniversalCommunication", Optional("CompleteNumber", contact?.Telephone)),
                Container("EmailURIUniversalCommunication", Optional("URIID", contact?.Email))),
            Address(party.PostalAddress),
            party.EndpointId is { Content.Length: > 0 } endpoint ? Element("URIUniversalCommunication",
                Element("URIID", Attribute("schemeID", endpoint.SchemeId), endpoint.Content)) : null,
            party.TaxRegistrations.Select(reg => Element("SpecifiedTaxRegistration",
                Element("ID", new XAttribute("schemeID", string.Equals(reg.TaxScheme.Id.Content, "VAT",
                    StringComparison.OrdinalIgnoreCase) ? "VA" : "FC"), reg.CompanyIdentifier.Content))));
    }

    private static XElement Address(Address address) => Element("PostalTradeAddress",
        Optional("PostcodeCode", address.PostCode), Optional("LineOne", address.StreetName),
        Optional("LineTwo", address.AdditionalStreetName), Optional("LineThree", address.ThirdLine),
        Optional("CityName", address.City), Element("CountryID", address.Country.IdentificationCode),
        Optional("CountrySubDivisionName", address.CountrySubentity));

    private static XElement? Delivery(InvoiceModel invoice, bool optional)
    {
        var delivery = invoice.Delivery;
        var location = delivery?.DeliveryLocation;
        var element = Element("ApplicableHeaderTradeDelivery",
            Container("ShipToTradeParty", Id(location?.Id?.SchemeIdentifier is null ? "ID" : "GlobalID", location?.Id),
                Optional("Name", delivery?.DeliveryParty?.PartyName.Name),
                location?.Address is { } address ? Address(address) : null),
            Container("ActualDeliverySupplyChainEvent", Date("OccurrenceDateTime", delivery?.ActualDeliveryDate)),
            Container("DespatchAdviceReferencedDocument", Id("IssuerAssignedID", invoice.DespatchDocumentReference?.Id)),
            Container("ReceivingAdviceReferencedDocument", Id("IssuerAssignedID", invoice.ReceiptDocumentReference?.Id)));
        return optional && !element.HasElements ? null : element;
    }

    private static XElement Line(InvoiceLine line)
    {
        var item = line.Item;
        var price = line.PriceDetails;
        var discount = price.AllowanceCharge;
        var gross = discount?.AllowanceBaseAmount ?? price.GrossPrice;
        return Element("IncludedSupplyChainTradeLineItem",
            Element("AssociatedDocumentLineDocument", Id("LineID", line.Id),
                line.Note is { Length: > 0 } note ? Note(note) : null),
            Element("SpecifiedTradeProduct", Id("GlobalID", item.StandardIdentifier?.Id),
                Id("SellerAssignedID", item.SellersIdentifier?.Id), Id("BuyerAssignedID", item.BuyersIdentifier?.Id),
                Element("Name", item.Name), Optional("Description", item.Description),
                item.Attributes.Select(a => Element("ApplicableProductCharacteristic",
                    Element("Description", a.Name), Element("Value", a.Value))),
                item.CommodityClassifications.Select(c => c.ItemClassificationCode).Select(c =>
                    Element("DesignatedProductClassification", Element("ClassCode",
                        Attribute("listID", c.ListId), Attribute("listVersionID", c.ListVersionId), c.Content))),
                Container("OriginTradeCountry", Optional("ID", item.CountryOfOrigin?.IdentificationCode))),
            Element("SpecifiedLineTradeAgreement",
                Container("BuyerOrderReferencedDocument", Id("LineID", line.OrderLineReference?.LineId)),
                gross is null ? null : Element("GrossPriceProductTradePrice",
                    Element("ChargeAmount", gross.Value), QuantityElement("BasisQuantity", price.PriceBaseQuantity),
                    discount is null ? null : Adjustment(discount, true)),
                Element("NetPriceProductTradePrice", Element("ChargeAmount", price.PriceAmount.Value),
                    QuantityElement("BasisQuantity", price.PriceBaseQuantity),
                    line.VatInclusiveUnitPrice is { } inclusive ? Element("IncludedTradeTax",
                        Element("TypeCode", "VAT"), Element("GrandTotalAmount", inclusive)) : null)),
            Element("SpecifiedLineTradeDelivery", QuantityElement("BilledQuantity", line.InvoicedQuantity)),
            Element("SpecifiedLineTradeSettlement", Tax(line.Item.ClassifiedTaxCategory),
                Period(line.InvoicePeriod), line.Allowances.Select(a => Adjustment(a)),
                Element("SpecifiedTradeSettlementLineMonetarySummation", Money("LineTotalAmount", line.LineExtensionAmount)),
                line.DocumentReference is { } doc ? Document(doc) : null,
                Container("ReceivableSpecifiedTradeAccountingAccount", Optional("ID", line.BuyerAccountingReference))));
    }

    private static XElement Settlement(InvoiceModel invoice)
    {
        var totals = invoice.Totals;
        var tax = invoice.TaxTotals.Single(t => t.TaxAmount.CurrencyCode == invoice.CurrencyCode);
        var creditor = Creditors(invoice).SingleOrDefault();
        var mandate = invoice.Payments.SingleOrDefault(p => p.PaymentMandate != null)?.PaymentMandate;
        return Element("ApplicableHeaderTradeSettlement",
            Optional("CreditorReferenceID", creditor?.Content),
            Optional("PaymentReference", invoice.Payments.Count == 0 ? invoice.StandalonePaymentReference : invoice.Payments[0].PaymentId),
            Optional("TaxCurrencyCode", invoice.TaxCurrencyCode),
            Element("InvoiceCurrencyCode", invoice.CurrencyCode),
            invoice.PayeeParty is { } payee ? Element("PayeeTradeParty",
                payee.Identifiers.Where(i => i.Id.SchemeIdentifier != "SEPA").Select(i => Id(i.Id.SchemeIdentifier == null ? "ID" : "GlobalID", i.Id)), Element("Name", payee.PartyName.Name),
                Container("SpecifiedLegalOrganization", Id("ID", payee.LegalEntity?.CompanyIdentifier))) : null,
            invoice.Payments.Select(Payment),
            tax.Subtotals.Select((group, i) => Tax(group.TaxCategory, group, header: i == 0 ? invoice : null)),
            Period(invoice.InvoicePeriod),
            invoice.Adjustments.Select(a => Adjustment(a)),
            Container("SpecifiedTradePaymentTerms", Optional("Description", invoice.PaymentTerms?.Note),
                Date("DueDateDateTime", invoice.DueDate), Id("DirectDebitMandateID", mandate?.Id)),
            Element("SpecifiedTradeSettlementHeaderMonetarySummation",
                Money("LineTotalAmount", totals.LineExtensionAmount), Money("ChargeTotalAmount", totals.ChargeTotalAmount),
                Money("AllowanceTotalAmount", totals.SumOfAllowancesOnDocumentLevel),
                Money("TaxBasisTotalAmount", totals.TaxExclusiveAmount),
                invoice.TaxTotals.OrderBy(t => t != tax).Select(t => Element("TaxTotalAmount",
                    new XAttribute("currencyID", t.TaxAmount.CurrencyCode), Format(t.TaxAmount))),
                Money("RoundingAmount", totals.PayableRoundingAmount), Money("GrandTotalAmount", totals.TaxInclusiveAmount),
                Money("TotalPrepaidAmount", totals.PrepaidAmount), Money("DuePayableAmount", totals.PayableAmount)),
            invoice.BillingReferences.Select(b => b.InvoiceDocumentReference).Select(d =>
                Element("InvoiceReferencedDocument", Id("IssuerAssignedID", d.Id), Date("FormattedIssueDateTime", d.IssueDate))),
            Container("ReceivableSpecifiedTradeAccountingAccount", Optional("ID", invoice.BuyerAccountingReference)),
            invoice.AdvancePayments.Select(a => Element("SpecifiedAdvancePayment", Money("PaidAmount", a.PaidAmount),
                Date("FormattedReceivedDateTime", a.ReceivedDate),
                a.Taxes.Select(t => Tax(t.Category, advance: t.Amount)),
                a.Invoice is { } d ? Element("InvoiceSpecifiedReferencedDocument",
                    Id("IssuerAssignedID", d.Id), Date("FormattedIssueDateTime", d.IssueDate)) : null)));
    }

    private static XElement Payment(PaymentInstruction payment)
    {
        var account = payment.PayeeFinancialAccount;
        var proprietary = account != null && (account.IsProprietary ||
            (payment.MeansCode == "42" && !account.Id.Content.Take(2).All(char.IsAsciiLetter)));
        return Element("SpecifiedTradeSettlementPaymentMeans",
            Element("TypeCode", payment.MeansCode), Optional("Information", payment.MeansText),
            payment.PaymentCardInformation is { } card ? Element("ApplicableTradeSettlementFinancialCard",
                Element("ID", card.Number), Optional("CardholderName", card.Name)) : null,
            Container("PayerPartyDebtorFinancialAccount", Id("IBANID", payment.PaymentMandate?.PayerFinancialAccount.Id)),
            account is null ? null : Element("PayeePartyCreditorFinancialAccount",
                proprietary ? null : Id("IBANID", account.Id), Optional("AccountName", account.Name),
                proprietary ? Id("ProprietaryID", account.Id) : null),
            Container("PayeeSpecifiedCreditorFinancialInstitution", Id("BICID", account?.FinancialInstitutionBranch?.Id)));
    }

    private static XElement Tax(TaxCategory category, VatSubtotal? group = null, bool adjustment = false, InvoiceModel? header = null, Amount? advance = null) =>
        Element(advance != null ? "IncludedTradeTax" : adjustment ? "CategoryTradeTax" : "ApplicableTradeTax",
            Money("CalculatedAmount", advance ?? group?.TaxAmount), Element("TypeCode", category.TaxScheme.Id.Content),
            Optional("ExemptionReason", category.ExemptionReason), Money("BasisAmount", group?.TaxableAmount),
            Element("CategoryCode", category.Id.Content), Optional("ExemptionReasonCode", category.ExemptionReasonCode?.Content),
            Date("TaxPointDate", header?.TaxPointDate),
            Optional("DueDateTypeCode", header?.InvoicePeriod?.DescriptionCode switch
            {
                "3" => "5", "35" => "29", "432" => "72", _ => null
            }),
            category.Percent.HasValue ? Element("RateApplicablePercent", category.Percent.Value) : null);

    private static XElement Adjustment(Adjustment charge, bool price = false) =>
        Element(price ? "AppliedTradeAllowanceCharge" : "SpecifiedTradeAllowanceCharge",
            Element("ChargeIndicator", new XElement(Udt + "Indicator", charge.ChargeIndicator)),
            charge.AllowancePercentage is { } percent ? Element("CalculationPercent", percent) : null,
            price ? null : Money("BasisAmount", charge.AllowanceBaseAmount),
            Element("ActualAmount", charge.AllowanceAmount.Value),
            Optional("ReasonCode", charge.AllowanceReasonCode), Optional("Reason", charge.AllowanceReason),
            charge.TaxCategory is null ? null : Tax(charge.TaxCategory, adjustment: true));

    private static XElement Note(string content)
    {
        var note = new XmlModels.XmlInvoiceNote { Content = content };
        return Element("IncludedNote", Element("Content", note.Note), Optional("SubjectCode", note.SubjectCode));
    }

    private static XElement? Period(Period? period) => Container("BillingSpecifiedPeriod",
        Date("StartDateTime", period?.StartDate), Date("EndDateTime", period?.EndDate));

    private static XElement? Date(string name, DateOnly? date) => date is null ? null :
        Element(name, new XElement(name switch
        {
            "FormattedIssueDateTime" or "FormattedReceivedDateTime" => Qdt + "DateTimeString",
            "TaxPointDate" => Udt + "DateString",
            _ => Udt + "DateTimeString"
        }, new XAttribute("format", "102"),
            date.Value.ToString("yyyyMMdd", CultureInfo.InvariantCulture)));

    private static XElement? QuantityElement(string name, Quantity? quantity) => quantity is null ? null :
        Element(name, Attribute("unitCode", quantity.UnitCode), quantity.Value);

    private static XElement? Id(string name, Identifier? id) => id is null || string.IsNullOrEmpty(id.Content)
        ? null : Element(name, Attribute("schemeID", id.SchemeIdentifier), id.Content);

    private static XAttribute? Attribute(string name, string? value) => string.IsNullOrEmpty(value) ? null : new(name, value);
    private static string Format(Amount amount) => amount.Value.ToString("0.00##########################", CultureInfo.InvariantCulture);
    private static XElement? Money(string name, Amount? amount) => amount is null ? null : Element(name, Format(amount));
    private static XElement? Optional(string name, string? value) => string.IsNullOrWhiteSpace(value) ? null : Element(name, value);
    private static XElement Element(string name, params object?[] children) => new(Ram + name, children);
    private static XElement? Container(string name, params XElement?[] children) =>
        children.Any(c => c is not null) ? Element(name, children) : null;
}
