using System.Text;
using System.Xml;
using System.Xml.Serialization;
using pax.XRechnung.NET.XmlModels;

namespace pax.XRechnung.NET;

/// <summary>Supported invoice syntaxes and profiles. The output format must be selected explicitly.</summary>
public enum InvoiceFormat
{
    /// <summary>Standard XRechnung 3.0.2 UBL Invoice.</summary>
    XRechnungUbl,
    /// <summary>Standard XRechnung 3.0.2 CII.</summary>
    XRechnungCii,
    /// <summary>Factur-X 1.07.3 EN16931 (Comfort).</summary>
    ZugferdEn16931,
    /// <summary>Factur-X 1.07.3 Basic.</summary>
    ZugferdBasic,
    /// <summary>Factur-X 1.07.3 Extended, restricted to representable terms.</summary>
    ZugferdExtended
}

/// <summary>Detected profile, original validation and any limitations of the shared model.</summary>
public sealed record InvoiceReadResult(InvoiceFormat? Format, XmlInvoice? Invoice, InvoiceValidationResult Validation,
    IReadOnlyList<ZugferdDiagnostic> Diagnostics)
{
    /// <summary>True only for a validated invoice that could be mapped.</summary>
    public bool IsSuccess => Invoice != null && Validation.IsValid && Diagnostics.Count == 0;
}

/// <summary>Detects and validates the original XML before mapping it.</summary>
public static partial class InvoiceReader
{
    /// <summary>Reads an invoice without falling back to another profile.</summary>
    public static InvoiceReadResult Read(string xml)
    {
        try
        {
            ArgumentException.ThrowIfNullOrWhiteSpace(xml);
            using var reader = XmlReader.Create(new StringReader(xml.TrimStart('\uFEFF')),
                new XmlReaderSettings { DtdProcessing = DtdProcessing.Prohibit, XmlResolver = null });
            reader.MoveToContent();
            var root = reader.LocalName;
            var ns = reader.NamespaceURI;
            // Only inspect the context or CustomizationID. The selected validator parses the full input.
            if (!reader.ReadToDescendant(root == "Invoice" ? "CustomizationID" : "ExchangedDocumentContext",
                root == "Invoice" ? XmlInvoiceWriter.CommonBasicComponents : CiiNames.Rsm.NamespaceName))
                return Unsupported();
            var profile = new XmlDocument { XmlResolver = null }.ReadNode(reader) as XmlElement;
            InvoiceFormat? format = (root, ns) switch
            {
                ("Invoice", XmlInvoiceWriter.InvoiceSchema) when profile?.InnerText == InvoiceLocalValidator.CustomizationId
                    => InvoiceFormat.XRechnungUbl,
                ("CrossIndustryInvoice", _) when ns == CiiNames.Rsm.NamespaceName =>
                    profile?["GuidelineSpecifiedDocumentContextParameter", CiiNames.Ram.NamespaceName]?["ID", CiiNames.Ram.NamespaceName]?.InnerText switch
                    {
                        CiiNames.Guideline => InvoiceFormat.ZugferdEn16931,
                        CiiNames.Basic => InvoiceFormat.ZugferdBasic,
                        CiiNames.Extended => InvoiceFormat.ZugferdExtended,
                        InvoiceLocalValidator.CustomizationId => InvoiceFormat.XRechnungCii,
                        _ => null
                    },
                _ => null
            };
            if (format == null) return Unsupported();
            var validation = Validate(xml, format.Value, out var document);
            if (document == null) return new(format, null, validation, []);
            if (format != InvoiceFormat.XRechnungUbl)
            {
                var result = ZugferdXmlReader.MapValidated(document, validation);
                return new(format, result.Invoice, validation, result.Diagnostics);
            }

            var mapped = ReadUbl<XmlInvoice>(document);
            return new(format, mapped.Invoice, validation, mapped.Diagnostics);
        }
        catch (Exception ex) when (ex is XmlException or ArgumentException)
        {
            return new(null, null, new() { Error = ex.Message }, []);
        }
    }

    internal static (T? Invoice, IReadOnlyList<ZugferdDiagnostic> Diagnostics) ReadUbl<T>(XmlDocument document)
        where T : UblInvoiceXml
    {
        // XmlSerializer silently rounds decimal values with more precision than System.Decimal.
        // Check the source lexical form before accepting any monetary or quantity declaration.
        var diagnostics = new List<ZugferdDiagnostic>();
        foreach (XmlElement field in document.GetElementsByTagName("*", XmlInvoiceWriter.CommonBasicComponents))
        {
            if (!field.LocalName.EndsWith("Amount", StringComparison.Ordinal) &&
                !field.LocalName.EndsWith("Quantity", StringComparison.Ordinal) &&
                field.LocalName is not ("Percent" or "MultiplierFactorNumeric")) continue;
            try { CiiReader.ParseDecimal(field.InnerText, field.LocalName); }
            catch (Exception ex) when (ex is FormatException or OverflowException)
            {
                diagnostics.Add(new(field.LocalName, ex.Message));
            }
        }
        using var source = new XmlNodeReader(document);
        var events = new XmlDeserializationEvents
        {
            OnUnknownAttribute = (_, e) =>
            {
                if (typeof(T) == typeof(UblInvoiceXml) && e.Attr.NamespaceURI != System.Xml.Schema.XmlSchema.InstanceNamespace)
                    diagnostics.Add(new(e.Attr.Name, "Unmapped UBL attribute."));
            },
            OnUnknownElement = (_, e) => diagnostics.Add(new(e.Element.LocalName, "Unmapped UBL element or additional occurrence."))
        };
        try
        {
            var invoice = (T?)new XmlSerializer(typeof(T)).Deserialize(source, events);
            return (diagnostics.Count == 0 ? invoice : null, diagnostics);
        }
        catch (InvalidOperationException ex)
        {
            return (null, [new("Invoice", ex.GetBaseException().Message)]);
        }
    }

    private static InvoiceReadResult Unsupported() =>
        new(null, null, new() { Error = "Unsupported invoice root or profile identifier." }, []);

    /// <summary>Validates an exact XML document against the requested profile without requiring conversion.</summary>
    public static InvoiceValidationResult Validate(string xml, InvoiceFormat format) => Validate(xml, format, out _);

    private static InvoiceValidationResult Validate(string xml, InvoiceFormat format, out XmlDocument? document) =>
        format is InvoiceFormat.XRechnungUbl or InvoiceFormat.XRechnungCii
            ? InvoiceLocalValidator.Validate(xml, format == InvoiceFormat.XRechnungCii, out document)
            : ZugferdXmlValidator.Validate(xml, out document, format);
}

/// <summary>Serializes and validates the exact output before releasing it.</summary>
public static partial class InvoiceWriter
{
    /// <summary>Throws NotSupportedException if the conversion is lossy or the target rejects the XML.</summary>
    public static string Serialize(XmlInvoice invoice, InvoiceFormat format)
    {
        ArgumentNullException.ThrowIfNull(invoice);
        string xml;
        if (format == InvoiceFormat.XRechnungUbl)
        {
            if (invoice.AdvancePayments.Count > 0)
                throw new NotSupportedException("UBL cannot retain Extended advance payment details.");
            if (invoice.ProjectReference is { ProjectName.Length: > 0 } project && project.ProjectName != project.Id.Content)
                throw new NotSupportedException("BT-11 cannot retain a distinct CII project name in UBL.");
            if (invoice.InvoiceLines.Any(l => l.PriceDetails.GrossPrice != null))
                throw new NotSupportedException("BT-148 without an explicit discount cannot be represented in UBL.");
            xml = XmlInvoiceWriter.Serialize(invoice);
        }
        else
        {
            var target = format switch
            {
                InvoiceFormat.XRechnungCii => InvoiceTargets.XRechnung.V302.Cii,
                InvoiceFormat.ZugferdEn16931 => InvoiceTargets.Zugferd.V233.En16931,
                InvoiceFormat.ZugferdBasic => InvoiceTargets.Zugferd.V233.Basic,
                InvoiceFormat.ZugferdExtended => InvoiceTargets.Zugferd.V233.Extended,
                _ => throw new ArgumentOutOfRangeException(nameof(format))
            };
            xml = Encoding.UTF8.GetString(ZugferdXmlWriter.SerializeUtf8(invoice, target));
        }
        var result = InvoiceReader.Validate(xml, format);
        if (!result.IsValid)
            throw new NotSupportedException(result.Error ?? string.Join(Environment.NewLine, result.Validations.Select(v => v.Message)));
        return xml;
    }
}
