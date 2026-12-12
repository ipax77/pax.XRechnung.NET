using System.Xml;
using System.Xml.Linq;
using pax.XRechnung.NET.XmlModels;
using static pax.XRechnung.NET.CiiNames;

namespace pax.XRechnung.NET;

/// <summary>Validates and maps EN16931 CII without recalculating declared amounts.</summary>
public static class ZugferdXmlReader
{
    /// <summary>Returns original validation findings, conversion diagnostics and a complete invoice on success.</summary>
    public static ZugferdReadResult Read(string xmlText)
    {
        var validation = ZugferdXmlValidator.Validate(xmlText, out var document);
        if (document is null) return new(null, validation, []);
        try
        {
            using var reader = new XmlNodeReader(document);
            var root = XElement.Load(reader);
            var mapper = new CiiReader();
            var invoice = mapper.Map(root);
            var diagnostics = mapper.Unmapped(root).Concat(ZugferdXmlWriter.CheckConversion(invoice)).ToArray();
            return new(diagnostics.Length == 0 ? invoice : null, validation, diagnostics);
        }
        catch (Exception ex) when (ex is FormatException or OverflowException or InvalidOperationException or NotSupportedException)
        {
            return new(null, validation, [new("CrossIndustryInvoice", ex.Message)]);
        }
    }
}

// Mark each value consumed. A new or repeating business term must never disappear into a partial result.
internal sealed partial class CiiReader
{
    private readonly HashSet<XElement> consumed = [];
    private string currency = string.Empty;

    internal IEnumerable<ZugferdDiagnostic> Unmapped(XElement root) =>
        root.Descendants().Where(e => !e.HasElements && !consumed.Contains(e) &&
            (e.Name != Ram + "ApplicableHeaderTradeDelivery" || e.Value.Length > 0))
            .Select(e => new ZugferdDiagnostic(string.Join("/", e.AncestorsAndSelf().Reverse().Select(a => a.Name.LocalName)),
                "This field or additional occurrence cannot be represented in the supported invoice model."));

    internal XmlInvoice Map(XElement root)
    {
        var context = Required(root, Rsm + "ExchangedDocumentContext");
        var header = Required(root, Rsm + "ExchangedDocument");
        var transaction = Required(root, Rsm + "SupplyChainTradeTransaction");
        var agreement = Required(transaction, Ram + "ApplicableHeaderTradeAgreement");
        var settlement = Required(transaction, Ram + "ApplicableHeaderTradeSettlement");
        var terms = settlement.Element(Ram + "SpecifiedTradePaymentTerms");
        var totals = Required(settlement, Ram + "SpecifiedTradeSettlementHeaderMonetarySummation");
        currency = Text(settlement, "InvoiceCurrencyCode");
        // The validator has already checked the guideline. XmlInvoice.CustomizationId belongs to UBL.
        _ = Text(context.Element(Ram + "GuidelineSpecifiedDocumentContextParameter"), "ID");
        var purchase = IdentifierOf(agreement.Element(Ram + "BuyerOrderReferencedDocument"), "IssuerAssignedID");
        var sales = Optional(agreement.Element(Ram + "SellerOrderReferencedDocument"), "IssuerAssignedID");
        var project = agreement.Element(Ram + "SpecifiedProcuringProject");
        var projectId = IdentifierOf(project, "ID");
        if (project != null && Optional(project, "Name") != projectId?.Content)
            throw new NotSupportedException("A distinct project name cannot be represented by ProjectReference.");
        var reference = Optional(settlement, "PaymentReference");
        var payments = settlement.Elements(Ram + "SpecifiedTradeSettlementPaymentMeans")
            .Select(p => Payment(p, reference)).ToList();
        if (payments.Count == 0 && reference != null)
            throw new NotSupportedException("PaymentReference without payment instructions cannot be mapped.");

        return new()
        {
            ProfileId = Optional(context.Element(Ram + "BusinessProcessSpecifiedDocumentContextParameter"), "ID") ?? "",
            Id = IdentifierOf(header, "ID") ?? throw new FormatException("Missing invoice ID."),
            InvoiceTypeCode = Text(header, "TypeCode"),
            IssueDate = Date(header, "IssueDateTime") ?? throw new FormatException("Missing issue date."),
            Notes = header.Elements(Ram + "IncludedNote").Select(Note).ToList(),
            DocumentCurrencyCode = currency,
            BuyerReference = Optional(agreement, "BuyerReference") ?? "",
            BuyerAccountingReference = Optional(settlement.Element(Ram + "ReceivableSpecifiedTradeAccountingAccount"), "ID"),
            SellerParty = new() { Party = Party(Required(agreement, Ram + "SellerTradeParty")) },
            BuyerParty = new() { Party = Party(Required(agreement, Ram + "BuyerTradeParty")) },
            PayeeParty = settlement.Element(Ram + "PayeeTradeParty") is { } payee ? Payee(payee) : null,
            TaxRepresentativeParty = agreement.Element(Ram + "SellerTaxRepresentativeTradeParty") is { } rep ? Representative(rep) : null,
            Delivery = Delivery(Required(transaction, Ram + "ApplicableHeaderTradeDelivery")),
            OrderReference = purchase == null && sales == null ? null : new() { Id = purchase ?? new(), SalesOrderId = sales },
            ProjectReference = projectId is null ? null : new() { Id = projectId },
            ContractDocumentReference = IdentifierOf(agreement.Element(Ram + "ContractReferencedDocument"), "IssuerAssignedID")
                is { } contract ? new() { Id = contract } : null,
            AdditionalDocumentReferences = agreement.Elements(Ram + "AdditionalReferencedDocument").Select(Document).ToList(),
            InvoicePeriod = Period(settlement),
            PaymentInstructions = payments,
            PaymentTerms = Optional(terms, "Description") is { } note ? new() { Note = note } : null,
            DueDate = Date(terms, "DueDateDateTime"),
            InvoiceLines = transaction.Elements(Ram + "IncludedSupplyChainTradeLineItem").Select(Line).ToList(),
            AllowanceCharges = settlement.Elements(Ram + "SpecifiedTradeAllowanceCharge").Select(Adjustment).ToList(),
            TaxTotals = [new()
            {
                TaxAmount = Money(totals, "TaxTotalAmount"),
                TaxSubTotal = settlement.Elements(Ram + "ApplicableTradeTax").Select(t => new XmlTaxSubTotal
                {
                    TaxableAmount = Money(t, "BasisAmount"), TaxAmount = Money(t, "CalculatedAmount"), TaxCategory = Tax(t)
                }).ToList()
            }],
            LegalMonetaryTotal = new()
            {
                LineExtensionAmount = Money(totals, "LineTotalAmount"),
                ChargeTotalAmount = OptionalMoney(totals, "ChargeTotalAmount"),
                SumOfAllowancesOnDocumentLevel = OptionalMoney(totals, "AllowanceTotalAmount"),
                TaxExclusiveAmount = Money(totals, "TaxBasisTotalAmount"),
                TaxInclusiveAmount = Money(totals, "GrandTotalAmount"),
                PayableRoundingAmount = OptionalMoney(totals, "RoundingAmount"),
                PrepaidAmount = OptionalMoney(totals, "TotalPrepaidAmount"),
                PayableAmount = Money(totals, "DuePayableAmount")
            }
        };
    }

    private XmlParty Party(XElement party)
    {
        var org = party.Element(Ram + "SpecifiedLegalOrganization");
        var endpoint = party.Element(Ram + "URIUniversalCommunication")?.Element(Ram + "URIID");
        return new()
        {
            Identifiers = Identifiers(party),
            PartyName = new() { Name = Optional(org, "TradingBusinessName") ?? "" },
            PartyLegalEntity = new()
            {
                RegistrationName = Text(party, "Name"), CompanyIdentifier = IdentifierOf(org, "ID"),
                CompanyLegalForm = Optional(party, "Description")
            },
            Contact = party.Element(Ram + "DefinedTradeContact") is { } contact ? new()
            {
                Name = Optional(contact, "PersonName"),
                Email = Optional(contact.Element(Ram + "EmailURIUniversalCommunication"), "URIID"),
                Telephone = Optional(contact.Element(Ram + "TelephoneUniversalCommunication"), "CompleteNumber")
            } : null,
            EndpointId = endpoint == null ? new() : new() { Content = Value(endpoint), SchemeId = (string?)endpoint.Attribute("schemeID") },
            PostalAddress = Address(Required(party, Ram + "PostalTradeAddress")),
            PartyTaxSchemes = party.Elements(Ram + "SpecifiedTaxRegistration").Select(Registration).ToList()
        };
    }

    private List<XmlPartyIdentificationType> Identifiers(XElement party) =>
        party.Elements().Where(e => e.Name == Ram + "ID" || e.Name == Ram + "GlobalID")
            .Select(e => new XmlPartyIdentificationType { Id = Identifier(e) }).ToList();

    private XmlPartyTaxScheme Registration(XElement registration)
    {
        var id = Required(registration, Ram + "ID");
        var scheme = (string?)id.Attribute("schemeID") switch
        {
            "VA" => "VAT",
            "FC" => "FC",
            _ => throw new NotSupportedException("Unsupported tax registration scheme.")
        };
        return new() { CompanyId = Value(id), TaxScheme = new() { Id = new() { Content = scheme } } };
    }

    private XmlTaxRepresentativeParty Representative(XElement party) => new()
    {
        PartyName = new() { Name = Text(party, "Name") },
        PostalAddress = Address(Required(party, Ram + "PostalTradeAddress")),
        PartyTaxScheme = Registration(Required(party, Ram + "SpecifiedTaxRegistration"))
    };

    private XmlPayeeParty Payee(XElement party) => new()
    {
        Identifiers = Identifiers(party), PartyName = new() { Name = Text(party, "Name") },
        PartyLegalEntity = IdentifierOf(party.Element(Ram + "SpecifiedLegalOrganization"), "ID") is { } id
            ? new() { CompanyIdentifier = id } : null
    };

    private XmlPostalAddress Address(XElement address) => new()
    {
        PostCode = Optional(address, "PostcodeCode"), StreetName = Optional(address, "LineOne"),
        AdditionalStreetName = Optional(address, "LineTwo"), BlockName = Optional(address, "LineThree"),
        City = Optional(address, "CityName"), CountrySubentity = Optional(address, "CountrySubDivisionName"),
        Country = new() { IdentificationCode = Text(address, "CountryID") }
    };

    private XmlDelivery? Delivery(XElement delivery)
    {
        var ship = delivery.Element(Ram + "ShipToTradeParty");
        var date = Date(delivery.Element(Ram + "ActualDeliverySupplyChainEvent"), "OccurrenceDateTime");
        if (ship == null && date == null) return null;
        var id = IdentifierOf(ship, "ID") ?? IdentifierOf(ship, "GlobalID");
        var address = ship?.Element(Ram + "PostalTradeAddress");
        return new()
        {
            ActualDeliveryDate = date,
            DeliveryParty = Optional(ship, "Name") is { } name ? new() { PartyName = new() { Name = name } } : null,
            DeliveryLocation = id == null && address == null ? null :
                new() { Id = id, Address = address == null ? null : Address(address) }
        };
    }

    private XmlAdditionalDocumentReference Document(XElement document)
    {
        var uri = Optional(document, "URIID");
        var binary = document.Element(Ram + "AttachmentBinaryObject");
        return new()
        {
            Id = IdentifierOf(document, "IssuerAssignedID") ?? throw new FormatException("Missing supporting document ID."),
            DocumentTypeCode = Text(document, "TypeCode") is "916" ? null :
                throw new NotSupportedException("Only supporting documents with type 916 are supported."),
            DocumentDescription = Optional(document, "Name"),
            Attachment = uri == null && binary == null ? null : new()
            {
                ExternalReference = uri == null ? null : new() { Uri = uri },
                EmbeddedDocumentBinaryObject = binary == null ? null : new()
                {
                    Content = Value(binary), FileName = (string?)binary.Attribute("filename") ?? "",
                    MimeCode = (string?)binary.Attribute("mimeCode") ?? ""
                }
            }
        };
    }

    private XmlPaymentMeans Payment(XElement payment, string? reference)
    {
        var account = payment.Element(Ram + "PayeePartyCreditorFinancialAccount");
        var bank = payment.Element(Ram + "PayeeSpecifiedCreditorFinancialInstitution");
        return new()
        {
            PaymentMeansTypeCode = Text(payment, "TypeCode"), PaymentMeansText = Optional(payment, "Information"),
            PaymentId = reference,
            PayeeFinancialAccount = account == null ? null : new()
            {
                Id = IdentifierOf(account, "IBANID") ?? throw new NotSupportedException("Only IBAN accounts are supported."),
                Name = Optional(account, "AccountName"),
                FinancialInstitutionBranch = IdentifierOf(bank, "BICID") is { } bic ? new() { Id = bic } : null
            }
        };
    }
}
