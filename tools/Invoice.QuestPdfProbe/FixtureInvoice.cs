using System.Globalization;
using System.Xml;
using System.Xml.Linq;

namespace Invoice.QuestPdfProbe;

// A projection of the two controlled probe fixtures, not a general CII importer
// or the future rich invoice model. Amounts come from validated XML unchanged.
internal sealed record FixtureInvoice(
    string Number, DateOnly IssueDate, DateOnly DeliveryDate, string Currency,
    Party Seller, Party Buyer, IReadOnlyList<string> Notes, string PaymentTerms,
    IReadOnlyList<InvoiceLine> Lines, IReadOnlyList<VatSubtotal> Taxes, Totals Totals)
{
    internal static readonly XNamespace Rsm = "urn:un:unece:uncefact:data:standard:CrossIndustryInvoice:100";
    internal static readonly XNamespace Ram = "urn:un:unece:uncefact:data:standard:ReusableAggregateBusinessInformationEntity:100";
    internal static readonly XNamespace Udt = "urn:un:unece:uncefact:data:standard:UnqualifiedDataType:100";

    internal static XDocument Load(byte[] bytes)
    {
        using var stream = new MemoryStream(bytes, writable: false);
        using var reader = XmlReader.Create(stream, new XmlReaderSettings
        {
            DtdProcessing = DtdProcessing.Prohibit, XmlResolver = null
        });
        return XDocument.Load(reader);
    }

    internal static FixtureInvoice Read(byte[] bytes)
    {
        var root = Load(bytes).Root ?? throw new InvalidDataException("Missing CII root.");
        var document = Required(root, Rsm + "ExchangedDocument");
        var transaction = Required(root, Rsm + "SupplyChainTradeTransaction");
        var agreement = Required(transaction, Ram + "ApplicableHeaderTradeAgreement");
        var settlement = Required(transaction, Ram + "ApplicableHeaderTradeSettlement");
        var totals = Required(settlement, Ram + "SpecifiedTradeSettlementHeaderMonetarySummation");
        var delivery = Required(transaction, Ram + "ApplicableHeaderTradeDelivery");
        return new FixtureInvoice(
            Value(document, "ID"), Date(Required(document, Ram + "IssueDateTime")),
            Date(Required(Required(delivery, Ram + "ActualDeliverySupplyChainEvent"), Ram + "OccurrenceDateTime")),
            Value(settlement, "InvoiceCurrencyCode"),
            ReadParty(Required(agreement, Ram + "SellerTradeParty")),
            ReadParty(Required(agreement, Ram + "BuyerTradeParty")),
            document.Elements(Ram + "IncludedNote").Select(note => Value(note, "Content")).ToArray(),
            Value(Required(settlement, Ram + "SpecifiedTradePaymentTerms"), "Description"),
            transaction.Elements(Ram + "IncludedSupplyChainTradeLineItem").Select(ReadLine).ToArray(),
            settlement.Elements(Ram + "ApplicableTradeTax").Select(tax => new VatSubtotal(
                Value(tax, "CategoryCode"), Amount(tax, "RateApplicablePercent"),
                Amount(tax, "BasisAmount"), Amount(tax, "CalculatedAmount"))).ToArray(),
            new Totals(Amount(totals, "LineTotalAmount"), Amount(totals, "ChargeTotalAmount"),
                Amount(totals, "AllowanceTotalAmount"), Amount(totals, "TaxBasisTotalAmount"),
                Amount(totals, "TaxTotalAmount"), Amount(totals, "GrandTotalAmount"),
                Amount(totals, "TotalPrepaidAmount"), Amount(totals, "DuePayableAmount")));
    }

    private static Party ReadParty(XElement party)
    {
        var address = Required(party, Ram + "PostalTradeAddress");
        var identifiers = party.Elements().Where(e => e.Name == Ram + "ID" || e.Name == Ram + "GlobalID")
            .Concat(party.Elements(Ram + "SpecifiedTaxRegistration").Select(e => Required(e, Ram + "ID")))
            .Select(e => $"{(string?)e.Attribute("schemeID") ?? "ID"}: {e.Value.Trim()}").ToArray();
        return new Party(Value(party, "Name"), Value(address, "LineOne"), Value(address, "PostcodeCode"),
            Value(address, "CityName"), Value(address, "CountryID"), identifiers);
    }

    private static InvoiceLine ReadLine(XElement line)
    {
        var product = Required(line, Ram + "SpecifiedTradeProduct");
        var price = Required(Required(line, Ram + "SpecifiedLineTradeAgreement"), Ram + "NetPriceProductTradePrice");
        var quantity = Required(Required(line, Ram + "SpecifiedLineTradeDelivery"), Ram + "BilledQuantity");
        var settlement = Required(line, Ram + "SpecifiedLineTradeSettlement");
        var tax = Required(settlement, Ram + "ApplicableTradeTax");
        return new InvoiceLine(Value(Required(line, Ram + "AssociatedDocumentLineDocument"), "LineID"),
            Value(product, "Name"), (string?)product.Element(Ram + "Description"),
            Value(product, "SellerAssignedID"), Value(product, "GlobalID"),
            decimal.Parse(quantity.Value, CultureInfo.InvariantCulture),
            (string?)quantity.Attribute("unitCode") ?? throw new InvalidDataException("Missing quantity unit."),
            Amount(price, "ChargeAmount"), Value(tax, "CategoryCode"), Amount(tax, "RateApplicablePercent"),
            Amount(Required(settlement, Ram + "SpecifiedTradeSettlementLineMonetarySummation"), "LineTotalAmount"));
    }

    private static XElement Required(XElement parent, XName name) => parent.Element(name)
        ?? throw new InvalidDataException($"Missing probe display field: {parent.Name.LocalName}/{name.LocalName}.");
    private static string Value(XElement parent, string name) => Required(parent, Ram + name).Value.Trim();
    private static decimal Amount(XElement parent, string name) => decimal.Parse(Value(parent, name), CultureInfo.InvariantCulture);
    private static DateOnly Date(XElement parent)
    {
        var value = Required(parent, Udt + "DateTimeString");
        if ((string?)value.Attribute("format") != "102")
            throw new InvalidDataException("The probe requires date format 102 (yyyyMMdd).");
        return DateOnly.ParseExact(value.Value, "yyyyMMdd", CultureInfo.InvariantCulture);
    }
}

internal sealed record Party(string Name, string Street, string Postcode, string City, string Country, IReadOnlyList<string> Identifiers);
internal sealed record InvoiceLine(string Id, string Name, string? Description, string SellerId, string GlobalId,
    decimal Quantity, string Unit, decimal UnitPrice, string VatCategory, decimal VatRate, decimal NetAmount);
internal sealed record VatSubtotal(string Category, decimal Rate, decimal Basis, decimal Tax);
internal sealed record Totals(decimal Lines, decimal Charges, decimal Allowances, decimal Net, decimal Tax,
    decimal Gross, decimal Prepaid, decimal Payable);
