namespace pax.XRechnung.NET.Invoicing;

/// <summary>Business inputs for an ordinary invoice. Totals are supplied by <see cref="InvoiceCalculator"/>.</summary>
public sealed record InvoiceInput
{
    /// <summary>Seller-assigned invoice number.</summary>
    public string Number { get; init; } = string.Empty;
    /// <summary>Invoice issue date.</summary>
    public DateOnly IssueDate { get; init; }
    /// <summary>Payment due date, on or after the issue date.</summary>
    public DateOnly DueDate { get; init; }
    /// <summary>Single ISO 4217 invoice currency.</summary>
    public string CurrencyCode { get; init; } = string.Empty;
    /// <summary>Buyer routing reference required by XRechnung.</summary>
    public string BuyerReference { get; init; } = string.Empty;
    /// <summary>Optional invoice note.</summary>
    public string? Note { get; init; }
    /// <summary>Optional human-readable payment terms.</summary>
    public string? PaymentTerms { get; init; }
    /// <summary>Seller identity, address, VAT registration and contact.</summary>
    public InvoiceParty Seller { get; init; } = new();
    /// <summary>Buyer identity and address.</summary>
    public InvoiceParty Buyer { get; init; } = new();
    /// <summary>Bank-transfer payment instructions.</summary>
    public InvoicePayment Payment { get; init; } = new();
    /// <summary>One or more invoice lines.</summary>
    public IReadOnlyList<InvoiceLineInput> Lines { get; init; } = [];
    /// <summary>Fixed-amount adjustments, each with explicit VAT treatment.</summary>
    public IReadOnlyList<InvoiceAdjustmentInput> DocumentAdjustments { get; init; } = [];
}

/// <summary>Party information shared by both invoice formats.</summary>
public sealed record InvoiceParty
{
    /// <summary>Legal name.</summary>
    public string Name { get; init; } = string.Empty;
    /// <summary>Street address.</summary>
    public string Street { get; init; } = string.Empty;
    /// <summary>City name.</summary>
    public string City { get; init; } = string.Empty;
    /// <summary>Postal code.</summary>
    public string Postcode { get; init; } = string.Empty;
    /// <summary>ISO 3166-1 alpha-2 country code.</summary>
    public string CountryCode { get; init; } = string.Empty;
    /// <summary>VAT identifier; required for the seller in this standard-rated scope.</summary>
    public string? VatId { get; init; }
    /// <summary>Electronic address scheme from the EAS code list, for example EM.</summary>
    public string EndpointSchemeId { get; init; } = string.Empty;
    /// <summary>Electronic address, for example an email address for EM.</summary>
    public string EndpointValue { get; init; } = string.Empty;
    /// <summary>Contact name; required for the seller.</summary>
    public string? ContactName { get; init; }
    /// <summary>Contact email; required for the seller.</summary>
    public string? Email { get; init; }
    /// <summary>Contact telephone; required for the seller.</summary>
    public string? Phone { get; init; }
}

/// <summary>Credit transfer instructions. This initial API supports payment means code 30.</summary>
public sealed record InvoicePayment
{
    /// <summary>UNTDID 4461 code. Only 30 (credit transfer) is supported.</summary>
    public string MeansCode { get; init; } = "30";
    /// <summary>Payee IBAN; whitespace is removed in the calculated snapshot.</summary>
    public string Iban { get; init; } = string.Empty;
    /// <summary>Optional account holder name.</summary>
    public string? AccountName { get; init; }
    /// <summary>Optional bank BIC.</summary>
    public string? Bic { get; init; }
    /// <summary>Optional remittance reference.</summary>
    public string? Reference { get; init; }
}

/// <summary>Explicit VAT treatment. Drafts also support exempt supplies with a reason.</summary>
public sealed record InvoiceVat
{
    /// <summary>UNTDID 5305 category; never inferred from the rate.</summary>
    public string CategoryCode { get; init; } = string.Empty;
    /// <summary>Positive percentage for S, zero for E.</summary>
    public decimal Rate { get; init; }
    /// <summary>BT-120, shared by all exempt supplies in a draft.</summary>
    public string? ExemptionReason { get; init; }
}

/// <summary>A positive quantity at a nonnegative net unit price; price base quantity is one.</summary>
public sealed record InvoiceLineInput
{
    /// <summary>Unique line identifier.</summary>
    public string Id { get; init; } = string.Empty;
    /// <summary>Item name.</summary>
    public string Name { get; init; } = string.Empty;
    /// <summary>Optional item description.</summary>
    public string? Description { get; init; }
    /// <summary>Positive quantity, allowing fractional values.</summary>
    public decimal Quantity { get; init; }
    /// <summary>UNECE Recommendation 20 or 21 unit code.</summary>
    public string UnitCode { get; init; } = string.Empty;
    /// <summary>Net price per one unit, allowing fractional values.</summary>
    public decimal UnitPrice { get; init; }
    /// <summary>Explicit VAT category and rate.</summary>
    public InvoiceVat Vat { get; init; } = new();
    /// <summary>Fixed-amount line adjustments, inheriting this line's VAT.</summary>
    public IReadOnlyList<InvoiceAdjustmentInput> Adjustments { get; init; } = [];
}

/// <summary>A fixed net allowance or charge. Percentage allocation is outside the initial scope.</summary>
public sealed record InvoiceAdjustmentInput
{
    /// <summary>True for a charge, false for an allowance.</summary>
    public bool IsCharge { get; init; }
    /// <summary>Positive amount with at most two fractional digits.</summary>
    public decimal Amount { get; init; }
    /// <summary>Human-readable adjustment reason.</summary>
    public string Reason { get; init; } = string.Empty;
    /// <summary>Required on document adjustments; optional on lines, where it must match the line VAT.</summary>
    public InvoiceVat? Vat { get; init; }
}
