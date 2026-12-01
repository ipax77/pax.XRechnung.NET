using System.Text;
using System.Text.Json;
using System.Text.Json.Nodes;
using System.Text.Json.Serialization;
using System.Xml;
using System.Xml.Linq;
using pax.XRechnung.CII;
using pax.XRechnung.NET;
using pax.XRechnung.NET.Invoicing;
using pax.XRechnung.Pdf;

namespace pax.XRechnung.Mcp;

public sealed class InvoiceToolService(ArtifactStore store)
{
    public const int MaxInputBytes = 2 * 1024 * 1024;
    public const int MaxLines = 500;
    public const int MaxAdjustments = 100;
    public const int MaxXmlDepth = 64;
    private readonly SemaphoreSlim gate = new(1, 1);
    private static readonly UTF8Encoding Utf8 = new(false, true);
    public static JsonSerializerOptions JsonOptions { get; } = new()
    {
        PropertyNamingPolicy = JsonNamingPolicy.CamelCase,
        PropertyNameCaseInsensitive = true,
        UnmappedMemberHandling = JsonUnmappedMemberHandling.Disallow,
        WriteIndented = false,
        MaxDepth = 32
    };

    public async Task<InvoiceToolResponse> GenerateAsync(JsonElement invoice, CancellationToken cancellationToken)
    {
        cancellationToken.ThrowIfCancellationRequested();
        InvoiceInput? input;
        try
        {
            if (invoice.ValueKind != JsonValueKind.Object)
                return Failure("MCP-INPUT", "$", "Supply invoice as a structured JSON object.");
            if (Encoding.UTF8.GetByteCount(invoice.GetRawText()) > MaxInputBytes)
                return Failure("MCP-INPUT-LIMIT", "$", $"Invoice JSON must not exceed {MaxInputBytes} UTF-8 bytes.");
            if (DuplicateProperty(invoice, "$", out var duplicatePath))
                return Failure("MCP-DUPLICATE-PROPERTY", duplicatePath, "Supply each property once, including case-insensitive spellings.");
            input = invoice.Deserialize<InvoiceInput>(JsonOptions);
        }
        catch (JsonException exception)
        {
            return Failure("MCP-INPUT-JSON", exception.Path ?? "$", exception.Message);
        }
        catch (ArgumentException exception)
        {
            return Failure("MCP-INPUT-JSON", "$", exception.Message);
        }
        if (input?.Lines?.Count > MaxLines || input?.DocumentAdjustments?.Count > MaxAdjustments ||
            input?.Lines?.Any(line => line?.Adjustments?.Count > MaxAdjustments) == true)
            return Failure("MCP-INPUT-LIMIT", "$", $"Use at most {MaxLines} lines and {MaxAdjustments} adjustments per line or document.");

        await gate.WaitAsync(cancellationToken).ConfigureAwait(false);
        try
        {
            var generation = await Task.Run(() => InvoiceXmlGenerationService.Generate(input), cancellationToken).ConfigureAwait(false);
            cancellationToken.ThrowIfCancellationRequested();
            var data = GenerationReport(generation);
            if (!generation.IsValid)
                return new(true, data, Array.Empty<InvoiceArtifact>());

            var snapshot = generation.Invoice!;
            var pdf = await Task.Run(() => InvoicePdfRenderer.Render(snapshot), cancellationToken).ConfigureAwait(false);
            cancellationToken.ThrowIfCancellationRequested();
            var payloads = new ArtifactPayload[]
            {
                new("invoice.ubl.xml", "application/xml", Utf8.GetBytes(generation.UblXml!)),
                new("factur-x.xml", "text/xml", Utf8.GetBytes(generation.CiiXml!)),
                new("invoice.pdf", "application/pdf", pdf),
                new("validation-report.json", "application/json", JsonSerializer.SerializeToUtf8Bytes(data, JsonOptions)),
                new("snapshot.json", "application/json", JsonSerializer.SerializeToUtf8Bytes(snapshot, JsonOptions))
            };
            var artifacts = store.Publish(payloads, cancellationToken);
            data["artifacts"] = JsonSerializer.SerializeToNode(artifacts, JsonOptions);
            return new(false, data, artifacts);
        }
        catch (Exception exception) when (exception is not OperationCanceledException and not OutOfMemoryException)
        {
            return Failure("MCP-GENERATION-FAILED", "$", $"Generation failed before artifacts could be returned: {exception.Message}");
        }
        finally
        {
            gate.Release();
        }
    }

    public async Task<InvoiceToolResponse> ValidateAsync(string xml, CancellationToken cancellationToken)
    {
        cancellationToken.ThrowIfCancellationRequested();
        if (string.IsNullOrWhiteSpace(xml))
            return ValidationFailure("MCP-XML-REQUIRED", "Supply the invoice XML text.");
        if (Encoding.UTF8.GetByteCount(xml) > MaxInputBytes)
            return ValidationFailure("MCP-INPUT-LIMIT", $"XML must not exceed {MaxInputBytes} UTF-8 bytes.");

        xml = xml.TrimStart('\uFEFF');
        string format;
        try
        {
            using var reader = XmlReader.Create(new StringReader(xml), new XmlReaderSettings
            {
                DtdProcessing = DtdProcessing.Prohibit,
                XmlResolver = null,
                MaxCharactersInDocument = MaxInputBytes
            });
            XName? rootName = null;
            while (reader.Read())
            {
                cancellationToken.ThrowIfCancellationRequested();
                if (reader.Depth > MaxXmlDepth)
                    throw new XmlException($"Invoice XML exceeds the maximum nesting depth of {MaxXmlDepth}.");
                if (reader.NodeType == XmlNodeType.Element && reader.Depth == 0)
                    rootName = XName.Get(reader.LocalName, reader.NamespaceURI);
            }
            format = rootName switch
            {
                var name when name == XName.Get("Invoice", XmlInvoiceWriter.InvoiceSchema) => "UBL",
                var name when name == XName.Get("CrossIndustryInvoice", "urn:un:unece:uncefact:data:standard:CrossIndustryInvoice:100") => "CII",
                _ => "unsupported"
            };
            if (format == "unsupported")
                return ValidationFailure("MCP-XML-FORMAT", "Only XRechnung UBL Invoice and ZUGFeRD EN16931 CII XML are supported. Credit notes and PDF inputs are not supported.");
        }
        catch (XmlException exception)
        {
            return ValidationFailure("MCP-XML-PARSE", exception.Message);
        }

        await gate.WaitAsync(cancellationToken).ConfigureAwait(false);
        try
        {
            var validation = await Task.Run(() => format == "UBL"
                ? XmlInvoiceValidator.ValidateSchematron(xml).GetAwaiter().GetResult()
                : ZugferdXmlValidator.Validate(xml), cancellationToken).ConfigureAwait(false);
            cancellationToken.ThrowIfCancellationRequested();
            return new(!validation.IsValid, new JsonObject
            {
                ["success"] = validation.IsValid,
                ["isValid"] = validation.IsValid,
                ["format"] = format,
                ["validation"] = ValidationReport(validation)
            }, Array.Empty<InvoiceArtifact>());
        }
        finally
        {
            gate.Release();
        }
    }

    private static JsonObject GenerationReport(InvoiceXmlGenerationResult result) => new()
    {
        ["success"] = result.IsValid,
        ["invoiceNumber"] = result.Invoice?.Details.Number,
        ["totals"] = JsonSerializer.SerializeToNode(result.Invoice?.Totals, JsonOptions),
        ["vatBreakdown"] = JsonSerializer.SerializeToNode(result.Invoice?.VatBreakdown, JsonOptions),
        ["inputDiagnostics"] = JsonSerializer.SerializeToNode(result.InputDiagnostics, JsonOptions),
        ["validation"] = new JsonObject
        {
            ["ubl"] = result.UblValidation is null ? null : ValidationReport(result.UblValidation),
            ["cii"] = result.CiiValidation is null ? null : ValidationReport(result.CiiValidation)
        },
        ["pdfValidation"] = new JsonObject
        {
            ["status"] = result.IsValid ? "unverified" : "notGenerated",
            ["message"] = result.IsValid
                ? "PDF/A-3b is requested during rendering; independently validate each final PDF with veraPDF."
                : "No PDF is generated unless the invoice inputs and both XML formats validate."
        },
        ["artifacts"] = new JsonArray()
    };

    private static JsonObject ValidationReport(InvoiceValidationResult result) => new()
    {
        ["isValid"] = result.IsValid,
        ["error"] = result.Error,
        ["conformity"] = result.Conformity,
        ["evaluation"] = result.Evaluation,
        ["findings"] = JsonSerializer.SerializeToNode(result.Validations.Select(finding => new
        {
            finding.Code, finding.Path, finding.Message,
            severity = finding.RuleSeverity ?? finding.Severity.ToString().ToLowerInvariant()
        }), JsonOptions)
    };

    private static InvoiceToolResponse Failure(string code, string path, string message) => new(true, new JsonObject
    {
        ["success"] = false,
        ["inputDiagnostics"] = JsonSerializer.SerializeToNode(new[] { new InvoiceDiagnostic(code, path, message) }, JsonOptions),
        ["artifacts"] = new JsonArray()
    }, Array.Empty<InvoiceArtifact>());

    private static InvoiceToolResponse ValidationFailure(string code, string message) => new(true, new JsonObject
    {
        ["success"] = false,
        ["isValid"] = false,
        ["format"] = null,
        ["validation"] = new JsonObject
        {
            ["isValid"] = false,
            ["error"] = message,
            ["findings"] = JsonSerializer.SerializeToNode(new[] { new InvoiceDiagnostic(code, "$", message) }, JsonOptions)
        }
    }, Array.Empty<InvoiceArtifact>());

    private static bool DuplicateProperty(JsonElement element, string path, out string duplicatePath, int depth = 0)
    {
        if (depth > 32)
            throw new JsonException("Invoice JSON exceeds the maximum nesting depth of 32.", path, null, null);
        if (element.ValueKind == JsonValueKind.Object)
        {
            var names = new HashSet<string>(StringComparer.OrdinalIgnoreCase);
            foreach (var property in element.EnumerateObject())
            {
                var childPath = path + "." + property.Name;
                if (!names.Add(property.Name))
                {
                    duplicatePath = childPath;
                    return true;
                }
                if (DuplicateProperty(property.Value, childPath, out duplicatePath, depth + 1))
                    return true;
            }
        }
        else if (element.ValueKind == JsonValueKind.Array)
        {
            var index = 0;
            foreach (var item in element.EnumerateArray())
            {
                if (DuplicateProperty(item, $"{path}[{index++}]", out duplicatePath, depth + 1))
                    return true;
            }
        }
        duplicatePath = string.Empty;
        return false;
    }
}
