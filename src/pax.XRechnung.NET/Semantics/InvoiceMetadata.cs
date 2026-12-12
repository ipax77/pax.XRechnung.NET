using pax.XRechnung.NET.Invoicing;
using pax.XRechnung.NET.Semantics;

namespace pax.XRechnung.NET;

#pragma warning disable CS1591

public static class InvoiceFields
{
    public const string BuyerReferences = "BT-10";
    public const string IssueDate = "BT-2";
    public const string IssueTime = "BT-166";
    public const string Currency = "BT-5";
    public const string BuyerEndpoint = "BT-49";
    public const string SellerEmail = "BT-43";
    public const string SellerEndpoint = "BT-34";
    public const string Project = "BT-11";
    public const string UnitPrice = "BT-146";
    public const string VatInclusivePrice = "BT-X-619";
    public const string DueDate = "BT-9";
    public const string Lines = "BG-25";
    public const string LineOrders = "BT-188";
    public const string LineDelivery = "BG-37";
    public const string Discounts = "BG-35";
    public const string ThirdPartyCharges = "BG-34";
}

public sealed record InvoiceField(string Term, int MinOccurs, int? MaxOccurs, string? CodeList = null)
{
    public bool IsSupported => MaxOccurs != 0;
    public bool IsRequired => MinOccurs > 0;
}

/// <summary>Lightweight field checks for forms and exports. The XML validator remains authoritative.</summary>
public sealed class InvoiceMetadata
{
    private readonly InvoiceTarget target;
    private InvoiceMetadata(InvoiceTarget target) => this.target = target;

    public static InvoiceMetadata For(InvoiceTarget target) => new(target ?? throw new ArgumentNullException(nameof(target)));

    public InvoiceField GetField(string term, InvoiceModel? context = null) => term switch
    {
        InvoiceFields.BuyerReferences => new(term, target.IsXRechnung ? 1 : 0, target.IsPreview ? null : 1),
        InvoiceFields.IssueDate => new(term, 1, 1),
        InvoiceFields.SellerEmail => new(term, target.IsXRechnung ? 1 : 0, target.Format == InvoiceFormat.ZugferdBasic ? 0 : 1),
        InvoiceFields.BuyerEndpoint or InvoiceFields.SellerEndpoint => new(term, target.IsXRechnung ? 1 : 0, 1, "EAS"),
        InvoiceFields.Project => new(term, 0, target.Format == InvoiceFormat.ZugferdBasic ? 0 : 1),
        InvoiceFields.UnitPrice => new(term, 1, 1),
        InvoiceFields.VatInclusivePrice => new(term, 0, target == InvoiceTargets.Zugferd.V26.Extended ? 1 : 0),
        InvoiceFields.Currency => new(term, 1, 1, "ISO 4217"),
        InvoiceFields.Lines => new(term, 1, null),
        InvoiceFields.DueDate => new(term, context?.Totals.PayableAmount.Value > 0 &&
            string.IsNullOrWhiteSpace(context.PaymentTerms?.Note) ? 1 : 0, 1),
        InvoiceFields.LineOrders => new(term, 0, target.IsPreview && context?.OrderReference == null ? 1 : 0),
        InvoiceFields.LineDelivery => new(term, 0, target.IsPreview && context?.Delivery == null ? 1 : 0),
        InvoiceFields.IssueTime => new(term, 0, target.IsPreview ? 1 : 0),
        InvoiceFields.Discounts or InvoiceFields.ThirdPartyCharges => new(term, 0, target.IsPreview ? null : 0),
        _ => throw new ArgumentOutOfRangeException(nameof(term))
    };

    public IReadOnlyList<InvoiceDiagnostic> CheckReferences(IReadOnlyList<BuyerReference> references)
    {
        ArgumentNullException.ThrowIfNull(references);
        var issues = new List<InvoiceDiagnostic>();
        var field = GetField(InvoiceFields.BuyerReferences);
        if (references.Count < field.MinOccurs || references.Count > field.MaxOccurs)
            issues.Add(Findings.Target("INV-CARDINALITY", "BuyerReferences",
                $"{target} requires {field.MinOccurs} to {field.MaxOccurs?.ToString(System.Globalization.CultureInfo.InvariantCulture) ?? "unlimited"} buyer references.", field.Term));
        for (int i = 0; i < references.Count; i++)
        {
            if (string.IsNullOrWhiteSpace(references[i]?.Value) || !target.IsPreview && references[i].SchemeId != null)
                issues.Add(Findings.Target("INV-REFERENCE", $"BuyerReferences[{i}]",
                    $"Supply a nonempty reference with a scheme supported by {target}.", field.Term));
        }
        if (target.IsPreview && references.Count(r => r?.SchemeId == "0204") > 1)
            issues.Add(Findings.Target("BR-DE-32", "BuyerReferences", "Only one Leitweg-ID is permitted.", field.Term));
        return issues;
    }

    public IReadOnlyList<InvoiceDiagnostic> Check(InvoiceModel model)
    {
        ArgumentNullException.ThrowIfNull(model);
        var issues = CheckReferences(model.BuyerReferences).ToList();
        void Unsupported(string path, string term) =>
            issues.Add(Findings.Target("INV-UNSUPPORTED", path, $"{target} cannot preserve {path}.", term));
        if (!GetField(InvoiceFields.Project).IsSupported && model.ProjectReference != null)
            Unsupported(nameof(model.ProjectReference), InvoiceFields.Project);
        if (GetField(InvoiceFields.DueDate, model).IsRequired && model.DueDate == null)
            issues.Add(Findings.Target("BR-CO-25", "DueDate", "Supply a due date or payment terms for a positive balance.", "BT-9"));
        foreach (var (party, name, term) in new[] { (model.Seller, "Seller", InvoiceFields.SellerEndpoint),
            (model.Buyer, "Buyer", InvoiceFields.BuyerEndpoint) })
            if (GetField(term).IsRequired && string.IsNullOrWhiteSpace(party.EndpointId.Content))
                issues.Add(Findings.Target("INV-ENDPOINT", name + ".EndpointId", $"{target} requires an electronic address.", term));
        if (GetField(InvoiceFields.SellerEmail).IsRequired && string.IsNullOrWhiteSpace(model.Seller.Contact?.Email))
            issues.Add(Findings.Target("INV-CONTACT", "Seller.Contact.Email", $"{target} requires a seller email.", InvoiceFields.SellerEmail));
        if (model.StandalonePaymentReference != null && !target.Is26)
            Unsupported(nameof(model.StandalonePaymentReference), "BT-83");
        if (!target.IsPreview)
        {
            if (model.IssueTime != null) Unsupported(nameof(model.IssueTime), "BT-166");
            if (model.EarlyPaymentDiscounts.Count > 0) Unsupported(nameof(model.EarlyPaymentDiscounts), "BG-35");
            if (model.ThirdPartyCharges.Count > 0) Unsupported(nameof(model.ThirdPartyCharges), "BG-34");
        }
        for (int i = 0; i < model.Lines.Count; i++)
        {
            var line = model.Lines[i];
            if (line.PurchaseOrderId != null && !GetField(InvoiceFields.LineOrders, model).IsSupported)
                Unsupported($"Lines[{i}].PurchaseOrderId", "BT-188");
            if (line.Delivery != null && !GetField(InvoiceFields.LineDelivery, model).IsSupported)
                Unsupported($"Lines[{i}].Delivery", "BG-37");
            if (target != InvoiceTargets.Zugferd.V26.Extended)
            {
                if (line.VatInclusiveUnitPrice != null)
                    Unsupported($"Lines[{i}].VatInclusiveUnitPrice", "BT-X-619");
                if (line.PriceDetails.PriceAmount.Value < 0)
                    Unsupported($"Lines[{i}].UnitPrice", "BT-146");
            }
            if (target.IsUbl && line.PriceDetails.GrossPrice != null)
                Unsupported($"Lines[{i}].GrossPrice", "BT-148");
        }
        if (target.IsUbl)
        {
            if (model.AdvancePayments.Count > 0) Unsupported(nameof(model.AdvancePayments), "SpecifiedAdvancePayment");
            if (model.ProjectReference is { ProjectName.Length: > 0 } project && project.ProjectName != project.Id.Content)
                Unsupported(nameof(model.ProjectReference), "BT-11");
        }
        else if (!target.IsPreview && issues.Count == 0)
            issues.AddRange(ZugferdXmlWriter.CheckConversion(model, target.Format == InvoiceFormat.ZugferdExtended,
                !target.Is26).Select(Findings.Conversion));
        return issues;
    }
}
