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
        return MapValidated(document, validation);
    }

    internal static ZugferdReadResult MapValidated(XmlDocument? document, InvoiceValidationResult validation)
    {
        if (document is null) return new(null, validation, []);
        try
        {
            using var reader = new XmlNodeReader(document);
            var root = XElement.Load(reader);
            var mapper = new CiiReader();
            var invoice = mapper.Map(root);
            var extended = CiiNames.Profile(document.DocumentElement) == Extended;
            var diagnostics = mapper.Unmapped(root).Concat(ZugferdXmlWriter.CheckConversion(invoice, extended)).ToArray();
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
    private readonly List<ZugferdDiagnostic> conflicts = [];
    private readonly HashSet<XElement> consumed = [];
    private readonly HashSet<XAttribute> consumedAttributes = [];

    private string? Attribute(XElement element, string name)
    {
        if (element.Attribute(name) is not { } attribute) return null;
        consumedAttributes.Add(attribute);
        return attribute.Value;
    }

    private string currency = string.Empty;

    internal IEnumerable<ZugferdDiagnostic> Unmapped(XElement root)
    {
        static string Path(XElement element) => string.Join("/", element.AncestorsAndSelf().Reverse().Select(a => a.Name.LocalName));
        foreach (var issue in conflicts) yield return issue;
        foreach (var e in root.Descendants())
        {
            if (!e.HasElements && !consumed.Contains(e) && (e.Name != Ram + "ApplicableHeaderTradeDelivery" || e.Value.Length > 0))
                yield return new(Path(e), "This field or additional occurrence cannot be represented in the supported invoice model.");
            foreach (var a in e.Attributes().Where(a => !a.IsNamespaceDeclaration && !consumedAttributes.Contains(a)))
                yield return new(Path(e) + "/@" + a.Name.LocalName, "Unmapped attribute.");
        }
    }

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
        var projectName = Optional(project, "Name");
        var delivery = Required(transaction, Ram + "ApplicableHeaderTradeDelivery");
        var documents = agreement.Elements(Ram + "AdditionalReferencedDocument").ToList();
        var tender = documents.FirstOrDefault(e => (string?)e.Element(Ram + "TypeCode") == "50");
        if (tender != null) _ = Text(tender, "TypeCode");
        var seller = Party(Required(agreement, Ram + "SellerTradeParty"));
        var payee = settlement.Element(Ram + "PayeeTradeParty") is { } party ? Payee(party) : null;
        if (Optional(settlement, "CreditorReferenceID") is { } creditor)
            (payee?.Identifiers ?? seller.Identifiers).Add(new() { Id = new() { Content = creditor, SchemeIdentifier = "SEPA" } });
        var mandate = IdentifierOf(terms, "DirectDebitMandateID");
        var reference = Optional(settlement, "PaymentReference");
        var payments = settlement.Elements(Ram + "SpecifiedTradeSettlementPaymentMeans")
            .Select(p => Payment(p, reference, mandate)).ToList();
        if (payments.Count == 0 && reference != null)
            conflicts.Add(new("BT-83", "PaymentReference without payment instructions cannot be mapped."));

        if (mandate != null && payments.Count(p => p.PaymentMandate != null) != 1)
            conflicts.Add(new("BT-89", "BT-89 requires one direct debit instruction."));

        var taxes = settlement.Elements(Ram + "ApplicableTradeTax").ToList();
        var dates = taxes.Select(t => Date(t, "TaxPointDate")?.Value).OfType<DateOnly>().Distinct().ToList();
        var codes = taxes.Select(t => Optional(t, "DueDateTypeCode")).OfType<string>().Distinct().ToList();
        if (dates.Count > 1 || codes.Count > 1)
            conflicts.Add(new(dates.Count > 1 ? "BT-7" : "BT-8",
                $"Conflicting tax points across VAT groups ({string.Join(", ", dates)} {string.Join(", ", codes)})."));
        var period = Period(settlement);
        if (codes.Count > 0)
        {
            period ??= new();
            period.DescriptionCode = codes[0] switch
            {
                "5" => "3", "29" => "35", "72" => "432",
                _ => throw new NotSupportedException("Unknown BT-8 date code.")
            };
        }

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
            SellerParty = new() { Party = seller },
            BuyerParty = new() { Party = Party(Required(agreement, Ram + "BuyerTradeParty")) },
            PayeeParty = payee,
            TaxRepresentativeParty = agreement.Element(Ram + "SellerTaxRepresentativeTradeParty") is { } rep ? Representative(rep) : null,
            Delivery = Delivery(delivery),
            DespatchDocumentReference = Reference(delivery.Element(Ram + "DespatchAdviceReferencedDocument")),
            ReceiptDocumentReference = Reference(delivery.Element(Ram + "ReceivingAdviceReferencedDocument")),
            OriginatorDocumentReference = Reference(tender),
            AdvancePayments = settlement.Elements(Ram + "SpecifiedAdvancePayment").Select(a => new XmlAdvancePayment
            {
                PaidAmount = Money(a, "PaidAmount"),
                ReceivedDate = Date(a, "FormattedReceivedDateTime"),
                Taxes = a.Elements(Ram + "IncludedTradeTax").Select(t => new XmlAdvanceTax
                {
                    Amount = Money(t, "CalculatedAmount"), Category = Tax(t)
                }).ToList(),
                Invoice = a.Element(Ram + "InvoiceSpecifiedReferencedDocument") is { } d ? InvoiceReference(d) : null
            }).ToList(),
            BillingReferences = settlement.Elements(Ram + "InvoiceReferencedDocument").Select(d => new XmlBillingReference
            {
                InvoiceDocumentReference = InvoiceReference(d)
            }).ToList(),
            OrderReference = purchase == null && sales == null ? null : new() { Id = purchase ?? new(), SalesOrderId = sales },
            ProjectReference = string.IsNullOrWhiteSpace(projectId?.Content) && string.IsNullOrWhiteSpace(projectName)
                ? null : new() { Id = projectId ?? new(), ProjectName = projectName },
            ContractDocumentReference = IdentifierOf(agreement.Element(Ram + "ContractReferencedDocument"), "IssuerAssignedID")
                is { } contract ? new() { Id = contract } : null,
            AdditionalDocumentReferences = documents.Where(d => d != tender).Select(Document).ToList(),
            InvoicePeriod = period,
            TaxPointDate = dates.Count == 0 ? null : new() { Value = dates[0] },
            TaxCurrencyCode = Optional(settlement, "TaxCurrencyCode"),
            PaymentInstructions = payments,
            PaymentTerms = Optional(terms, "Description") is { } note ? new() { Note = note } : null,
            DueDate = Date(terms, "DueDateDateTime"),
            InvoiceLines = transaction.Elements(Ram + "IncludedSupplyChainTradeLineItem").Select(Line).ToList(),
            AllowanceCharges = settlement.Elements(Ram + "SpecifiedTradeAllowanceCharge").Select(Adjustment).ToList(),
            TaxTotals = totals.Elements(Ram + "TaxTotalAmount").Select(amount =>
            {
                var code = Attribute(amount, "currencyID") ?? currency;
                return new XmlVatBreakdown
                {
                    TaxAmount = new() { CurrencyID = code, Value = DecimalValue(amount) },
                    TaxSubTotal = code != currency ? [] : taxes.Select(t => new XmlTaxSubTotal
                    {
                        TaxableAmount = Money(t, "BasisAmount"), TaxAmount = Money(t, "CalculatedAmount"), TaxCategory = Tax(t)
                    }).ToList()
                };
            }).ToList(),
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
            EndpointId = endpoint == null ? new() : new() { Content = Value(endpoint), SchemeId = Attribute(endpoint, "schemeID") },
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
        var scheme = Attribute(id, "schemeID") switch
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

    private XmlInvoiceDocumentReference InvoiceReference(XElement document) => new()
    {
        Id = IdentifierOf(document, "IssuerAssignedID") ?? throw new FormatException("Missing invoice reference ID."),
        IssueDate = Date(document, "FormattedIssueDateTime")
    };

    private XmlReference? Reference(XElement? document) =>
        IdentifierOf(document, "IssuerAssignedID") is { } id ? new() { Id = id } : null;

    private XmlAdditionalDocumentReference Document(XElement document)
    {
        if (Text(document, "TypeCode") == "130")
        {
            var id = IdentifierOf(document, "IssuerAssignedID") ?? throw new FormatException("Missing object identifier.");
            if (id.SchemeIdentifier != null) throw new NotSupportedException("Use ReferenceTypeCode for object schemes.");
            id.SchemeIdentifier = Optional(document, "ReferenceTypeCode");
            return new() { Id = id, DocumentTypeCode = "130" };
        }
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
                    Content = Value(binary), FileName = Attribute(binary, "filename") ?? "",
                    MimeCode = Attribute(binary, "mimeCode") ?? ""
                }
            }
        };
    }

    private XmlPaymentMeans Payment(XElement payment, string? reference, Identifier? mandate)
    {
        var account = payment.Element(Ram + "PayeePartyCreditorFinancialAccount");
        var debtor = payment.Element(Ram + "PayerPartyDebtorFinancialAccount");
        var card = payment.Element(Ram + "ApplicableTradeSettlementFinancialCard");
        var code = Text(payment, "TypeCode");
        var bank = payment.Element(Ram + "PayeeSpecifiedCreditorFinancialInstitution");
        return new()
        {
            PaymentMeansTypeCode = code, PaymentMeansText = Optional(payment, "Information"),
            PaymentId = reference,
            PaymentCardInformation = card == null ? null : new()
            {
                Number = Text(card, "ID"), Name = Optional(card, "CardholderName"), NetworkId = "mapped-from-cii"
            },
            PaymentMandate = code is not ("49" or "59") ? null : new()
            {
                Id = mandate ?? new(),
                PayerFinancialAccount = new() { Id = IdentifierOf(debtor, "IBANID") ?? new() }
            },
            PayeeFinancialAccount = account == null ? null : new()
            {
                IsProprietary = account.Element(Ram + "ProprietaryID") != null,
                Id = IdentifierOf(account, "IBANID") ?? IdentifierOf(account, "ProprietaryID")
                    ?? throw new NotSupportedException("Missing creditor account ID."),
                Name = Optional(account, "AccountName"),
                FinancialInstitutionBranch = IdentifierOf(bank, "BICID") is { } bic ? new() { Id = bic } : null
            }
        };
    }
}
