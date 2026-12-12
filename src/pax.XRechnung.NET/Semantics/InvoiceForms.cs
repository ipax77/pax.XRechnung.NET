using pax.XRechnung.NET.AnnotatedDtos;
using pax.XRechnung.NET.BaseDtos;
using pax.XRechnung.NET.Invoicing;
using pax.XRechnung.NET.Semantics;
using pax.XRechnung.NET.XmlModels;

namespace pax.XRechnung.NET;

#pragma warning disable CS1591

/// <summary>Adapters for legacy DTOs. Keep the original declarations outside the mutable form.</summary>
public static class InvoiceForms
{
    /// <summary>Detach an already mapped legacy invoice without recalculating or validating its declarations.</summary>
    public static InvoiceModel FromLegacy(XmlInvoice invoice) =>
        UblMapper.FromXml(invoice ?? throw new ArgumentNullException(nameof(invoice)));

    /// <summary>Compute totals for a new annotated form using the draft arithmetic.</summary>
    public static InvoiceModelResult Calculate(InvoiceAnnotationDto data)
    {
        ArgumentNullException.ThrowIfNull(data);
        if (data.LegalMonetaryTotal != null || data.TaxTotals.Count != 0 ||
            data.InvoiceLines.Any(l => l.LineExtensionAmount != null))
            return FormCalculation.Failure("Totals", "Open the original snapshot to edit an invoice with declared amounts.");
        return FormCalculation.Calculate(data, null);
    }

    /// <summary>Explicitly recalculate a supported annotated invoice, retaining the original snapshot.</summary>
    public static InvoiceModelResult Recalculate(this InvoiceForm<InvoiceAnnotationDto> form)
    {
        ArgumentNullException.ThrowIfNull(form);
        return FormCalculation.Calculate(form.Data, form);
    }

    public static InvoiceForm<InvoiceAnnotationDto> Open(InvoiceModel original)
    {
        var mapper = new InvoiceAnnotationMapper();
        ArgumentNullException.ThrowIfNull(original);
        return Open(original, mapper.FromXml, data =>
            mapper.MapFields(data, true, original.ThirdPartyCharges.Sum(c => c.Amount)));
    }

    public static InvoiceForm<InvoiceBaseDto> OpenBase(InvoiceModel original)
    {
        var mapper = new InvoiceMapper();
        ArgumentNullException.ThrowIfNull(original);
        return Open(original, mapper.FromXml, data =>
            mapper.MapFields(data, true, original.ThirdPartyCharges.Sum(c => c.Amount)));
    }

    public static InvoiceForm<T> Open<T>(InvoiceModel original, Func<XmlInvoice, T> fromXml, Func<T, XmlInvoice> toXml)
        where T : IInvoiceBaseDto
    {
        ArgumentNullException.ThrowIfNull(original);
        ArgumentNullException.ThrowIfNull(fromXml);
        ArgumentNullException.ThrowIfNull(toXml);
        return new(original, fromXml(UblMapper.ToLegacy(original)), toXml);
    }

    /// <summary>Project to the old API only when one string and the old line shape can represent the data.</summary>
    public static XmlInvoice ToLegacy(InvoiceModel model)
    {
        ArgumentNullException.ThrowIfNull(model);
        if (model.BuyerReferences.Count > 1 || model.BuyerReferences.Any(r => r.SchemeId != null))
            throw new NotSupportedException("BT-10 cannot be represented by XmlInvoice.BuyerReference.");
        if (model.IssueTime != null || model.StandalonePaymentReference != null ||
            model.EarlyPaymentDiscounts.Count > 0 || model.ThirdPartyCharges.Count > 0)
            throw new NotSupportedException("XmlInvoice cannot preserve BT-166, standalone BT-83, BG-35 or BG-34.");
        foreach (var line in model.Lines)
            if (line.Delivery != null || line.PurchaseOrderId != null || line.VatInclusiveUnitPrice != null)
                throw new NotSupportedException($"Line {line.Id.Content} has BG-37, BT-188 or BT-X-619 outside XmlInvoice.");
        return UblMapper.ToLegacy(model);
    }
}

/// <summary>Detached form and its baseline. Saves never mutate the original or the pending edits.</summary>
public sealed class InvoiceForm<T> where T : IInvoiceBaseDto
{
    private readonly Func<T, XmlInvoice> map;
    private readonly InvoiceModel baseline;

    internal InvoiceForm(InvoiceModel original, T data, Func<T, XmlInvoice> map)
    {
        Original = original;
        Data = data;
        this.map = map;
        baseline = UblMapper.FromXml(map(data));
        BuyerReferences = [.. original.BuyerReferences];
    }

    internal bool IsLossless => Original == baseline;
    public InvoiceModel Original { get; }
    public T Data { get; }
    /// <summary>Complete BT-10 collection for editors that support more than the legacy scalar.</summary>
    public List<BuyerReference> BuyerReferences { get; }

    public InvoiceModelResult Build() => Build(Data);

    /// <summary>Apply a restored form to this original using the same baseline and reconciliation checks.</summary>
    public InvoiceModelResult Build(T data)
    {
        ArgumentNullException.ThrowIfNull(data);
        try
        {
            if (data is InvoiceDetails { LegalMonetaryTotal: null })
                return Reject("Totals", "Restore the declared totals before saving an imported invoice.");
            var edited = UblMapper.FromXml(map(data));
            var references = BuyerReferences.ToInvoiceValues();
            if (!edited.BuyerReferences.Equals(baseline.BuyerReferences))
            {
                if (!references.Equals(Original.BuyerReferences) || Original.BuyerReferences.Count > 1 ||
                    Original.BuyerReferences.Any(r => r.SchemeId != null))
                    return Reject("BuyerReferences", "Edit the complete BT-10 collection to preserve all schemes and occurrences.");
                references = edited.BuyerReferences;
            }
            if (references.Any(r => string.IsNullOrWhiteSpace(r?.Value)))
                return Reject("BuyerReferences", "Remove empty references before saving.");

            // Legacy mappers can supply defaults and omit fields. Apply safe changes to the original
            // even if round-tripping the entire form would normalize unrelated business information.
            var result = Original with { BuyerReferences = references };
            var unchanged = baseline with { BuyerReferences = edited.BuyerReferences };
            if (!edited.Notes.Equals(baseline.Notes) && baseline.Notes.Equals(Original.Notes))
            {
                result = result with { Notes = edited.Notes };
                unchanged = unchanged with { Notes = edited.Notes };
            }
            if (!edited.Documents.Equals(baseline.Documents))
            {
                if (!Original.Documents.Equals(baseline.Documents))
                    return Reject("Documents", "The form cannot preserve all original document fields.");
                result = result with { Documents = edited.Documents };
                unchanged = unchanged with { Documents = edited.Documents };
            }
            if (edited == unchanged) return new(result, []);
            if (baseline != Original)
                return Reject("$", "The form omits or normalizes original declarations. Only lossless reference, note and document edits are safe.");

            var financial = edited.CurrencyCode != baseline.CurrencyCode || edited.Totals != baseline.Totals ||
                !edited.Lines.Equals(baseline.Lines) || !edited.TaxTotals.Equals(baseline.TaxTotals) ||
                !edited.Adjustments.Equals(baseline.Adjustments) || !edited.AdvancePayments.Equals(baseline.AdvancePayments);
            if (financial)
            {
                var issues = new List<InvoiceDiagnostic>();
                if (edited.Lines.Count == 0 || edited.TaxTotals.Count(t => t.TaxAmount.CurrencyCode == edited.CurrencyCode) != 1)
                    return Reject("Totals", "Supply lines and a VAT breakdown for the document currency.");
                if (edited.AdvancePayments.Count > 0 && edited.AdvancePayments.Sum(a => a.PaidAmount.Value) != edited.Totals.PrepaidAmount?.Value)
                    return Reject("AdvancePayments", "Individual advances disagree with the prepaid amount.");
                InvoiceReconciliation.Check(edited, (path, message) =>
                    issues.Add(new("INV-EDIT", path, message) { Stage = InvoiceStage.Semantic }));
                if (issues.Count > 0) return new(null, issues);
            }
            return new(edited with { BuyerReferences = references }, []);
        }
        catch (Exception ex) when (ex is InvalidOperationException or ArgumentException or ArithmeticException or NotSupportedException)
        {
            return Reject("$", ex.Message);
        }
    }

    private static InvoiceModelResult Reject(string path, string message) =>
        new(null, [new InvoiceDiagnostic("INV-EDIT", path, message) { Stage = InvoiceStage.Semantic }]);
}
