using System.Text;
using System.Text.Json;
using System.Text.Json.Nodes;
using System.Text.Json.Schema;
using System.Text.Json.Serialization;
using System.Text.Json.Serialization.Metadata;
using ModelContextProtocol;
using ModelContextProtocol.Protocol;
using ModelContextProtocol.Server;
using pax.XRechnung.NET.Invoicing;

namespace pax.XRechnung.Mcp;

internal sealed class McpEndpoint(InvoiceToolService service, ArtifactStore store)
{
    private static readonly JsonElement GenerateInputSchema = CreateGenerateInputSchema();
    private static readonly JsonElement ValidateInputSchema = JsonSerializer.SerializeToElement(new JsonObject
    {
        ["type"] = "object",
        ["properties"] = new JsonObject
        {
            ["xml"] = new JsonObject
            {
                ["type"] = "string",
                ["description"] = "Complete UBL Invoice or CII CrossIndustryInvoice XML text. Local paths and URLs are not accepted."
            }
        },
        ["required"] = new JsonArray("xml"),
        ["additionalProperties"] = false
    });

    public ValueTask<ListToolsResult> ListToolsAsync(RequestContext<ListToolsRequestParams> request, CancellationToken cancellationToken)
    {
        cancellationToken.ThrowIfCancellationRequested();
        return ValueTask.FromResult(new ListToolsResult
        {
            Tools =
            [
                new Tool
                {
                    Name = "generate_invoice",
                    Title = "Generate invoice",
                    Description = "Calculate an ordinary, positive invoice and generate validated XRechnung UBL and ZUGFeRD/Factur-X EN16931 CII XML, a PDF/A-3 invoice with embedded CII, and a validation report. Accepts business inputs only: totals are calculated. Supports one currency, category S positive VAT rates, credit transfer (30), and fixed-amount allowances/charges. Every call writes a new set of local artifacts; returns their resource URIs, paths, SHA-256 hashes, totals, and diagnostics.",
                    InputSchema = GenerateInputSchema,
                    Annotations = new ToolAnnotations
                    {
                        ReadOnlyHint = false,
                        DestructiveHint = false,
                        IdempotentHint = false,
                        OpenWorldHint = false
                    }
                },
                new Tool
                {
                    Name = "validate_invoice",
                    Title = "Validate invoice XML",
                    Description = "Validate supplied UBL Invoice XML against the bundled XRechnung rules, or CII CrossIndustryInvoice XML against ZUGFeRD/Factur-X EN16931 rules. Returns format, validity, and diagnostics. Reads no caller-selected files and writes no artifacts.",
                    InputSchema = ValidateInputSchema,
                    Annotations = new ToolAnnotations
                    {
                        ReadOnlyHint = true,
                        DestructiveHint = false,
                        IdempotentHint = true,
                        OpenWorldHint = false
                    }
                }
            ]
        });
    }

    public async ValueTask<CallToolResult> CallToolAsync(RequestContext<CallToolRequestParams> request, CancellationToken cancellationToken)
    {
        cancellationToken.ThrowIfCancellationRequested();
        var parameters = request.Params;
        var parameterName = parameters.Name switch
        {
            "generate_invoice" => "invoice",
            "validate_invoice" => "xml",
            _ => throw new McpProtocolException("Unknown tool.", McpErrorCode.InvalidParams)
        };
        var expectedKind = parameterName == "invoice" ? JsonValueKind.Object : JsonValueKind.String;
        if (parameters.Arguments is not { Count: 1 } arguments ||
            !arguments.TryGetValue(parameterName, out var value) || value.ValueKind != expectedKind)
        {
            return ArgumentError(parameterName, expectedKind == JsonValueKind.Object ? "object" : "string");
        }

        var response = parameters.Name == "generate_invoice"
            ? await service.GenerateAsync(value, cancellationToken)
            : await service.ValidateAsync(value.GetString()!, cancellationToken);
        return ToCallToolResult(response);
    }

    public ValueTask<ListResourcesResult> ListResourcesAsync(RequestContext<ListResourcesRequestParams> request, CancellationToken cancellationToken)
    {
        cancellationToken.ThrowIfCancellationRequested();
        return ValueTask.FromResult(new ListResourcesResult
        {
            Resources = store.List().Select(artifact => new Resource
            {
                Uri = artifact.Uri,
                Name = artifact.Name,
                MimeType = artifact.MimeType,
                Size = artifact.SizeBytes,
                Description = $"Generated invoice artifact. SHA-256: {artifact.Sha256}"
            }).ToList()
        });
    }

    public ValueTask<ReadResourceResult> ReadResourceAsync(RequestContext<ReadResourceRequestParams> request, CancellationToken cancellationToken)
    {
        cancellationToken.ThrowIfCancellationRequested();
        try
        {
            var (artifact, bytes) = store.Read(request.Params.Uri);
            ResourceContents contents = artifact.MimeType is "application/xml" or "application/json" or "text/xml"
                ? new TextResourceContents
                {
                    Uri = artifact.Uri,
                    MimeType = artifact.MimeType,
                    Text = Encoding.UTF8.GetString(bytes)
                }
                : BlobResourceContents.FromBytes(bytes, artifact.Uri, artifact.MimeType);
            return ValueTask.FromResult(new ReadResourceResult { Contents = [contents] });
        }
        catch (FileNotFoundException)
        {
            throw new McpProtocolException("Unknown artifact resource URI.", McpErrorCode.InvalidParams);
        }
        catch (IOException)
        {
            throw new McpProtocolException("The registered artifact is unavailable or has changed.", McpErrorCode.InternalError);
        }
        catch (InvalidDataException)
        {
            throw new McpProtocolException("The registered artifact is unavailable or has changed.", McpErrorCode.InternalError);
        }
        catch (UnauthorizedAccessException)
        {
            throw new McpProtocolException("The registered artifact cannot be read.", McpErrorCode.InternalError);
        }
    }

    private static CallToolResult ToCallToolResult(InvoiceToolResponse response)
    {
        var result = new CallToolResult
        {
            IsError = response.IsError,
            StructuredContent = JsonSerializer.SerializeToElement(response.Data),
            Content = [new TextContentBlock { Text = response.Data.ToJsonString() }]
        };
        foreach (var artifact in response.Artifacts)
        {
            result.Content.Add(new ResourceLinkBlock
            {
                Uri = artifact.Uri,
                Name = artifact.Name,
                MimeType = artifact.MimeType,
                Size = artifact.SizeBytes,
                Description = $"Generated invoice artifact. SHA-256: {artifact.Sha256}"
            });
        }
        return result;
    }

    private static CallToolResult ArgumentError(string parameterName, string type) => ToCallToolResult(new InvoiceToolResponse(
        true,
        new JsonObject
        {
            ["success"] = false,
            ["diagnostics"] = new JsonArray(new JsonObject
            {
                ["code"] = "MCP-ARGUMENT",
                ["severity"] = "error",
                ["path"] = parameterName,
                ["message"] = $"Provide exactly one argument, '{parameterName}', as a JSON {type}."
            })
        },
        []));

    private static JsonElement CreateGenerateInputSchema()
    {
        var options = new JsonSerializerOptions(InvoiceToolService.JsonOptions)
        {
            TypeInfoResolver = new DefaultJsonTypeInfoResolver(),
            UnmappedMemberHandling = JsonUnmappedMemberHandling.Disallow,
            NumberHandling = JsonNumberHandling.Strict
        };
        var invoiceSchema = options.GetJsonSchemaAsNode(typeof(InvoiceInput), new JsonSchemaExporterOptions
        {
            TreatNullObliviousAsNonNullable = true
        });
        // Exporter references are relative to its root; the tool wraps that root in "invoice".
        RebaseReferences(invoiceSchema);
        invoiceSchema["type"] = "object";
        invoiceSchema["required"] = new JsonArray("number", "issueDate", "dueDate", "currencyCode", "buyerReference", "seller", "buyer", "payment", "lines");
        invoiceSchema["description"] = "Invoice business inputs. Dates use YYYY-MM-DD. Currency and country codes are ISO codes. Supply explicit VAT category S and a positive rate on every line and document adjustment. Seller VAT ID, name/email/phone contact, and both parties' electronic addresses are required. Quantities must be positive; unit prices nonnegative. No precomputed totals or unknown fields are accepted.";
        return JsonSerializer.SerializeToElement(new JsonObject
        {
            ["type"] = "object",
            ["properties"] = new JsonObject { ["invoice"] = invoiceSchema },
            ["required"] = new JsonArray("invoice"),
            ["additionalProperties"] = false
        });
    }

    private static void RebaseReferences(JsonNode? node)
    {
        if (node is JsonObject objectNode)
        {
            if (objectNode["$ref"] is JsonValue reference && reference.TryGetValue<string>(out var value) && value.StartsWith('#'))
                objectNode["$ref"] = "#/properties/invoice" + value[1..];
            foreach (var property in objectNode)
                RebaseReferences(property.Value);
        }
        else if (node is JsonArray array)
        {
            foreach (var item in array)
                RebaseReferences(item);
        }
    }
}
