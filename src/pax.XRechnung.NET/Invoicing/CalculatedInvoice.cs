namespace pax.XRechnung.NET.Invoicing;

/// <summary>A validated, detached snapshot created only by <see cref="InvoiceCalculator"/>.</summary>
public sealed class CalculatedInvoice
{
    internal CalculatedInvoice(InvoiceInput details, IReadOnlyList<CalculatedInvoiceLine> lines,
        IReadOnlyList<InvoiceVatBreakdown> vatBreakdown, InvoiceTotals totals)
    {
        Details = details;
        Lines = lines;
        VatBreakdown = vatBreakdown;
        Totals = totals;
    }

    /// <summary>Immutable records and defensive, read-only copies of all input collections.</summary>
    public InvoiceInput Details { get; }
    /// <summary>Calculated lines in input order.</summary>
    public IReadOnlyList<CalculatedInvoiceLine> Lines { get; }
    /// <summary>One subtotal per explicit VAT category and rate.</summary>
    public IReadOnlyList<InvoiceVatBreakdown> VatBreakdown { get; }
    /// <summary>Calculated monetary totals.</summary>
    public InvoiceTotals Totals { get; }
}

/// <summary>A line with its centrally rounded net amount.</summary>
/// <param name="Input">Detached input including read-only adjustments.</param>
/// <param name="NetAmount">Quantity times price, plus charges, minus allowances, rounded to two decimals.</param>
public sealed record CalculatedInvoiceLine(InvoiceLineInput Input, decimal NetAmount);

/// <summary>A calculated VAT subtotal.</summary>
/// <param name="CategoryCode">Explicit VAT category.</param>
/// <param name="Rate">VAT percentage.</param>
/// <param name="TaxableAmount">Sum of rounded lines and document adjustments in this category/rate.</param>
/// <param name="TaxAmount">Taxable amount times rate, rounded to two decimals.</param>
public sealed record InvoiceVatBreakdown(string CategoryCode, decimal Rate, decimal TaxableAmount, decimal TaxAmount)
{
    /// <summary>BT-120 for exempt supplies.</summary>
    public string? ExemptionReason { get; init; }
}

/// <summary>Invoice totals, all rounded to two decimals.</summary>
/// <param name="LineNetTotal">Sum of rounded line net amounts.</param>
/// <param name="AllowanceTotal">Document allowances only.</param>
/// <param name="ChargeTotal">Document charges only.</param>
/// <param name="TaxExclusiveTotal">Line total minus document allowances plus document charges.</param>
/// <param name="TaxTotal">Sum of VAT subtotal amounts.</param>
/// <param name="TaxInclusiveTotal">Net plus VAT.</param>
/// <param name="PayableAmount">Amount due; prepayments and payment rounding are outside this scope.</param>
public sealed record InvoiceTotals(decimal LineNetTotal, decimal AllowanceTotal, decimal ChargeTotal,
    decimal TaxExclusiveTotal, decimal TaxTotal, decimal TaxInclusiveTotal, decimal PayableAmount);

/// <summary>An actionable business-input finding.</summary>
/// <param name="Code">Stable diagnostic identifier.</param>
/// <param name="Path">Input property path, using zero-based collection indexes.</param>
/// <param name="Message">Explanation and correction guidance.</param>
public sealed record InvoiceDiagnostic(string Code, string Path, string Message)
{
    /// <summary>Input errors prevent snapshot creation.</summary>
    public string Severity { get; init; } = "error";
    /// <summary>Stage that emitted the finding.</summary>
    public InvoiceStage Stage { get; init; }
    /// <summary>EN 16931 business term or group, when known.</summary>
    public string? Term { get; init; }
    /// <summary>Original validator location, when supplied.</summary>
    public string? XmlPath { get; init; }
    /// <summary>Original validator rule, when supplied.</summary>
    public string? RuleId { get; init; }
}

/// <summary>Calculation outcome. Invalid input never produces a usable invoice snapshot.</summary>
public sealed class InvoiceCalculationResult
{
    internal InvoiceCalculationResult(CalculatedInvoice? invoice, IReadOnlyList<InvoiceDiagnostic> diagnostics)
    {
        Invoice = invoice;
        Diagnostics = diagnostics;
    }

    /// <summary>True when a snapshot was calculated without input errors.</summary>
    public bool IsValid => Invoice is not null;
    /// <summary>Calculated snapshot, or null on invalid input.</summary>
    public CalculatedInvoice? Invoice { get; }
    /// <summary>Input errors with stable codes and precise property paths.</summary>
    public IReadOnlyList<InvoiceDiagnostic> Diagnostics { get; }
}
