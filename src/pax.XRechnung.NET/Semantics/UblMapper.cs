using pax.XRechnung.NET.Semantics;
using pax.XRechnung.NET.XmlModels;
using Amount = pax.XRechnung.NET.Semantics.Amount;
using Code = pax.XRechnung.NET.Semantics.Code;
using Identifier = pax.XRechnung.NET.Semantics.Identifier;
using Quantity = pax.XRechnung.NET.Semantics.Quantity;

namespace pax.XRechnung.NET;

internal static class UblMapper
{
    internal static XmlInvoice ToLegacy(InvoiceModel model)
    {
        var result = ToDocument<XmlInvoice>(model);
        result.AdvancePayments = model.AdvancePayments.Select(ToXml).ToList();
        return result;
    }

    internal static InvoiceModel FromXml(UblInvoiceXml source) => new()
    {
        BusinessProcessId = source.ProfileId,
        Id = FromXml(source.Id),
        IssueDate = source.IssueDate.Value,
        DueDate = source.DueDate?.Value,
        InvoiceTypeCode = source.InvoiceTypeCode,
        Notes = source.Notes.ToInvoiceValues(),
        TaxPointDate = source.TaxPointDate?.Value,
        CurrencyCode = source.DocumentCurrencyCode,
        TaxCurrencyCode = source.TaxCurrencyCode,
        BuyerAccountingReference = source.BuyerAccountingReference,
        BuyerReferences = string.IsNullOrEmpty(source.BuyerReference) ? [] : [new(source.BuyerReference)],
        InvoicePeriod = source.InvoicePeriod == null ? null : FromXml(source.InvoicePeriod),
        OrderReference = source.OrderReference == null ? null : FromXml(source.OrderReference),
        BillingReferences = source.BillingReferences.Select(FromXml).ToInvoiceValues(),
        DespatchDocumentReference = source.DespatchDocumentReference == null ? null : FromXml(source.DespatchDocumentReference),
        ReceiptDocumentReference = source.ReceiptDocumentReference == null ? null : FromXml(source.ReceiptDocumentReference),
        OriginatorDocumentReference = source.OriginatorDocumentReference == null ? null : FromXml(source.OriginatorDocumentReference),
        ContractDocumentReference = source.ContractDocumentReference == null ? null : FromXml(source.ContractDocumentReference),
        Documents = source.AdditionalDocumentReferences.Select(FromXml).ToInvoiceValues(),
        ProjectReference = source.ProjectReference == null ? null : FromXml(source.ProjectReference),
        AdvancePayments = source is XmlInvoice legacy ? legacy.AdvancePayments.Select(FromXml).ToInvoiceValues() : [],
        Seller = FromXml(source.SellerParty.Party),
        Buyer = FromXml(source.BuyerParty.Party),
        PayeeParty = source.PayeeParty == null ? null : FromXml(source.PayeeParty),
        TaxRepresentativeParty = source.TaxRepresentativeParty == null ? null : FromXml(source.TaxRepresentativeParty),
        Delivery = source.Delivery == null ? null : FromXml(source.Delivery),
        Payments = source.PaymentInstructions.Select(FromXml).ToInvoiceValues(),
        PaymentTerms = source.PaymentTerms == null ? null : FromXml(source.PaymentTerms),
        Adjustments = source.AllowanceCharges.Select(FromXml).ToInvoiceValues(),
        TaxTotals = source.TaxTotals.Select(FromXml).ToInvoiceValues(),
        Totals = FromXml(source.LegalMonetaryTotal),
        Lines = source.InvoiceLines.Select(FromXml).ToInvoiceValues(),
    };

    internal static T ToDocument<T>(InvoiceModel model) where T : UblInvoiceXml, new() => new()
    {
        ProfileId = model.BusinessProcessId,
        Id = ToXml(model.Id),
        IssueDate = new() { Value = model.IssueDate },
        DueDate = model.DueDate is { } dueDate ? new() { Value = dueDate } : null,
        InvoiceTypeCode = model.InvoiceTypeCode,
        Notes = model.Notes.ToList(),
        TaxPointDate = model.TaxPointDate is { } taxPointDate ? new() { Value = taxPointDate } : null,
        DocumentCurrencyCode = model.CurrencyCode,
        TaxCurrencyCode = model.TaxCurrencyCode,
        BuyerAccountingReference = model.BuyerAccountingReference,
        BuyerReference = model.BuyerReferences.Count == 0 ? string.Empty : model.BuyerReferences[0].Value,
        InvoicePeriod = model.InvoicePeriod == null ? null : ToXml(model.InvoicePeriod),
        OrderReference = model.OrderReference == null ? null : ToXml(model.OrderReference),
        BillingReferences = model.BillingReferences.Select(ToXml).ToList(),
        DespatchDocumentReference = model.DespatchDocumentReference == null ? null : ToXml(model.DespatchDocumentReference),
        ReceiptDocumentReference = model.ReceiptDocumentReference == null ? null : ToXml(model.ReceiptDocumentReference),
        OriginatorDocumentReference = model.OriginatorDocumentReference == null ? null : ToXml(model.OriginatorDocumentReference),
        ContractDocumentReference = model.ContractDocumentReference == null ? null : ToXml(model.ContractDocumentReference),
        AdditionalDocumentReferences = model.Documents.Select(ToXml).ToList(),
        ProjectReference = model.ProjectReference == null ? null : ToXml(model.ProjectReference),
        SellerParty = new() { Party = ToXml(model.Seller) },
        BuyerParty = new() { Party = ToXml(model.Buyer) },
        PayeeParty = model.PayeeParty == null ? null : ToXml(model.PayeeParty),
        TaxRepresentativeParty = model.TaxRepresentativeParty == null ? null : ToXml(model.TaxRepresentativeParty),
        Delivery = model.Delivery == null ? null : ToXml(model.Delivery),
        PaymentInstructions = model.Payments.Select(ToXml).ToList(),
        PaymentTerms = model.PaymentTerms == null ? null : ToXml(model.PaymentTerms),
        AllowanceCharges = model.Adjustments.Select(ToXml).ToList(),
        TaxTotals = model.TaxTotals.Select(ToXml).ToList(),
        LegalMonetaryTotal = ToXml(model.Totals),
        InvoiceLines = model.Lines.Select(ToXml).ToList(),
    };

    private static Amount FromXml(XmlModels.Amount source) => new()
    {
        Value = source.Value,
        CurrencyCode = source.CurrencyID,
    };

    private static XmlModels.Amount ToXml(Amount model) => new()
    {
        Value = model.Value,
        CurrencyID = model.CurrencyCode,
    };

    private static Attachment FromXml(BinaryObject source) => new()
    {
        EmbeddedFile = source.EmbeddedDocumentBinaryObject == null ? null : FromXml(source.EmbeddedDocumentBinaryObject),
        ExternalReference = source.ExternalReference == null ? null : FromXml(source.ExternalReference),
    };

    private static BinaryObject ToXml(Attachment model) => new()
    {
        EmbeddedDocumentBinaryObject = model.EmbeddedFile == null ? null : ToXml(model.EmbeddedFile),
        ExternalReference = model.ExternalReference == null ? null : ToXml(model.ExternalReference),
    };

    private static Code FromXml(XmlModels.Code source) => new()
    {
        Content = source.Content,
    };

    private static XmlModels.Code ToXml(Code model) => new()
    {
        Content = model.Content,
    };

    private static EmbeddedFile FromXml(EmbeddedDocumentBinaryObject source) => new()
    {
        MimeCode = source.MimeCode,
        FileName = source.FileName,
        Content = source.Content,
    };

    private static EmbeddedDocumentBinaryObject ToXml(EmbeddedFile model) => new()
    {
        MimeCode = model.MimeCode,
        FileName = model.FileName,
        Content = model.Content,
    };

    private static Identifier FromXml(XmlModels.Identifier source) => new()
    {
        Content = source.Content,
        SchemeIdentifier = source.SchemeIdentifier,
    };

    private static XmlModels.Identifier ToXml(Identifier model) => new()
    {
        Content = model.Content,
        SchemeIdentifier = model.SchemeIdentifier,
    };

    private static Quantity FromXml(XmlModels.Quantity source) => new()
    {
        Value = source.Value,
        UnitCode = source.UnitCode,
    };

    private static XmlModels.Quantity ToXml(Quantity model) => new()
    {
        Value = model.Value,
        UnitCode = model.UnitCode,
    };

    private static DocumentReference FromXml(XmlAdditionalDocumentReference source) => new()
    {
        Id = FromXml(source.Id),
        DocumentTypeCode = source.DocumentTypeCode,
        DocumentDescription = source.DocumentDescription,
        Attachment = source.Attachment == null ? null : FromXml(source.Attachment),
    };

    private static XmlAdditionalDocumentReference ToXml(DocumentReference model) => new()
    {
        Id = ToXml(model.Id),
        DocumentTypeCode = model.DocumentTypeCode,
        DocumentDescription = model.DocumentDescription,
        Attachment = model.Attachment == null ? null : ToXml(model.Attachment),
    };

    private static AdvancePayment FromXml(XmlAdvancePayment source) => new()
    {
        PaidAmount = FromXml(source.PaidAmount),
        ReceivedDate = source.ReceivedDate?.Value,
        Taxes = source.Taxes.Select(FromXml).ToInvoiceValues(),
        Invoice = source.Invoice == null ? null : FromXml(source.Invoice),
    };

    private static XmlAdvancePayment ToXml(AdvancePayment model) => new()
    {
        PaidAmount = ToXml(model.PaidAmount),
        ReceivedDate = model.ReceivedDate is { } receivedDate ? new() { Value = receivedDate } : null,
        Taxes = model.Taxes.Select(ToXml).ToList(),
        Invoice = model.Invoice == null ? null : ToXml(model.Invoice),
    };

    private static AdvanceTax FromXml(XmlAdvanceTax source) => new()
    {
        Amount = FromXml(source.Amount),
        Category = FromXml(source.Category),
    };

    private static XmlAdvanceTax ToXml(AdvanceTax model) => new()
    {
        Amount = ToXml(model.Amount),
        Category = ToXml(model.Category),
    };

    private static Adjustment FromXml(XmlAllowanceCharge source) => new()
    {
        ChargeIndicator = source.ChargeIndicator,
        AllowanceReasonCode = source.AllowanceReasonCode,
        AllowanceReason = source.AllowanceReason,
        AllowancePercentage = source.AllowancePercentage,
        AllowanceAmount = FromXml(source.AllowanceAmount),
        AllowanceBaseAmount = source.AllowanceBaseAmount == null ? null : FromXml(source.AllowanceBaseAmount),
        TaxCategory = source.TaxCategory == null ? null : FromXml(source.TaxCategory),
    };

    private static XmlAllowanceCharge ToXml(Adjustment model) => new()
    {
        ChargeIndicator = model.ChargeIndicator,
        AllowanceReasonCode = model.AllowanceReasonCode,
        AllowanceReason = model.AllowanceReason,
        AllowancePercentage = model.AllowancePercentage,
        AllowanceAmount = ToXml(model.AllowanceAmount),
        AllowanceBaseAmount = model.AllowanceBaseAmount == null ? null : ToXml(model.AllowanceBaseAmount),
        TaxCategory = model.TaxCategory == null ? null : ToXml(model.TaxCategory),
    };

    private static BillingReference FromXml(XmlBillingReference source) => new()
    {
        InvoiceDocumentReference = FromXml(source.InvoiceDocumentReference),
    };

    private static XmlBillingReference ToXml(BillingReference model) => new()
    {
        InvoiceDocumentReference = ToXml(model.InvoiceDocumentReference),
    };

    private static CardAccount FromXml(XmlCardAccount source) => new()
    {
        Number = source.Number,
        NetworkId = source.NetworkId,
        Name = source.Name,
    };

    private static XmlCardAccount ToXml(CardAccount model) => new()
    {
        Number = model.Number,
        NetworkId = model.NetworkId,
        Name = model.Name,
    };

    private static CommodityClassification FromXml(XmlCommodityClassification source) => new()
    {
        ItemClassificationCode = FromXml(source.ItemClassificationCode),
    };

    private static XmlCommodityClassification ToXml(CommodityClassification model) => new()
    {
        ItemClassificationCode = ToXml(model.ItemClassificationCode),
    };

    private static Contact FromXml(XmlContact source) => new()
    {
        Id = source.Id == null ? null : FromXml(source.Id),
        Name = source.Name,
        Telephone = source.Telephone,
        Email = source.Email,
    };

    private static XmlContact ToXml(Contact model) => new()
    {
        Id = model.Id == null ? null : ToXml(model.Id),
        Name = model.Name,
        Telephone = model.Telephone,
        Email = model.Email,
    };

    private static Country FromXml(XmlCountry source) => new()
    {
        IdentificationCode = source.IdentificationCode,
        Name = source.Name,
    };

    private static XmlCountry ToXml(Country model) => new()
    {
        IdentificationCode = model.IdentificationCode,
        Name = model.Name,
    };

    private static Delivery FromXml(XmlDelivery source) => new()
    {
        ActualDeliveryDate = source.ActualDeliveryDate?.Value,
        DeliveryLocation = source.DeliveryLocation == null ? null : FromXml(source.DeliveryLocation),
        DeliveryParty = source.DeliveryParty == null ? null : FromXml(source.DeliveryParty),
    };

    private static XmlDelivery ToXml(Delivery model) => new()
    {
        ActualDeliveryDate = model.ActualDeliveryDate is { } actualDeliveryDate ? new() { Value = actualDeliveryDate } : null,
        DeliveryLocation = model.DeliveryLocation == null ? null : ToXml(model.DeliveryLocation),
        DeliveryParty = model.DeliveryParty == null ? null : ToXml(model.DeliveryParty),
    };

    private static DeliveryLocation FromXml(XmlDeliveryLocation source) => new()
    {
        Id = source.Id == null ? null : FromXml(source.Id),
        Address = source.Address == null ? null : FromXml(source.Address),
    };

    private static XmlDeliveryLocation ToXml(DeliveryLocation model) => new()
    {
        Id = model.Id == null ? null : ToXml(model.Id),
        Address = model.Address == null ? null : ToXml(model.Address),
    };

    private static DeliveryParty FromXml(XmlDeliveryParty source) => new()
    {
        PartyName = FromXml(source.PartyName),
    };

    private static XmlDeliveryParty ToXml(DeliveryParty model) => new()
    {
        PartyName = ToXml(model.PartyName),
    };

    private static ElectronicAddress FromXml(XmlEndpointId source) => new()
    {
        Content = source.Content,
        SchemeId = source.SchemeId,
    };

    private static XmlEndpointId ToXml(ElectronicAddress model) => new()
    {
        Content = model.Content,
        SchemeId = model.SchemeId,
    };

    private static ExternalReference FromXml(XmlExternalReference source) => new()
    {
        Location = source.Uri,
        DocumentHash = source.DocumentHash,
        HashAlgorithmMethod = source.HashAlgorithmMethod,
        ExpiryDate = source.ExpiryDate?.Value,
        ExpiryTime = source.ExpiryTime?.Value,
        MimeCode = source.MimeCode,
        FormatCode = source.FormatCode,
        EncodingCode = source.EncodingCode,
        CharacterSetCode = source.CharacterSetCode,
        FileName = source.FileName,
        Description = source.Description?.ToInvoiceValues(),
    };

    private static XmlExternalReference ToXml(ExternalReference model) => new()
    {
        Uri = model.Location,
        DocumentHash = model.DocumentHash,
        HashAlgorithmMethod = model.HashAlgorithmMethod,
        ExpiryDate = model.ExpiryDate is { } expiryDate ? new() { Value = expiryDate } : null,
        ExpiryTime = model.ExpiryTime is { } expiryTime ? new() { Value = expiryTime } : null,
        MimeCode = model.MimeCode,
        FormatCode = model.FormatCode,
        EncodingCode = model.EncodingCode,
        CharacterSetCode = model.CharacterSetCode,
        FileName = model.FileName,
        Description = model.Description?.ToList(),
    };

    private static FinancialAccount FromXml(XmlFinancialAccount source) => new()
    {
        IsProprietary = source.IsProprietary,
        Id = FromXml(source.Id),
        Name = source.Name,
        PaymentNotes = source.PaymentNotes.ToInvoiceValues(),
        FinancialInstitutionBranch = source.FinancialInstitutionBranch == null ? null : FromXml(source.FinancialInstitutionBranch),
    };

    private static XmlFinancialAccount ToXml(FinancialAccount model) => new()
    {
        IsProprietary = model.IsProprietary,
        Id = ToXml(model.Id),
        Name = model.Name,
        PaymentNotes = model.PaymentNotes.ToList(),
        FinancialInstitutionBranch = model.FinancialInstitutionBranch == null ? null : ToXml(model.FinancialInstitutionBranch),
    };

    private static Bank FromXml(XmlFinancialInstitutionBranch source) => new()
    {
        Id = FromXml(source.Id),
        Name = source.Name,
    };

    private static XmlFinancialInstitutionBranch ToXml(Bank model) => new()
    {
        Id = ToXml(model.Id),
        Name = model.Name,
    };

    private static InvoiceDocumentReference FromXml(XmlInvoiceDocumentReference source) => new()
    {
        Id = FromXml(source.Id),
        IssueDate = source.IssueDate?.Value,
    };

    private static XmlInvoiceDocumentReference ToXml(InvoiceDocumentReference model) => new()
    {
        Id = ToXml(model.Id),
        IssueDate = model.IssueDate is { } issueDate ? new() { Value = issueDate } : null,
    };

    private static InvoiceLine FromXml(XmlInvoiceLine source) => new()
    {
        Id = FromXml(source.Id),
        Note = source.Note,
        InvoicedQuantity = FromXml(source.InvoicedQuantity),
        LineExtensionAmount = FromXml(source.LineExtensionAmount),
        BuyerAccountingReference = source.BuyerAccountingReference,
        InvoicePeriod = source.InvoicePeriod == null ? null : FromXml(source.InvoicePeriod),
        OrderLineReference = source.OrderLineReference == null ? null : FromXml(source.OrderLineReference),
        DocumentReference = source.DocumentReference == null ? null : FromXml(source.DocumentReference),
        Allowances = source.Allowances.Select(FromXml).ToInvoiceValues(),
        TaxTotal = source.TaxTotal == null ? null : FromXml(source.TaxTotal),
        Item = FromXml(source.Item),
        PriceDetails = FromXml(source.PriceDetails),
        Lines = source.InvoiceLines.Select(FromXml).ToInvoiceValues(),
    };

    private static XmlInvoiceLine ToXml(InvoiceLine model) => new()
    {
        Id = ToXml(model.Id),
        Note = model.Note,
        InvoicedQuantity = ToXml(model.InvoicedQuantity),
        LineExtensionAmount = ToXml(model.LineExtensionAmount),
        BuyerAccountingReference = model.BuyerAccountingReference,
        InvoicePeriod = model.InvoicePeriod == null ? null : ToXml(model.InvoicePeriod),
        OrderLineReference = model.OrderLineReference == null ? null : ToXml(model.OrderLineReference),
        DocumentReference = model.DocumentReference == null ? null : ToXml(model.DocumentReference),
        Allowances = model.Allowances.Select(ToXml).ToList(),
        TaxTotal = model.TaxTotal == null ? null : ToXml(model.TaxTotal),
        Item = ToXml(model.Item),
        PriceDetails = ToXml(model.PriceDetails),
        InvoiceLines = model.Lines.Select(ToXml).ToList(),
    };

    private static Item FromXml(XmlItem source) => new()
    {
        Description = source.Description,
        Name = source.Name,
        BuyersIdentifier = source.BuyersIdentifier == null ? null : FromXml(source.BuyersIdentifier),
        SellersIdentifier = source.SellersIdentifier == null ? null : FromXml(source.SellersIdentifier),
        StandardIdentifier = source.StandardIdentifier == null ? null : FromXml(source.StandardIdentifier),
        CatalogueItemIdentification = source.CatalogueItemIdentification == null ? null : FromXml(source.CatalogueItemIdentification),
        CountryOfOrigin = source.CountryOfOrigin == null ? null : FromXml(source.CountryOfOrigin),
        CommodityClassifications = source.CommodityClassifications.Select(FromXml).ToInvoiceValues(),
        ClassifiedTaxCategory = FromXml(source.ClassifiedTaxCategory),
        Attributes = source.Attributes.Select(FromXml).ToInvoiceValues(),
    };

    private static XmlItem ToXml(Item model) => new()
    {
        Description = model.Description,
        Name = model.Name,
        BuyersIdentifier = model.BuyersIdentifier == null ? null : ToXml(model.BuyersIdentifier),
        SellersIdentifier = model.SellersIdentifier == null ? null : ToXml(model.SellersIdentifier),
        StandardIdentifier = model.StandardIdentifier == null ? null : ToXml(model.StandardIdentifier),
        CatalogueItemIdentification = model.CatalogueItemIdentification == null ? null : ToXml(model.CatalogueItemIdentification),
        CountryOfOrigin = model.CountryOfOrigin == null ? null : ToXml(model.CountryOfOrigin),
        CommodityClassifications = model.CommodityClassifications.Select(ToXml).ToList(),
        ClassifiedTaxCategory = ToXml(model.ClassifiedTaxCategory),
        Attributes = model.Attributes.Select(ToXml).ToList(),
    };

    private static ProductProperty FromXml(XmlItemAttributes source) => new()
    {
        Name = source.Name,
        Value = source.Value,
    };

    private static XmlItemAttributes ToXml(ProductProperty model) => new()
    {
        Name = model.Name,
        Value = model.Value,
    };

    private static ItemClassificationCode FromXml(XmlItemClassificationCode source) => new()
    {
        Content = source.Content,
        ListId = source.ListId,
        ListVersionId = source.ListVersionId,
    };

    private static XmlItemClassificationCode ToXml(ItemClassificationCode model) => new()
    {
        Content = model.Content,
        ListId = model.ListId,
        ListVersionId = model.ListVersionId,
    };

    private static ItemIdentification FromXml(XmlItemIdentification source) => new()
    {
        Id = FromXml(source.Id),
        ExtendedId = source.ExtendedId == null ? null : FromXml(source.ExtendedId),
        BarcodeSymbologyId = source.BarcodeSymbologyId == null ? null : FromXml(source.BarcodeSymbologyId),
    };

    private static XmlItemIdentification ToXml(ItemIdentification model) => new()
    {
        Id = ToXml(model.Id),
        ExtendedId = model.ExtendedId == null ? null : ToXml(model.ExtendedId),
        BarcodeSymbologyId = model.BarcodeSymbologyId == null ? null : ToXml(model.BarcodeSymbologyId),
    };

    private static MonetaryTotals FromXml(XmlMonetaryTotal source) => new()
    {
        LineExtensionAmount = FromXml(source.LineExtensionAmount),
        TaxExclusiveAmount = FromXml(source.TaxExclusiveAmount),
        TaxInclusiveAmount = FromXml(source.TaxInclusiveAmount),
        SumOfAllowancesOnDocumentLevel = source.SumOfAllowancesOnDocumentLevel == null ? null : FromXml(source.SumOfAllowancesOnDocumentLevel),
        ChargeTotalAmount = source.ChargeTotalAmount == null ? null : FromXml(source.ChargeTotalAmount),
        PrepaidAmount = source.PrepaidAmount == null ? null : FromXml(source.PrepaidAmount),
        PayableRoundingAmount = source.PayableRoundingAmount == null ? null : FromXml(source.PayableRoundingAmount),
        PayableAmount = FromXml(source.PayableAmount),
    };

    private static XmlMonetaryTotal ToXml(MonetaryTotals model) => new()
    {
        LineExtensionAmount = ToXml(model.LineExtensionAmount),
        TaxExclusiveAmount = ToXml(model.TaxExclusiveAmount),
        TaxInclusiveAmount = ToXml(model.TaxInclusiveAmount),
        SumOfAllowancesOnDocumentLevel = model.SumOfAllowancesOnDocumentLevel == null ? null : ToXml(model.SumOfAllowancesOnDocumentLevel),
        ChargeTotalAmount = model.ChargeTotalAmount == null ? null : ToXml(model.ChargeTotalAmount),
        PrepaidAmount = model.PrepaidAmount == null ? null : ToXml(model.PrepaidAmount),
        PayableRoundingAmount = model.PayableRoundingAmount == null ? null : ToXml(model.PayableRoundingAmount),
        PayableAmount = ToXml(model.PayableAmount),
    };

    private static OrderLineReference FromXml(XmlOrderLineReference source) => new()
    {
        LineId = FromXml(source.LineId),
        Uuid = source.Uuid,
    };

    private static XmlOrderLineReference ToXml(OrderLineReference model) => new()
    {
        LineId = ToXml(model.LineId),
        Uuid = model.Uuid,
    };

    private static OrderReference FromXml(XmlOrderReference source) => new()
    {
        Id = FromXml(source.Id),
        SalesOrderId = source.SalesOrderId,
    };

    private static XmlOrderReference ToXml(OrderReference model) => new()
    {
        Id = ToXml(model.Id),
        SalesOrderId = model.SalesOrderId,
    };

    private static Party FromXml(XmlParty source) => new()
    {
        Website = source.Website,
        LogoReferenceId = source.LogoReferenceId,
        EndpointId = FromXml(source.EndpointId),
        Identifiers = source.Identifiers.Select(FromXml).ToInvoiceValues(),
        PartyName = FromXml(source.PartyName),
        PostalAddress = FromXml(source.PostalAddress),
        TaxRegistrations = source.PartyTaxSchemes.Select(FromXml).ToInvoiceValues(),
        LegalEntity = FromXml(source.PartyLegalEntity),
        Contact = source.Contact == null ? null : FromXml(source.Contact),
    };

    private static XmlParty ToXml(Party model) => new()
    {
        Website = model.Website,
        LogoReferenceId = model.LogoReferenceId,
        EndpointId = ToXml(model.EndpointId),
        Identifiers = model.Identifiers.Select(ToXml).ToList(),
        PartyName = ToXml(model.PartyName),
        PostalAddress = ToXml(model.PostalAddress),
        PartyTaxSchemes = model.TaxRegistrations.Select(ToXml).ToList(),
        PartyLegalEntity = ToXml(model.LegalEntity),
        Contact = model.Contact == null ? null : ToXml(model.Contact),
    };

    private static PartyIdentifier FromXml(XmlPartyIdentificationType source) => new()
    {
        Id = FromXml(source.Id),
    };

    private static XmlPartyIdentificationType ToXml(PartyIdentifier model) => new()
    {
        Id = ToXml(model.Id),
    };

    private static LegalEntity FromXml(XmlPartyLegalEntity source) => new()
    {
        RegistrationName = source.RegistrationName,
        CompanyIdentifier = source.CompanyIdentifier == null ? null : FromXml(source.CompanyIdentifier),
        CompanyLegalForm = source.CompanyLegalForm,
    };

    private static XmlPartyLegalEntity ToXml(LegalEntity model) => new()
    {
        RegistrationName = model.RegistrationName,
        CompanyIdentifier = model.CompanyIdentifier == null ? null : ToXml(model.CompanyIdentifier),
        CompanyLegalForm = model.CompanyLegalForm,
    };

    private static PartyName FromXml(XmlPartyName source) => new()
    {
        Name = source.Name,
    };

    private static XmlPartyName ToXml(PartyName model) => new()
    {
        Name = model.Name,
    };

    private static TaxRegistration FromXml(XmlPartyTaxScheme source) => new()
    {
        RegistrationName = source.RegistrationName,
        CompanyIdentifier = FromXml(source.CompanyIdentifier),
        TaxScheme = FromXml(source.TaxScheme),
    };

    private static XmlPartyTaxScheme ToXml(TaxRegistration model) => new()
    {
        RegistrationName = model.RegistrationName,
        CompanyIdentifier = ToXml(model.CompanyIdentifier),
        TaxScheme = ToXml(model.TaxScheme),
    };

    private static PayeeParty FromXml(XmlPayeeParty source) => new()
    {
        Identifiers = source.Identifiers.Select(FromXml).ToInvoiceValues(),
        PartyName = FromXml(source.PartyName),
        LegalEntity = source.PartyLegalEntity == null ? null : FromXml(source.PartyLegalEntity),
    };

    private static XmlPayeeParty ToXml(PayeeParty model) => new()
    {
        Identifiers = model.Identifiers.Select(ToXml).ToList(),
        PartyName = ToXml(model.PartyName),
        PartyLegalEntity = model.LegalEntity == null ? null : ToXml(model.LegalEntity),
    };

    private static PaymentMandate FromXml(XmlPaymentMandate source) => new()
    {
        Id = FromXml(source.Id),
        PayerFinancialAccount = FromXml(source.PayerFinancialAccount),
    };

    private static XmlPaymentMandate ToXml(PaymentMandate model) => new()
    {
        Id = ToXml(model.Id),
        PayerFinancialAccount = ToXml(model.PayerFinancialAccount),
    };

    private static PaymentInstruction FromXml(XmlPaymentMeans source) => new()
    {
        MeansCode = source.PaymentMeansTypeCode,
        MeansText = source.PaymentMeansText,
        Id = source.Id == null ? null : FromXml(source.Id),
        PaymentId = source.PaymentId,
        PaymentCardInformation = source.PaymentCardInformation == null ? null : FromXml(source.PaymentCardInformation),
        PayeeFinancialAccount = source.PayeeFinancialAccount == null ? null : FromXml(source.PayeeFinancialAccount),
        PaymentMandate = source.PaymentMandate == null ? null : FromXml(source.PaymentMandate),
    };

    private static XmlPaymentMeans ToXml(PaymentInstruction model) => new()
    {
        PaymentMeansTypeCode = model.MeansCode,
        PaymentMeansText = model.MeansText,
        Id = model.Id == null ? null : ToXml(model.Id),
        PaymentId = model.PaymentId,
        PaymentCardInformation = model.PaymentCardInformation == null ? null : ToXml(model.PaymentCardInformation),
        PayeeFinancialAccount = model.PayeeFinancialAccount == null ? null : ToXml(model.PayeeFinancialAccount),
        PaymentMandate = model.PaymentMandate == null ? null : ToXml(model.PaymentMandate),
    };

    private static PaymentTerms FromXml(XmlPaymentTerms source) => new()
    {
        Note = source.Note,
    };

    private static XmlPaymentTerms ToXml(PaymentTerms model) => new()
    {
        Note = model.Note,
    };

    private static Period FromXml(XmlPeriod source) => new()
    {
        StartDate = source.StartDate?.Value,
        StartTime = source.StartTime?.Value,
        EndDate = source.EndDate?.Value,
        EndTime = source.EndTime?.Value,
        DescriptionCode = source.DescriptionCode,
        Description = source.Description,
    };

    private static XmlPeriod ToXml(Period model) => new()
    {
        StartDate = model.StartDate is { } startDate ? new() { Value = startDate } : null,
        StartTime = model.StartTime is { } startTime ? new() { Value = startTime } : null,
        EndDate = model.EndDate is { } endDate ? new() { Value = endDate } : null,
        EndTime = model.EndTime is { } endTime ? new() { Value = endTime } : null,
        DescriptionCode = model.DescriptionCode,
        Description = model.Description,
    };

    private static Address FromXml(XmlPostalAddress source) => new()
    {
        StreetName = source.StreetName,
        AdditionalStreetName = source.AdditionalStreetName,
        City = source.City,
        PostCode = source.PostCode,
        CountrySubentity = source.CountrySubentity,
        ThirdLine = source.BlockName,
        Country = FromXml(source.Country),
    };

    private static XmlPostalAddress ToXml(Address model) => new()
    {
        StreetName = model.StreetName,
        AdditionalStreetName = model.AdditionalStreetName,
        City = model.City,
        PostCode = model.PostCode,
        CountrySubentity = model.CountrySubentity,
        BlockName = model.ThirdLine,
        Country = ToXml(model.Country),
    };

    private static Price FromXml(XmlPrice source) => new()
    {
        PriceAmount = FromXml(source.PriceAmount),
        PriceBaseQuantity = source.PriceBaseQuantity == null ? null : FromXml(source.PriceBaseQuantity),
        AllowanceCharge = source.AllowanceCharge == null ? null : FromXml(source.AllowanceCharge),
        GrossPrice = source.GrossPrice == null ? null : FromXml(source.GrossPrice),
    };

    private static XmlPrice ToXml(Price model) => new()
    {
        PriceAmount = ToXml(model.PriceAmount),
        PriceBaseQuantity = model.PriceBaseQuantity == null ? null : ToXml(model.PriceBaseQuantity),
        AllowanceCharge = model.AllowanceCharge == null ? null : ToXml(model.AllowanceCharge),
        GrossPrice = model.GrossPrice == null ? null : ToXml(model.GrossPrice),
    };

    private static DocumentId FromXml(XmlReference source) => new()
    {
        ProjectName = source.ProjectName,
        Id = FromXml(source.Id),
    };

    private static XmlReference ToXml(DocumentId model) => new()
    {
        ProjectName = model.ProjectName,
        Id = ToXml(model.Id),
    };

    private static TaxCategory FromXml(XmlTaxCategory source) => new()
    {
        Id = FromXml(source.Id),
        Percent = source.Percent,
        ExemptionReasonCode = source.ExemptionReasonCode == null ? null : FromXml(source.ExemptionReasonCode),
        ExemptionReason = source.ExemptionReason,
        TaxScheme = FromXml(source.TaxScheme),
    };

    private static XmlTaxCategory ToXml(TaxCategory model) => new()
    {
        Id = ToXml(model.Id),
        Percent = model.Percent,
        ExemptionReasonCode = model.ExemptionReasonCode == null ? null : ToXml(model.ExemptionReasonCode),
        ExemptionReason = model.ExemptionReason,
        TaxScheme = ToXml(model.TaxScheme),
    };

    private static TaxRepresentativeParty FromXml(XmlTaxRepresentativeParty source) => new()
    {
        PartyName = FromXml(source.PartyName),
        PostalAddress = FromXml(source.PostalAddress),
        PartyTaxScheme = FromXml(source.PartyTaxScheme),
    };

    private static XmlTaxRepresentativeParty ToXml(TaxRepresentativeParty model) => new()
    {
        PartyName = ToXml(model.PartyName),
        PostalAddress = ToXml(model.PostalAddress),
        PartyTaxScheme = ToXml(model.PartyTaxScheme),
    };

    private static TaxScheme FromXml(XmlTaxScheme source) => new()
    {
        Id = FromXml(source.Id),
    };

    private static XmlTaxScheme ToXml(TaxScheme model) => new()
    {
        Id = ToXml(model.Id),
    };

    private static VatSubtotal FromXml(XmlTaxSubTotal source) => new()
    {
        TaxableAmount = FromXml(source.TaxableAmount),
        TaxAmount = FromXml(source.TaxAmount),
        TaxCategory = FromXml(source.TaxCategory),
    };

    private static XmlTaxSubTotal ToXml(VatSubtotal model) => new()
    {
        TaxableAmount = ToXml(model.TaxableAmount),
        TaxAmount = ToXml(model.TaxAmount),
        TaxCategory = ToXml(model.TaxCategory),
    };

    private static LineTax FromXml(XmlTaxTotal source) => new()
    {
        TaxAmount = FromXml(source.TaxAmount),
        RoundingAmount = source.RoundingAmount == null ? null : FromXml(source.RoundingAmount),
    };

    private static XmlTaxTotal ToXml(LineTax model) => new()
    {
        TaxAmount = ToXml(model.TaxAmount),
        RoundingAmount = model.RoundingAmount == null ? null : ToXml(model.RoundingAmount),
    };

    private static VatBreakdown FromXml(XmlVatBreakdown source) => new()
    {
        TaxAmount = FromXml(source.TaxAmount),
        Subtotals = source.TaxSubTotal.Select(FromXml).ToInvoiceValues(),
    };

    private static XmlVatBreakdown ToXml(VatBreakdown model) => new()
    {
        TaxAmount = ToXml(model.TaxAmount),
        TaxSubTotal = model.Subtotals.Select(ToXml).ToList(),
    };
}
