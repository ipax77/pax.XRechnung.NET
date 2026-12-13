namespace pax.XRechnung.NET.Semantics;

#pragma warning disable CS1591

public sealed record Amount
{
    public decimal Value { get; init; }
    public string CurrencyCode { get; init; } = string.Empty;
}

public sealed record Attachment
{
    public EmbeddedFile? EmbeddedFile { get; init; }
    public ExternalReference? ExternalReference { get; init; }
}

public sealed record Code
{
    public string Content { get; init; } = string.Empty;
}

public sealed record EmbeddedFile
{
    public string MimeCode { get; init; } = string.Empty;
    public string FileName { get; init; } = string.Empty;
    public string Content { get; init; } = string.Empty;
}

public sealed record Identifier
{
    public string Content { get; init; } = string.Empty;
    public string? SchemeIdentifier { get; init; }
}

public sealed record Quantity
{
    public decimal Value { get; init; }
    public string? UnitCode { get; init; }
}

public sealed record DocumentReference
{
    public Identifier Id { get; init; } = new();
    public string? DocumentTypeCode { get; init; }
    public string? DocumentDescription { get; init; }
    public Attachment? Attachment { get; init; }
}

public sealed record AdvancePayment
{
    public Amount PaidAmount { get; init; } = new();
    public DateOnly? ReceivedDate { get; init; }
    public InvoiceValues<AdvanceTax> Taxes { get; init; } = [];
    public InvoiceDocumentReference? Invoice { get; init; }
}

public sealed record AdvanceTax
{
    public Amount Amount { get; init; } = new();
    public TaxCategory Category { get; init; } = new();
}

public sealed record Adjustment
{
    public bool ChargeIndicator { get; init; }
    public string? AllowanceReasonCode { get; init; }
    public string? AllowanceReason { get; init; }
    public decimal? AllowancePercentage { get; init; }
    public Amount AllowanceAmount { get; init; } = new();
    public Amount? AllowanceBaseAmount { get; init; }
    public TaxCategory? TaxCategory { get; init; }
}

public sealed record BillingReference
{
    public InvoiceDocumentReference InvoiceDocumentReference { get; init; } = new();
}

public sealed record CardAccount
{
    public string Number { get; init; } = string.Empty;
    public string NetworkId { get; init; } = string.Empty;
    public string? Name { get; init; }
}

public sealed record CommodityClassification
{
    public ItemClassificationCode ItemClassificationCode { get; init; } = new();
}

public sealed record Contact
{
    public Identifier? Id { get; init; }
    public string? Name { get; init; }
    public string? Telephone { get; init; }
    public string? Email { get; init; }
}

public sealed record Country
{
    public string IdentificationCode { get; init; } = string.Empty;
    public string? Name { get; init; }
}

public sealed record Delivery
{
    public DateOnly? ActualDeliveryDate { get; init; }
    public DeliveryLocation? DeliveryLocation { get; init; }
    public DeliveryParty? DeliveryParty { get; init; }
}

public sealed record DeliveryLocation
{
    public Identifier? Id { get; init; }
    public Address? Address { get; init; }
}

public sealed record DeliveryParty
{
    public PartyName PartyName { get; init; } = new();
}

public sealed record ElectronicAddress
{
    public string Content { get; init; } = string.Empty;
    public string? SchemeId { get; init; }
}

public sealed record ExternalReference
{
    public string? Location { get; init; }
    public string? DocumentHash { get; init; }
    public string? HashAlgorithmMethod { get; init; }
    public DateOnly? ExpiryDate { get; init; }
    public TimeOnly? ExpiryTime { get; init; }
    public string? MimeCode { get; init; }
    public string? FormatCode { get; init; }
    public string? EncodingCode { get; init; }
    public string? CharacterSetCode { get; init; }
    public string? FileName { get; init; }
    public InvoiceValues<string>? Description { get; init; }
}

public sealed record FinancialAccount
{
    public bool IsProprietary { get; init; }
    public Identifier Id { get; init; } = new();
    public string? Name { get; init; }
    public InvoiceValues<string> PaymentNotes { get; init; } = [];
    public Bank? FinancialInstitutionBranch { get; init; }
}

public sealed record Bank
{
    public Identifier Id { get; init; } = new();
    public string? Name { get; init; }
}

public sealed record InvoiceDocumentReference
{
    public Identifier Id { get; init; } = new();
    public DateOnly? IssueDate { get; init; }
}

public sealed record InvoiceLine
{
    public Identifier Id { get; init; } = new();
    public string? Note { get; init; }
    public Quantity InvoicedQuantity { get; init; } = new();
    public Amount LineExtensionAmount { get; init; } = new();
    public string? BuyerAccountingReference { get; init; }
    public Period? InvoicePeriod { get; init; }
    public OrderLineReference? OrderLineReference { get; init; }
    public DocumentReference? DocumentReference { get; init; }
    public InvoiceValues<Adjustment> Allowances { get; init; } = [];
    public LineTax? TaxTotal { get; init; }
    public Item Item { get; init; } = new();
    public Price PriceDetails { get; init; } = new();
    public InvoiceValues<InvoiceLine> Lines { get; init; } = [];
    public string? PurchaseOrderId { get; init; }
    public Delivery? Delivery { get; init; }
    public decimal? VatInclusiveUnitPrice { get; init; }
}

public sealed record Item
{
    public string? Description { get; init; }
    public string Name { get; init; } = string.Empty;
    public ItemIdentification? BuyersIdentifier { get; init; }
    public ItemIdentification? SellersIdentifier { get; init; }
    public ItemIdentification? StandardIdentifier { get; init; }
    public ItemIdentification? CatalogueItemIdentification { get; init; }
    public Country? CountryOfOrigin { get; init; }
    public InvoiceValues<CommodityClassification> CommodityClassifications { get; init; } = [];
    public TaxCategory ClassifiedTaxCategory { get; init; } = new();
    public InvoiceValues<ProductProperty> Attributes { get; init; } = [];
}

public sealed record ProductProperty
{
    public string Name { get; init; } = string.Empty;
    public string Value { get; init; } = string.Empty;
}

public sealed record ItemClassificationCode
{
    public string Content { get; init; } = string.Empty;
    public string ListId { get; init; } = string.Empty;
    public string? ListVersionId { get; init; }
}

public sealed record ItemIdentification
{
    public Identifier Id { get; init; } = new();
    public Identifier? ExtendedId { get; init; }
    public Identifier? BarcodeSymbologyId { get; init; }
}

public sealed record MonetaryTotals
{
    public Amount LineExtensionAmount { get; init; } = new();
    public Amount TaxExclusiveAmount { get; init; } = new();
    public Amount TaxInclusiveAmount { get; init; } = new();
    public Amount? SumOfAllowancesOnDocumentLevel { get; init; }
    public Amount? ChargeTotalAmount { get; init; }
    public Amount? PrepaidAmount { get; init; }
    public Amount? PayableRoundingAmount { get; init; }
    public Amount PayableAmount { get; init; } = new();
}

public sealed record OrderLineReference
{
    public Identifier LineId { get; init; } = new();
    public string? Uuid { get; init; }
}

public sealed record OrderReference
{
    public Identifier Id { get; init; } = new();
    public string? SalesOrderId { get; init; }
}

public sealed record Party
{
    public string? Website { get; init; }
    public string? LogoReferenceId { get; init; }
    public ElectronicAddress EndpointId { get; init; } = new();
    public InvoiceValues<PartyIdentifier> Identifiers { get; init; } = [];
    public PartyName PartyName { get; init; } = new();
    public Address PostalAddress { get; init; } = new();
    public InvoiceValues<TaxRegistration> TaxRegistrations { get; init; } = [];
    public LegalEntity LegalEntity { get; init; } = new();
    public Contact? Contact { get; init; }
}

public sealed record PartyIdentifier
{
    public Identifier Id { get; init; } = new();
}

public sealed record LegalEntity
{
    public string RegistrationName { get; init; } = string.Empty;
    public Identifier? CompanyIdentifier { get; init; }
    public string? CompanyLegalForm { get; init; }
}

public sealed record PartyName
{
    public string Name { get; init; } = string.Empty;
}

public sealed record TaxRegistration
{
    public string? RegistrationName { get; init; }
    public Identifier CompanyIdentifier { get; init; } = new();
    public TaxScheme TaxScheme { get; init; } = new();
}

public sealed record PayeeParty
{
    public InvoiceValues<PartyIdentifier> Identifiers { get; init; } = [];
    public PartyName PartyName { get; init; } = new();
    public LegalEntity? LegalEntity { get; init; }
}

public sealed record PaymentMandate
{
    public Identifier Id { get; init; } = new();
    public FinancialAccount PayerFinancialAccount { get; init; } = new();
}

public sealed record PaymentInstruction
{
    public string MeansCode { get; init; } = string.Empty;
    public string? MeansText { get; init; }
    public Identifier? Id { get; init; }
    public string? PaymentId { get; init; }
    public CardAccount? PaymentCardInformation { get; init; }
    public FinancialAccount? PayeeFinancialAccount { get; init; }
    public PaymentMandate? PaymentMandate { get; init; }
}

public sealed record PaymentTerms
{
    public string Note { get; init; } = string.Empty;
}

public sealed record Period
{
    public DateOnly? StartDate { get; init; }
    public TimeOnly? StartTime { get; init; }
    public DateOnly? EndDate { get; init; }
    public TimeOnly? EndTime { get; init; }
    public string? DescriptionCode { get; init; }
    public string? Description { get; init; }
}

public sealed record Address
{
    public string? StreetName { get; init; }
    public string? AdditionalStreetName { get; init; }
    public string? City { get; init; }
    public string? PostCode { get; init; }
    public string? CountrySubentity { get; init; }
    public string? ThirdLine { get; init; }
    public Country Country { get; init; } = new();
}

public sealed record Price
{
    public Amount PriceAmount { get; init; } = new();
    public Quantity? PriceBaseQuantity { get; init; }
    public Adjustment? AllowanceCharge { get; init; }
    public Amount? GrossPrice { get; init; }
}

public sealed record DocumentId
{
    public string? ProjectName { get; init; }
    public Identifier Id { get; init; } = new();
}

public sealed record TaxCategory
{
    public Identifier Id { get; init; } = new();
    public decimal? Percent { get; init; }
    public Code? ExemptionReasonCode { get; init; }
    public string? ExemptionReason { get; init; }
    public TaxScheme TaxScheme { get; init; } = new();
}

public sealed record TaxRepresentativeParty
{
    public PartyName PartyName { get; init; } = new();
    public Address PostalAddress { get; init; } = new();
    public TaxRegistration PartyTaxScheme { get; init; } = new();
}

public sealed record TaxScheme
{
    public Identifier Id { get; init; } = new();
}

public sealed record VatSubtotal
{
    public Amount TaxableAmount { get; init; } = new();
    public Amount TaxAmount { get; init; } = new();
    public TaxCategory TaxCategory { get; init; } = new();
}

public sealed record LineTax
{
    public Amount TaxAmount { get; init; } = new();
    public Amount? RoundingAmount { get; init; }
}

public sealed record VatBreakdown
{
    public Amount TaxAmount { get; init; } = new();
    public InvoiceValues<VatSubtotal> Subtotals { get; init; } = [];
}

public sealed record BuyerReference(string Value, string? SchemeId = null);
public sealed record EarlyPaymentDiscount(DateOnly EndDate, decimal? Percent = null, decimal? Amount = null);
public sealed record ThirdPartyCharge(string Description, decimal Amount);
