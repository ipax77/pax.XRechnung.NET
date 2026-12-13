using System.Diagnostics.CodeAnalysis;
using System.Globalization;
using System.Xml;
using System.Xml.Linq;
using System.Xml.Schema;
using Saxon.Api;

namespace pax.XRechnung.NET;

/// <summary>Local XML validation for ZUGFeRD 2.3.3 / Factur-X 1.07.3 EN16931 (Comfort).</summary>
public static class ZugferdXmlValidator
{
    private const string ResourcePrefix = "pax.XRechnung.NET.Resources.Zugferd.";
    private const string ResourceUri = "https://pax.invalid/zugferd/";
    private static readonly XNamespace Svrl = "http://purl.oclc.org/dsdl/svrl";
    private static readonly Profile Comfort = new(3, "EN16931", CiiNames.Guideline);
    private static readonly Profile Basic = new(2, "BASIC", CiiNames.Basic);
    private static readonly Profile Extended = new(4, "EXTENDED", CiiNames.Extended);

    private static readonly Profile Comfort26 = new(3, "EN16931", CiiNames.Guideline, true);
    private static readonly Profile Basic26 = new(2, "BASIC", CiiNames.Basic, true);
    private static readonly Profile Extended26 = new(4, "EXTENDED", CiiNames.Extended, true);

    private sealed class Profile(int index, string name, string guideline, bool v26 = false)
    {
        internal string Guideline { get; } = guideline;
        internal string Name { get; } = name;
        internal Lazy<XmlSchemaSet> Schemas { get; } = new(() => CompileSchemas(index, name, v26));
        internal Lazy<CompiledRules> Rules { get; } = new(() => CompileRules(index, name, v26));
    }

    private static string Folder(int index, string name, bool v26) => v26
        ? $"2.6.Schema/{index}_Factur-X_1.10.0_{name}"
        : $"2.3.3.Schema/{index}. Factur-X_1.07.3_{name}";
    private static string SchemaPath(int index, string name, bool v26) =>
        $"{Folder(index, name, v26)}/Factur-X_{(v26 ? "1.10.0" : "1.07.3")}_{name}";
    private static string StylesheetPath(int index, string name, bool v26 = false) =>
        $"{Folder(index, name, v26)}/_XSLT_{name}/FACTUR-X_{name}";

    /// <summary>Checks the XML schema and pinned profile business rules without network access.</summary>
    /// <param name="xmlText">The exact CII XML to validate.</param>
    /// <returns>Findings with original rule IDs, locations, and severity. Warnings do not invalidate XML.</returns>
    public static InvoiceValidationResult Validate(string xmlText) => Validate(xmlText, out _);

    [SuppressMessage("Design", "CA1031:Do not catch general exception types", Justification = "Parser, schema, and engine failures are reported through the result-based API.")]
    internal static InvoiceValidationResult Validate(string xmlText, out XmlDocument? validated,
        InvoiceFormat format = InvoiceFormat.ZugferdEn16931, bool v26 = false)
    {
        var profile = format switch
        {
            InvoiceFormat.ZugferdEn16931 => v26 ? Comfort26 : Comfort,
            InvoiceFormat.ZugferdBasic => v26 ? Basic26 : Basic,
            InvoiceFormat.ZugferdExtended => v26 ? Extended26 : Extended,
            _ => throw new ArgumentOutOfRangeException(nameof(format))
        };
        validated = null;
        try
        {
            ArgumentException.ThrowIfNullOrWhiteSpace(xmlText);
            using var reader = CreateReader(XmlInvoiceValidator.GetRawXmlText(xmlText), ResourceUri + "invoice.xml");
            var document = new XmlDocument { XmlResolver = null };
            document.Load(reader);
            if (CiiNames.Profile(document.DocumentElement) != profile.Guideline)
            {
                return new InvoiceValidationResult
                {
                    Error = "Local ZUGFeRD validation supports only CII with guideline ID " + profile.Guideline + "."
                };
            }

            var messages = new List<ValidationMessage>();
            document.Schemas = profile.Schemas.Value;
            document.Validate((_, e) => messages.Add(new ValidationMessage(e)));
            if (!messages.Any(m => m.Severity == XmlSeverityType.Error))
            {
                var rules = profile.Rules.Value;
                var transformer = rules.Executable.Load();
                transformer.InitialContextNode = rules.Processor.NewDocumentBuilder().Build(document);
                using var output = new StringWriter(CultureInfo.InvariantCulture);
                transformer.Run(rules.Processor.NewSerializer(output));
                using var reportReader = CreateReader(output.ToString(), ResourceUri + "report.xml");
                var report = XDocument.Load(reportReader);
                foreach (var finding in report.Descendants().Where(e =>
                    e.Name == Svrl + "failed-assert" || e.Name == Svrl + "successful-report"))
                {
                    var level = GetSeverity(finding);
                    var text = finding.Element(Svrl + "text")?.Value.Trim() ?? string.Empty;
                    messages.Add(new ValidationMessage(new XmlSchemaException(text), text,
                        level == "error" ? XmlSeverityType.Error : XmlSeverityType.Warning)
                    {
                        Code = (string?)finding.Attribute("id"),
                        Path = (string?)finding.Attribute("location"),
                        RuleSeverity = level
                    });
                }
            }

            var result = new InvoiceValidationResult(messages) { Conformity = (v26 ? "ZUGFeRD 2.6; Factur-X 1.10.0; " : "ZUGFeRD 2.3.3; Factur-X 1.07.3; ") + profile.Name };
            result.Evaluation = result.IsValid ? "The XML conforms to the supported ZUGFeRD profile." : "The XML contains validation errors.";
            if (result.IsValid) validated = document;
            return result;
        }
        catch (Exception ex)
        {
            return new InvoiceValidationResult { Error = ex.Message, IsValid = false };
        }
    }

    private static string GetSeverity(XElement finding) =>
        ((string?)finding.Attribute("flag") ?? (string?)finding.Attribute("role"))?.ToUpperInvariant() switch
        {
            "WARNING" => "warning",
            "INFORMATION" or "INFO" => "information",
            "ERROR" or "FATAL" => "error",
            _ => finding.Name == Svrl + "failed-assert" ? "error" : "warning"
        };

    private static XmlReader CreateReader(string text, string uri) => XmlReader.Create(new StringReader(text),
        new XmlReaderSettings { DtdProcessing = DtdProcessing.Prohibit, XmlResolver = null }, uri);

    private static Stream OpenResource(string name) => typeof(ZugferdXmlValidator).Assembly.GetManifestResourceStream(ResourcePrefix + name)
        ?? throw new InvalidOperationException($"Missing ZUGFeRD validation resource: {name}");

    private static XmlSchemaSet CompileSchemas(int index, string profile, bool v26)
    {
        var schemas = new XmlSchemaSet { XmlResolver = null };
        // Dependencies are added before their importers; schemaLocation never accesses a file or URL.
        foreach (var suffix in new[]
        {
            "_urn_un_unece_uncefact_data_standard_UnqualifiedDataType_100",
            "_urn_un_unece_uncefact_data_standard_QualifiedDataType_100",
            "_urn_un_unece_uncefact_data_standard_ReusableAggregateBusinessInformationEntity_100", ""
        })
        {
            var name = SchemaPath(index, profile, v26) + suffix + ".xsd";
            using var stream = OpenResource(name);
            using var reader = XmlReader.Create(stream,
                new XmlReaderSettings { DtdProcessing = DtdProcessing.Prohibit, XmlResolver = null }, ResourceUri + name);
            schemas.Add(null, reader);
        }
        schemas.Compile();
        return schemas;
    }

    // Keep conversion checks independent of the Saxon engine. The IDs are from the pinned EN16931 XSLT.
    private static readonly Lazy<Dictionary<int, HashSet<string>>> ConversionCodes = new(() =>
    {
        using var stream = OpenResource(StylesheetPath(3, "EN16931") + "_codedb.xml");
        using var reader = XmlReader.Create(stream, new XmlReaderSettings { DtdProcessing = DtdProcessing.Prohibit, XmlResolver = null });
        return XElement.Load(reader).Elements("cl").Where(e => (int)e.Attribute("id")! is 2 or 8 or 10 or 24)
            .ToDictionary(e => (int)e.Attribute("id")!, e => e.Elements("enumeration")
                .Select(v => v.Attribute("value")!.Value).ToHashSet(StringComparer.Ordinal));
    });

    internal static bool IsConversionCode(int list, string? code) => code != null && ConversionCodes.Value[list].Contains(code);

    private static CompiledRules CompileRules(int index, string profile, bool v26)
    {
        var path = StylesheetPath(index, profile, v26);
        var codeDbName = path + "_codedb.xml";
        var processor = new Processor();
        processor.SetProperty("http://saxon.sf.net/feature/allow-external-functions", "false");
        processor.SetProperty("http://saxon.sf.net/feature/allowedProtocols", "");
        using var codesStream = OpenResource(codeDbName);
        using var codesReader = XmlReader.Create(codesStream,
            new XmlReaderSettings { DtdProcessing = DtdProcessing.Prohibit, XmlResolver = null }, ResourceUri + codeDbName);
        var codes = processor.NewDocumentBuilder().Build(codesReader);
        processor.SetResourceResolver(request => request.Uri == new Uri(ResourceUri + codeDbName)
            ? new NodeResource(codes)
            : throw new XmlException($"External resource access is disabled: {request.Uri}"), false);
        var name = path + ".xslt";
        using var stream = OpenResource(name);
        using var reader = XmlReader.Create(stream,
            new XmlReaderSettings { DtdProcessing = DtdProcessing.Prohibit, XmlResolver = null }, ResourceUri + name);
        return new CompiledRules(processor, processor.NewXsltCompiler().Compile(reader));
    }

    private sealed record CompiledRules(Processor Processor, XsltExecutable Executable);
}
