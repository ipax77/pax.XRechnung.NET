using System.Globalization;
using System.Text;
using System.Xml;
using System.Xml.Linq;
using pax.XRechnung.NET.Invoicing;

namespace pax.XRechnung.CII;

/// <summary>
/// Serializes a calculated invoice to ZUGFeRD 2.3.3 / Factur-X 1.07.3 EN16931 CII.
/// All monetary totals come from the snapshot; this writer performs no invoice calculations.
/// </summary>
public static class CiiInvoiceGenerator
{
    private static readonly XNamespace Rsm = "urn:un:unece:uncefact:data:standard:CrossIndustryInvoice:100";
    private static readonly XNamespace Ram = "urn:un:unece:uncefact:data:standard:ReusableAggregateBusinessInformationEntity:100";
    private static readonly XNamespace Udt = "urn:un:unece:uncefact:data:standard:UnqualifiedDataType:100";
    private static readonly XNamespace Qdt = "urn:un:unece:uncefact:data:standard:QualifiedDataType:100";
    private static readonly UTF8Encoding Utf8 = new(encoderShouldEmitUTF8Identifier: false);

    /// <summary>Serializes the snapshot as XML with a UTF-8 declaration.</summary>
    /// <param name="invoice">The validated snapshot produced by the core calculator.</param>
    /// <returns>EN16931 CII XML. Validate it before use as an invoice artifact.</returns>
    public static string Serialize(CalculatedInvoice invoice) => Utf8.GetString(SerializeUtf8(invoice));

    /// <summary>Serializes deterministic UTF-8 XML bytes without a byte-order mark.</summary>
    /// <param name="invoice">The validated snapshot produced by the core calculator.</param>
    /// <returns>The bytes to validate and, after successful validation, embed unchanged in a PDF.</returns>
    public static byte[] SerializeUtf8(CalculatedInvoice invoice)
    {
        ArgumentNullException.ThrowIfNull(invoice);
        var input = invoice.Details;
        var document = new XDocument(new XDeclaration("1.0", "utf-8", null),
            new XElement(Rsm + "CrossIndustryInvoice",
                new XAttribute(XNamespace.Xmlns + "rsm", Rsm.NamespaceName),
                new XAttribute(XNamespace.Xmlns + "ram", Ram.NamespaceName),
                new XAttribute(XNamespace.Xmlns + "udt", Udt.NamespaceName),
                new XAttribute(XNamespace.Xmlns + "qdt", Qdt.NamespaceName),
                new XElement(Rsm + "ExchangedDocumentContext",
                    new XElement(Ram + "GuidelineSpecifiedDocumentContextParameter",
                        Element("ID", "urn:cen.eu:en16931:2017"))),
                new XElement(Rsm + "ExchangedDocument",
                    Element("ID", input.Number),
                    Element("TypeCode", "380"),
                    DateElement("IssueDateTime", input.IssueDate),
                    string.IsNullOrWhiteSpace(input.Note) ? null :
                        new XElement(Ram + "IncludedNote", Element("Content", input.Note))),
                new XElement(Rsm + "SupplyChainTradeTransaction",
                    invoice.Lines.Select(Line),
                    new XElement(Ram + "ApplicableHeaderTradeAgreement",
                        Element("BuyerReference", input.BuyerReference),
                        Party("SellerTradeParty", input.Seller),
                        Party("BuyerTradeParty", input.Buyer)),
                    // This container is required by the EN16931 schema even when no delivery date is supplied.
                    new XElement(Ram + "ApplicableHeaderTradeDelivery"),
                    HeaderSettlement(invoice))));

        using var stream = new MemoryStream();
        using (var writer = XmlWriter.Create(stream, new XmlWriterSettings
        {
            Encoding = Utf8,
            Indent = true,
            NewLineChars = "\n",
            NewLineHandling = NewLineHandling.Entitize,
            OmitXmlDeclaration = false,
            CloseOutput = false
        }))
        {
            document.Save(writer);
        }
        return stream.ToArray();
    }

    private static XElement Line(CalculatedInvoiceLine line)
    {
        var input = line.Input;
        return new XElement(Ram + "IncludedSupplyChainTradeLineItem",
            new XElement(Ram + "AssociatedDocumentLineDocument", Element("LineID", input.Id)),
            new XElement(Ram + "SpecifiedTradeProduct",
                Element("Name", input.Name), Optional("Description", input.Description)),
            new XElement(Ram + "SpecifiedLineTradeAgreement",
                new XElement(Ram + "NetPriceProductTradePrice",
                    Element("ChargeAmount", Number(input.UnitPrice)),
                    new XElement(Ram + "BasisQuantity", new XAttribute("unitCode", input.UnitCode), "1"))),
            new XElement(Ram + "SpecifiedLineTradeDelivery",
                new XElement(Ram + "BilledQuantity", new XAttribute("unitCode", input.UnitCode), Number(input.Quantity))),
            new XElement(Ram + "SpecifiedLineTradeSettlement",
                Tax("ApplicableTradeTax", input.Vat),
                input.Adjustments.Select(adjustment => Adjustment(adjustment, documentLevel: false)),
                new XElement(Ram + "SpecifiedTradeSettlementLineMonetarySummation",
                    Element("LineTotalAmount", Money(line.NetAmount)))));
    }

    private static XElement Party(string elementName, InvoiceParty party) => new(Ram + elementName,
        Element("Name", party.Name),
        Contact(party),
        new XElement(Ram + "PostalTradeAddress",
            Element("PostcodeCode", party.Postcode),
            Element("LineOne", party.Street),
            Element("CityName", party.City),
            Element("CountryID", party.CountryCode)),
        new XElement(Ram + "URIUniversalCommunication",
            new XElement(Ram + "URIID", new XAttribute("schemeID", party.EndpointSchemeId), party.EndpointValue)),
        string.IsNullOrWhiteSpace(party.VatId) ? null :
            new XElement(Ram + "SpecifiedTaxRegistration",
                new XElement(Ram + "ID", new XAttribute("schemeID", "VA"), party.VatId)));

    private static XElement? Contact(InvoiceParty party)
    {
        if (string.IsNullOrWhiteSpace(party.ContactName) && string.IsNullOrWhiteSpace(party.Phone) && string.IsNullOrWhiteSpace(party.Email))
            return null;

        return new XElement(Ram + "DefinedTradeContact",
            Optional("PersonName", party.ContactName),
            string.IsNullOrWhiteSpace(party.Phone) ? null :
                new XElement(Ram + "TelephoneUniversalCommunication", Element("CompleteNumber", party.Phone)),
            string.IsNullOrWhiteSpace(party.Email) ? null :
                new XElement(Ram + "EmailURIUniversalCommunication", Element("URIID", party.Email)));
    }

    private static XElement HeaderSettlement(CalculatedInvoice invoice)
    {
        var input = invoice.Details;
        var payment = input.Payment;
        var totals = invoice.Totals;
        return new XElement(Ram + "ApplicableHeaderTradeSettlement",
            Optional("PaymentReference", payment.Reference),
            Element("InvoiceCurrencyCode", input.CurrencyCode),
            new XElement(Ram + "SpecifiedTradeSettlementPaymentMeans",
                Element("TypeCode", payment.MeansCode),
                new XElement(Ram + "PayeePartyCreditorFinancialAccount",
                    Element("IBANID", payment.Iban), Optional("AccountName", payment.AccountName)),
                string.IsNullOrWhiteSpace(payment.Bic) ? null :
                    new XElement(Ram + "PayeeSpecifiedCreditorFinancialInstitution", Element("BICID", payment.Bic))),
            invoice.VatBreakdown.Select(tax => new XElement(Ram + "ApplicableTradeTax",
                Element("CalculatedAmount", Money(tax.TaxAmount)),
                Element("TypeCode", "VAT"),
                Element("BasisAmount", Money(tax.TaxableAmount)),
                Element("CategoryCode", tax.CategoryCode),
                Element("RateApplicablePercent", Number(tax.Rate)))),
            input.DocumentAdjustments.Select(adjustment => Adjustment(adjustment, documentLevel: true)),
            new XElement(Ram + "SpecifiedTradePaymentTerms",
                Optional("Description", input.PaymentTerms),
                DateElement("DueDateDateTime", input.DueDate)),
            new XElement(Ram + "SpecifiedTradeSettlementHeaderMonetarySummation",
                Element("LineTotalAmount", Money(totals.LineNetTotal)),
                Element("ChargeTotalAmount", Money(totals.ChargeTotal)),
                Element("AllowanceTotalAmount", Money(totals.AllowanceTotal)),
                Element("TaxBasisTotalAmount", Money(totals.TaxExclusiveTotal)),
                new XElement(Ram + "TaxTotalAmount", new XAttribute("currencyID", input.CurrencyCode), Money(totals.TaxTotal)),
                Element("GrandTotalAmount", Money(totals.TaxInclusiveTotal)),
                Element("DuePayableAmount", Money(totals.PayableAmount))));
    }

    private static XElement Adjustment(InvoiceAdjustmentInput adjustment, bool documentLevel) => new(Ram + "SpecifiedTradeAllowanceCharge",
        new XElement(Ram + "ChargeIndicator", new XElement(Udt + "Indicator", adjustment.IsCharge)),
        Element("ActualAmount", Money(adjustment.Amount)),
        Element("Reason", adjustment.Reason),
        documentLevel ? Tax("CategoryTradeTax", adjustment.Vat
            ?? throw new InvalidOperationException("A calculated document adjustment must have explicit VAT treatment.")) : null);

    private static XElement Tax(string name, InvoiceVat vat) => new(Ram + name,
        Element("TypeCode", "VAT"),
        Element("CategoryCode", vat.CategoryCode),
        Element("RateApplicablePercent", Number(vat.Rate)));

    private static XElement DateElement(string name, DateOnly value) => new(Ram + name,
        new XElement(Udt + "DateTimeString", new XAttribute("format", "102"), value.ToString("yyyyMMdd", CultureInfo.InvariantCulture)));

    private static XElement Element(string name, string value) => new(Ram + name, value);
    private static XElement? Optional(string name, string? value) => string.IsNullOrWhiteSpace(value) ? null : Element(name, value);
    private static string Number(decimal value) => value.ToString(CultureInfo.InvariantCulture);
    private static string Money(decimal value) => value.ToString("0.00", CultureInfo.InvariantCulture);
}
