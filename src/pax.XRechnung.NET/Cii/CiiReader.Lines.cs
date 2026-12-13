using System.Globalization;
using System.Xml;
using System.Xml.Linq;
using pax.XRechnung.NET.Semantics;
using static pax.XRechnung.NET.CiiNames;

namespace pax.XRechnung.NET;

internal sealed partial class CiiReader
{
    private InvoiceLine Line(XElement line)
    {
        var document = Required(line, Ram + "AssociatedDocumentLineDocument");
        var agreement = Required(line, Ram + "SpecifiedLineTradeAgreement");
        var delivery = Required(line, Ram + "SpecifiedLineTradeDelivery");
        var settlement = Required(line, Ram + "SpecifiedLineTradeSettlement");
        var totals = Required(settlement, Ram + "SpecifiedTradeSettlementLineMonetarySummation");
        var order = IdentifierOf(agreement.Element(Ram + "BuyerOrderReferencedDocument"), "LineID");
        var id = IdentifierOf(document, "LineID") ?? throw new FormatException("Missing line identifier.");
        return new()
        {
            Id = id,
            Note = document.Element(Ram + "IncludedNote") is { } note ? Note(note) : null,
            Item = Product(Required(line, Ram + "SpecifiedTradeProduct"), Required(settlement, Ram + "ApplicableTradeTax")),
            OrderLineReference = order == null ? null : new() { LineId = order },
            PriceDetails = Price(agreement, id.Content),
            VatInclusiveUnitPrice = IncludedPrice(agreement),
            InvoicedQuantity = QuantityOf(Required(delivery, Ram + "BilledQuantity")),
            InvoicePeriod = Period(settlement),
            Allowances = settlement.Elements(Ram + "SpecifiedTradeAllowanceCharge").Select(Adjustment).ToInvoiceValues(),
            LineExtensionAmount = Money(totals, "LineTotalAmount"),
            DocumentReference = settlement.Element(Ram + "AdditionalReferencedDocument") is { } doc ? Document(doc) : null,
            BuyerAccountingReference = Optional(settlement.Element(Ram + "ReceivableSpecifiedTradeAccountingAccount"), "ID")
        };
    }

    private Item Product(XElement item, XElement tax) => new()
    {
        Name = Text(item, "Name"), Description = Optional(item, "Description"),
        StandardIdentifier = IdentifierOf(item, "GlobalID") is { } global ? new() { Id = global } : null,
        BuyersIdentifier = IdentifierOf(item, "BuyerAssignedID") is { } buyer ? new() { Id = buyer } : null,
        SellersIdentifier = IdentifierOf(item, "SellerAssignedID") is { } seller ? new() { Id = seller } : null,
        ClassifiedTaxCategory = Tax(tax),
        CountryOfOrigin = Optional(item.Element(Ram + "OriginTradeCountry"), "ID") is { } country
            ? new() { IdentificationCode = country } : null,
        Attributes = item.Elements(Ram + "ApplicableProductCharacteristic").Select(a =>
            new ProductProperty { Name = Text(a, "Description"), Value = Text(a, "Value") }).ToInvoiceValues(),
        CommodityClassifications = item.Elements(Ram + "DesignatedProductClassification")
            .Select(c => Required(c, Ram + "ClassCode")).Select(c => new CommodityClassification
            {
                ItemClassificationCode = new()
                {
                    Content = Value(c), ListId = Attribute(c, "listID") ?? "",
                    ListVersionId = Attribute(c, "listVersionID")
                }
            }).ToInvoiceValues()
    };

    // BT-X-619 is independent of the pre-discount price (BT-148).
    private decimal? IncludedPrice(XElement agreement)
    {
        if (!v26 || agreement.Element(Ram + "NetPriceProductTradePrice")?.Element(Ram + "IncludedTradeTax") is not { } tax ||
            tax.Element(Ram + "GrandTotalAmount") is null) return null;
        if (Text(tax, "TypeCode") != "VAT") throw new NotSupportedException("BT-X-619 requires VAT.");
        return Number(tax, "GrandTotalAmount");
    }

    private Price Price(XElement agreement, string lineId)
    {
        var net = Required(agreement, Ram + "NetPriceProductTradePrice");
        var price = new Price
        {
            PriceAmount = Money(net, "ChargeAmount"),
            PriceBaseQuantity = net.Element(Ram + "BasisQuantity") is { } basis ? QuantityOf(basis) : null
        };
        if (agreement.Element(Ram + "GrossPriceProductTradePrice") is not { } gross) return price;
        if (gross.Element(Ram + "BasisQuantity") is { } grossBasis)
        {
            var quantity = QuantityOf(grossBasis);
            if (quantity.Value != (price.PriceBaseQuantity?.Value ?? 1m) ||
                quantity.UnitCode != price.PriceBaseQuantity?.UnitCode)
                conflicts.Add(new($"BG-25[{lineId}]/BT-149",
                    FormattableString.Invariant($"Gross basis {quantity.Value} {quantity.UnitCode} differs from net basis {price.PriceBaseQuantity?.Value ?? 1m} {price.PriceBaseQuantity?.UnitCode}.")));
        }
        var amount = Money(gross, "ChargeAmount");
        if (gross.Element(Ram + "AppliedTradeAllowanceCharge") is { } discount)
        {
            var adjustment = Adjustment(discount);
            if (adjustment.AllowanceBaseAmount is { } declared && declared.Value != amount.Value)
                conflicts.Add(new($"BG-25[{lineId}]/BT-148",
                    FormattableString.Invariant($"Allowance basis {declared.Value} differs from BT-148 gross price {amount.Value}.")));
            return price with { AllowanceCharge = adjustment with { AllowanceBaseAmount = amount } };
        }
        return price with { GrossPrice = amount };
    }

    private Adjustment Adjustment(XElement e) => new()
    {
        ChargeIndicator = XmlConvert.ToBoolean(Value(Required(Required(e, Ram + "ChargeIndicator"), Udt + "Indicator"))),
        AllowancePercentage = Number(e, "CalculationPercent"),
        AllowanceBaseAmount = OptionalMoney(e, "BasisAmount"), AllowanceAmount = Money(e, "ActualAmount"),
        AllowanceReason = Optional(e, "Reason"), AllowanceReasonCode = Optional(e, "ReasonCode"),
        TaxCategory = e.Element(Ram + "CategoryTradeTax") is { } tax ? Tax(tax) : null
    };

    private TaxCategory Tax(XElement tax) => new()
    {
        Id = new() { Content = Text(tax, "CategoryCode") }, Percent = Number(tax, "RateApplicablePercent"),
        TaxScheme = new() { Id = new() { Content = Text(tax, "TypeCode") } },
        ExemptionReason = Optional(tax, "ExemptionReason"),
        ExemptionReasonCode = Optional(tax, "ExemptionReasonCode") is { } code ? new() { Content = code } : null
    };

    private string Note(XElement note)
    {
        var parsed = new XmlModels.XmlInvoiceNote { Note = Text(note, "Content"), SubjectCode = Optional(note, "SubjectCode") };
        if (new XmlModels.XmlInvoiceNote { Content = parsed.Content }.SubjectCode != parsed.SubjectCode)
            throw new NotSupportedException("The note cannot be represented unambiguously using the #subject# convention.");
        return parsed.Content;
    }

    private Period? Period(XElement parent) => parent.Element(Ram + "BillingSpecifiedPeriod") is { } period
        ? new() { StartDate = Date(period, "StartDateTime"), EndDate = Date(period, "EndDateTime") } : null;

    private DateOnly? Date(XElement? parent, string name)
    {
        if (parent?.Element(Ram + name) is not { } date) return null;
        var text = Required(date, name switch
        {
            "FormattedIssueDateTime" or "FormattedReceivedDateTime" => Qdt + "DateTimeString",
            "TaxPointDate" => Udt + "DateString",
            _ => Udt + "DateTimeString"
        });
        if (Attribute(text, "format") != "102")
            throw new NotSupportedException($"Unsupported date format in {name}.");
        return DateOnly.ParseExact(Value(text), "yyyyMMdd", CultureInfo.InvariantCulture);
    }

    private Identifier? IdentifierOf(XElement? parent, string name) =>
        parent?.Element(Ram + name) is { } id ? Identifier(id) : null;
    private Identifier Identifier(XElement id) => new() { Content = Value(id), SchemeIdentifier = Attribute(id, "schemeID") };
    private Quantity QuantityOf(XElement q) => new() { Value = DecimalValue(q), UnitCode = Attribute(q, "unitCode") };
    private Amount? OptionalMoney(XElement parent, string name) => parent.Element(Ram + name) == null ? null : Money(parent, name);
    private Amount Money(XElement parent, string name)
    {
        var element = Required(parent, Ram + name);
        return new() { Value = DecimalValue(element), CurrencyCode = Attribute(element, "currencyID") ?? currency };
    }

    private decimal? Number(XElement parent, string name) => parent.Element(Ram + name) is { } e ? DecimalValue(e) : null;

    private decimal DecimalValue(XElement e) => ParseDecimal(Value(e), e.Name.LocalName);

    internal static decimal ParseDecimal(string text, string field)
    {
        var raw = text.Trim();
        var value = XmlConvert.ToDecimal(raw);
        // Decimal.Parse can round excess fractional digits without throwing.
        static string Normalize(string s)
        {
            var unsigned = s.TrimStart('+', '-').TrimStart('0');
            return unsigned.Contains('.', StringComparison.Ordinal) ? unsigned.TrimEnd('0').TrimEnd('.') : unsigned;
        }
        if (Normalize(raw) != Normalize(XmlConvert.ToString(value)))
            throw new FormatException($"Loss of decimal precision in {field}.");
        return value;
    }

    private static XElement Required(XElement parent, XName name) =>
        parent.Element(name) ?? throw new FormatException($"Missing {parent.Name.LocalName}/{name.LocalName}.");
    private string Text(XElement? parent, string name) => Optional(parent, name) ?? throw new FormatException($"Missing {name}.");
    private string? Optional(XElement? parent, string name) => parent?.Element(Ram + name) is { } e ? Value(e) : null;
    private string Value(XElement element)
    {
        consumed.Add(element);
        return element.Value;
    }
}
