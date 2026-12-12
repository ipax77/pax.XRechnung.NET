using System.Globalization;
using System.Text;
using System.Xml;
using System.Xml.Linq;
using pax.XRechnung.NET.XmlModels;
using static pax.XRechnung.NET.CiiNames;

namespace pax.XRechnung.NET;

/// <summary>Writes ZUGFeRD 2.3.3 / Factur-X 1.07.3 EN16931 CII from a declared invoice.</summary>
public static partial class ZugferdXmlWriter
{
    private static readonly UTF8Encoding Utf8 = new(false, true);

    /// <summary>Serializes without running Schematron. Use ZugferdXmlValidator on the result before delivery.</summary>
    public static string Serialize(XmlInvoice invoice) => Utf8.GetString(SerializeUtf8(invoice));

    /// <summary>Serializes deterministic UTF-8 bytes without a BOM. Unsupported conversions throw NotSupportedException.</summary>
    public static byte[] SerializeUtf8(XmlInvoice invoice)
    {
        ArgumentNullException.ThrowIfNull(invoice);
        var issues = CheckConversion(invoice);
        if (issues.Count > 0)
            throw new NotSupportedException(string.Join(Environment.NewLine, issues.Select(d => $"{d.Path}: {d.Message}")));

        var root = new XElement(Rsm + "CrossIndustryInvoice",
            new XAttribute(XNamespace.Xmlns + "rsm", Rsm.NamespaceName),
            new XAttribute(XNamespace.Xmlns + "ram", Ram.NamespaceName),
            new XAttribute(XNamespace.Xmlns + "udt", Udt.NamespaceName),
            new XAttribute(XNamespace.Xmlns + "qdt", Qdt.NamespaceName),
            new XElement(Rsm + "ExchangedDocumentContext",
                Container("BusinessProcessSpecifiedDocumentContextParameter", Optional("ID", invoice.ProfileId)),
                Element("GuidelineSpecifiedDocumentContextParameter", Element("ID", Guideline))),
            new XElement(Rsm + "ExchangedDocument",
                Id("ID", invoice.Id), Element("TypeCode", invoice.InvoiceTypeCode),
                Date("IssueDateTime", invoice.IssueDate), invoice.Notes.Select(Note)),
            new XElement(Rsm + "SupplyChainTradeTransaction",
                invoice.InvoiceLines.Select(Line), Agreement(invoice), Delivery(invoice.Delivery), Settlement(invoice)));

        using var stream = new MemoryStream();
        using (var writer = XmlWriter.Create(stream, new XmlWriterSettings
        {
            Encoding = Utf8, Indent = true, NewLineChars = "\n", NewLineHandling = NewLineHandling.Entitize
        }))
            new XDocument(root).Save(writer);
        return stream.ToArray();
    }

    private static XElement Agreement(XmlInvoice invoice) => Element("ApplicableHeaderTradeAgreement",
        Optional("BuyerReference", invoice.BuyerReference),
        Party("SellerTradeParty", invoice.SellerParty.Party),
        Party("BuyerTradeParty", invoice.BuyerParty.Party),
        invoice.TaxRepresentativeParty is { } representative ? Element("SellerTaxRepresentativeTradeParty",
            Element("Name", representative.PartyName.Name), Address(representative.PostalAddress),
            Element("SpecifiedTaxRegistration", Element("ID", new XAttribute("schemeID", "VA"),
                representative.PartyTaxScheme.CompanyId))) : null,
        Container("SellerOrderReferencedDocument", Optional("IssuerAssignedID", invoice.OrderReference?.SalesOrderId)),
        Container("BuyerOrderReferencedDocument", Id("IssuerAssignedID", invoice.OrderReference?.Id)),
        Container("ContractReferencedDocument", Id("IssuerAssignedID", invoice.ContractDocumentReference?.Id)),
        invoice.AdditionalDocumentReferences.Select(Document),
        invoice.ProjectReference is { } project ? Element("SpecifiedProcuringProject",
            Id("ID", project.Id), Element("Name", project.Id.Content)) : null);

    private static XElement Document(XmlAdditionalDocumentReference document)
    {
        var binary = document.Attachment?.EmbeddedDocumentBinaryObject;
        return Element("AdditionalReferencedDocument", Id("IssuerAssignedID", document.Id),
            Optional("URIID", document.Attachment?.ExternalReference?.Uri),
            Element("TypeCode", document.DocumentTypeCode ?? "916"), Optional("Name", document.DocumentDescription),
            binary is null ? null : Element("AttachmentBinaryObject", new XAttribute("mimeCode", binary.MimeCode),
                new XAttribute("filename", binary.FileName), binary.Content));
    }

    private static XElement Party(string name, XmlParty party)
    {
        var legal = party.PartyLegalEntity;
        var contact = party.Contact;
        return Element(name,
            party.Identifiers.Select(i => i.Id).OrderBy(i => i.SchemeIdentifier is not null)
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
            party.PartyTaxSchemes.Select(reg => Element("SpecifiedTaxRegistration",
                Element("ID", new XAttribute("schemeID", string.Equals(reg.TaxScheme.Id.Content, "VAT",
                    StringComparison.OrdinalIgnoreCase) ? "VA" : "FC"), reg.CompanyId))));
    }

    private static XElement Address(XmlPostalAddress address) => Element("PostalTradeAddress",
        Optional("PostcodeCode", address.PostCode), Optional("LineOne", address.StreetName),
        Optional("LineTwo", address.AdditionalStreetName), Optional("LineThree", address.BlockName),
        Optional("CityName", address.City), Element("CountryID", address.Country.IdentificationCode),
        Optional("CountrySubDivisionName", address.CountrySubentity));

    private static XElement Delivery(XmlDelivery? delivery)
    {
        var location = delivery?.DeliveryLocation;
        return Element("ApplicableHeaderTradeDelivery",
            Container("ShipToTradeParty", Id(location?.Id?.SchemeIdentifier is null ? "ID" : "GlobalID", location?.Id),
                Optional("Name", delivery?.DeliveryParty?.PartyName.Name),
                location?.Address is { } address ? Address(address) : null),
            Container("ActualDeliverySupplyChainEvent", Date("OccurrenceDateTime", delivery?.ActualDeliveryDate)));
    }

    private static XElement Line(XmlInvoiceLine line)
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
                    QuantityElement("BasisQuantity", price.PriceBaseQuantity))),
            Element("SpecifiedLineTradeDelivery", QuantityElement("BilledQuantity", line.InvoicedQuantity)),
            Element("SpecifiedLineTradeSettlement", Tax(line.Item.ClassifiedTaxCategory),
                Period(line.InvoicePeriod), line.Allowances.Select(a => Adjustment(a)),
                Element("SpecifiedTradeSettlementLineMonetarySummation", Money("LineTotalAmount", line.LineExtensionAmount)),
                Container("ReceivableSpecifiedTradeAccountingAccount", Optional("ID", line.BuyerAccountingReference))));
    }

    private static XElement Settlement(XmlInvoice invoice)
    {
        var totals = invoice.LegalMonetaryTotal;
        var tax = invoice.TaxTotals[0];
        return Element("ApplicableHeaderTradeSettlement",
            Optional("PaymentReference", invoice.PaymentInstructions.FirstOrDefault()?.PaymentId),
            Element("InvoiceCurrencyCode", invoice.DocumentCurrencyCode),
            invoice.PayeeParty is { } payee ? Element("PayeeTradeParty",
                payee.Identifiers.Select(i => Id("ID", i.Id)), Element("Name", payee.PartyName.Name),
                Container("SpecifiedLegalOrganization", Id("ID", payee.PartyLegalEntity?.CompanyIdentifier))) : null,
            invoice.PaymentInstructions.Select(Payment),
            tax.TaxSubTotal.Select(group => Tax(group.TaxCategory, group)),
            Period(invoice.InvoicePeriod),
            invoice.AllowanceCharges.Select(a => Adjustment(a)),
            Container("SpecifiedTradePaymentTerms", Optional("Description", invoice.PaymentTerms?.Note),
                Date("DueDateDateTime", invoice.DueDate)),
            Element("SpecifiedTradeSettlementHeaderMonetarySummation",
                Money("LineTotalAmount", totals.LineExtensionAmount), Money("ChargeTotalAmount", totals.ChargeTotalAmount),
                Money("AllowanceTotalAmount", totals.SumOfAllowancesOnDocumentLevel),
                Money("TaxBasisTotalAmount", totals.TaxExclusiveAmount),
                Element("TaxTotalAmount", new XAttribute("currencyID", invoice.DocumentCurrencyCode), Format(tax.TaxAmount)),
                Money("RoundingAmount", totals.PayableRoundingAmount), Money("GrandTotalAmount", totals.TaxInclusiveAmount),
                Money("TotalPrepaidAmount", totals.PrepaidAmount), Money("DuePayableAmount", totals.PayableAmount)),
            Container("ReceivableSpecifiedTradeAccountingAccount", Optional("ID", invoice.BuyerAccountingReference)));
    }

    private static XElement Payment(XmlPaymentMeans payment)
    {
        var account = payment.PayeeFinancialAccount;
        return Element("SpecifiedTradeSettlementPaymentMeans",
            Element("TypeCode", payment.PaymentMeansTypeCode), Optional("Information", payment.PaymentMeansText),
            account is null ? null : Element("PayeePartyCreditorFinancialAccount",
                Id("IBANID", account.Id), Optional("AccountName", account.Name)),
            Container("PayeeSpecifiedCreditorFinancialInstitution", Id("BICID", account?.FinancialInstitutionBranch?.Id)));
    }

    private static XElement Tax(XmlTaxCategory category, XmlTaxSubTotal? group = null, bool adjustment = false) =>
        Element(adjustment ? "CategoryTradeTax" : "ApplicableTradeTax",
            Money("CalculatedAmount", group?.TaxAmount), Element("TypeCode", category.TaxScheme.Id.Content),
            Optional("ExemptionReason", category.ExemptionReason), Money("BasisAmount", group?.TaxableAmount),
            Element("CategoryCode", category.Id.Content), Optional("ExemptionReasonCode", category.ExemptionReasonCode?.Content),
            category.Percent.HasValue ? Element("RateApplicablePercent", category.Percent.Value) : null);

    private static XElement Adjustment(XmlAllowanceCharge charge, bool price = false) =>
        Element(price ? "AppliedTradeAllowanceCharge" : "SpecifiedTradeAllowanceCharge",
            Element("ChargeIndicator", new XElement(Udt + "Indicator", charge.ChargeIndicator)),
            charge.AllowancePercentage is { } percent ? Element("CalculationPercent", percent) : null,
            price ? null : Money("BasisAmount", charge.AllowanceBaseAmount),
            Element("ActualAmount", charge.AllowanceAmount.Value),
            Optional("ReasonCode", charge.AllowanceReasonCode), Optional("Reason", charge.AllowanceReason),
            charge.TaxCategory is null ? null : Tax(charge.TaxCategory, adjustment: true));

    private static XElement Note(string content)
    {
        var note = new XmlInvoiceNote { Content = content };
        return Element("IncludedNote", Element("Content", note.Note), Optional("SubjectCode", note.SubjectCode));
    }

    private static XElement? Period(XmlPeriod? period) => Container("BillingSpecifiedPeriod",
        Date("StartDateTime", period?.StartDate), Date("EndDateTime", period?.EndDate));

    private static XElement? Date(string name, XmlDate? date) => date is null ? null :
        Element(name, new XElement(Udt + "DateTimeString", new XAttribute("format", "102"),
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
