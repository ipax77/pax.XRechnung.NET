using System.Xml;
using System.Xml.Schema;
using pax.XRechnung.NET.Invoicing;
using pax.XRechnung.NET.Semantics;
using pax.XRechnung.NET.XmlModels;

namespace pax.XRechnung.NET;

#pragma warning disable CS1591

public enum InvoiceStage { Input, Semantic, Target, Xml }

public sealed record InvoiceModelResult(InvoiceModel? Model, IReadOnlyList<InvoiceDiagnostic> Diagnostics)
{
    public InvoiceTarget? Source { get; internal init; }
    public IReadOnlyList<InvoiceTarget> Candidates { get; internal init; } = [];
    public InvoiceValidationResult? Validation { get; internal init; }
    public bool IsSuccess => Model != null && !Diagnostics.Any(d => d.Severity == "error");
}

public sealed record InvoiceExportResult(InvoiceTarget Target, string? Xml, IReadOnlyList<InvoiceDiagnostic> Diagnostics)
{
    public bool IsSuccess => Xml != null;
}

internal static class Findings
{
    internal static InvoiceDiagnostic Target(string code, string path, string message, string? term = null) =>
        new(code, path, message) { Stage = InvoiceStage.Target, Term = term };

    internal static InvoiceDiagnostic Conversion(ZugferdDiagnostic d) =>
        new("INV-CONVERSION", d.Path, d.Message)
        {
            Stage = d.Message.StartsWith("BT-131", StringComparison.Ordinal) ? InvoiceStage.Semantic : InvoiceStage.Target,
            Term = d.Message.StartsWith("BT-131", StringComparison.Ordinal) ? "BT-131" :
                d.Path.StartsWith("BT-", StringComparison.Ordinal) || d.Path.StartsWith("BG-", StringComparison.Ordinal) ? d.Path : null
        };

    internal static List<InvoiceDiagnostic> Xml(InvoiceValidationResult result)
    {
        var items = result.Validations.Select(v => new InvoiceDiagnostic(v.Code ?? "INV-XML", v.Path ?? "$", v.Message)
        {
            Stage = InvoiceStage.Xml, XmlPath = v.Path, RuleId = v.Code,
            Severity = v.Severity == XmlSeverityType.Error ? "error" : "warning"
        }).ToList();
        if (!result.IsValid && !items.Any(d => d.Severity == "error"))
            items.Add(new("INV-XML", "$", result.Error ?? "XML validation failed.") { Stage = InvoiceStage.Xml });
        return items;
    }
}

public static partial class InvoiceReader
{
    /// <summary>Detect syntax and profile. Releases sharing an identifier require explicit selection.</summary>
    public static InvoiceModelResult ReadModel(string xml, InvoiceTarget? source = null)
    {
        try
        {
            ArgumentException.ThrowIfNullOrWhiteSpace(xml);
            using var reader = XmlReader.Create(new StringReader(xml.TrimStart('\uFEFF')),
                new XmlReaderSettings { DtdProcessing = DtdProcessing.Prohibit, XmlResolver = null });
            reader.MoveToContent();
            bool ubl = reader.IsStartElement("Invoice", XmlInvoiceWriter.InvoiceSchema);
            if (!ubl && !reader.IsStartElement("CrossIndustryInvoice", CiiNames.Rsm.NamespaceName))
                return UnsupportedModel();
            if (!reader.ReadToDescendant(ubl ? "CustomizationID" : "ExchangedDocumentContext",
                    ubl ? XmlInvoiceWriter.CommonBasicComponents : CiiNames.Rsm.NamespaceName))
                return UnsupportedModel();
            var header = new XmlDocument { XmlResolver = null }.ReadNode(reader) as XmlElement;
            var id = ubl ? header?.InnerText : header?["GuidelineSpecifiedDocumentContextParameter", CiiNames.Ram.NamespaceName]?
                ["ID", CiiNames.Ram.NamespaceName]?.InnerText;
            var candidates = InvoiceTargets.Known.Where(t => t.IsUbl == ubl && t.SpecificationId == id).ToArray();
            if (candidates.Length == 0) return UnsupportedModel();
            if (source is null && candidates.Length > 1)
                return new(null, [Findings.Target("INV-AMBIGUOUS", "$", $"Select a release for {id}.", "BT-24")])
                    { Candidates = candidates };
            source ??= candidates[0];
            if (!candidates.Contains(source))
                return new(null, [Findings.Target("INV-MISMATCH", "$", $"Expected {source}, found {id}.", "BT-24")])
                    { Candidates = candidates };
            var validation = ValidateTarget(xml, source, out var document);
            var issues = Findings.Xml(validation);
            InvoiceModel? model = null;
            if (validation.IsValid && document != null)
            {
                if (ubl)
                {
                    var mapped = ReadUbl<UblInvoiceXml>(document);
                    if (mapped.Invoice != null)
                    {
                        model = UblMapper.FromXml(mapped.Invoice);
                        // Preserve 0.5.0 UBL imports. Some valid originals fail the stricter
                        // calculation checks for conversion. Report them before a target is selected.
                        InvoiceReconciliation.Check(model, (path, message) => issues.Add(
                            Findings.Conversion(new(path, message)) with
                            {
                                Code = "INV-DECLARATION", Severity = "warning", Stage = InvoiceStage.Semantic
                            }));
                    }
                    issues.AddRange(mapped.Diagnostics.Select(Findings.Conversion));
                }
                else
                {
                    var mapped = ZugferdXmlReader.ReadModel(document, validation, source.Is26);
                    model = mapped.Model;
                    issues.AddRange(mapped.Diagnostics.Select(Findings.Conversion));
                }
            }
            return new(model, issues) { Source = source, Validation = validation, Candidates = candidates };
        }
        catch (Exception ex) when (ex is XmlException or ArgumentException or FormatException or OverflowException)
        {
            return new(null, [new InvoiceDiagnostic("INV-XML", "$", ex.Message) { Stage = InvoiceStage.Xml }]);
        }
    }

    private static InvoiceModelResult UnsupportedModel() =>
        new(null, [Findings.Target("INV-UNSUPPORTED", "$", "Unsupported invoice root or specification identifier.", "BT-24")]);

    public static InvoiceValidationResult ValidateTarget(string xml, InvoiceTarget target) =>
        ValidateTarget(xml, target, out _);

    private static InvoiceValidationResult ValidateTarget(string xml, InvoiceTarget target, out XmlDocument? document)
    {
        ArgumentNullException.ThrowIfNull(target);
        document = null;
        if (target.IsPreview) return new() { Error = "No final validation bundle for " + target };
        return target.Is26 ? ZugferdXmlValidator.Validate(xml, out document, target.Format, true)
            : Validate(xml, target.Format, out document);
    }
}

public static partial class InvoiceWriter
{
    /// <summary>Check representation, then validate the exact serialized document before release.</summary>
    public static InvoiceExportResult Export(InvoiceModel invoice, InvoiceTarget target)
    {
        ArgumentNullException.ThrowIfNull(invoice);
        ArgumentNullException.ThrowIfNull(target);
        var issues = InvoiceMetadata.For(target).Check(invoice).ToList();
        if (target.IsPreview)
            issues.Add(Findings.Target("INV-PREVIEW", "$", "The preview supports field checks only."));
        if (issues.Count > 0) return new(target, null, issues);
        try
        {
            string xml;
            if (target.IsUbl)
            {
                var document = UblMapper.ToDocument<UblInvoiceXml>(invoice);
                document.CustomizationId = target.SpecificationId;
                xml = XmlInvoiceWriter.SerializeUbl(document);
            }
            else
                xml = System.Text.Encoding.UTF8.GetString(ZugferdXmlWriter.WriteChecked(invoice, target.SpecificationId));
            var validation = InvoiceReader.ValidateTarget(xml, target);
            return new(target, validation.IsValid ? xml : null, Findings.Xml(validation));
        }
        catch (Exception ex) when (ex is InvalidOperationException or NotSupportedException or XmlException or ArgumentException or OverflowException)
        {
            return new(target, null, [Findings.Target("INV-WRITE", "$", ex.GetBaseException().Message)]);
        }
    }
}
