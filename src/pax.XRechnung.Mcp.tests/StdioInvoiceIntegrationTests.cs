using System.Collections.Concurrent;
using System.Diagnostics;
using System.Text;
using System.Text.Json;
using System.Text.Json.Nodes;
using System.Xml.Linq;
using Microsoft.VisualStudio.TestTools.UnitTesting;
using ModelContextProtocol;
using ModelContextProtocol.Client;
using ModelContextProtocol.Protocol;
using pax.XRechnung.CII;
using pax.XRechnung.NET;
using pax.XRechnung.NET.tests;

namespace pax.XRechnung.Mcp.tests;

[TestClass]
public sealed class StdioInvoiceIntegrationTests
{
    public TestContext TestContext { get; set; } = null!;

    private static StdioClientTransport CreateTransport(string directory, Action<string> onError) =>
        new(new StdioClientTransportOptions
        {
            Command = "dotnet",
            Arguments = [McpTestSupport.HostAssembly(), "--output-directory", directory],
            Name = "invoice-integration-test",
            WorkingDirectory = McpTestSupport.RepositoryRoot(),
            ShutdownTimeout = TimeSpan.FromSeconds(10),
            StandardErrorLines = onError
        });

    [TestMethod]
    public async Task Legacy_license_option_warns_on_stderr_and_still_starts()
    {
        using var timeout = new CancellationTokenSource(TimeSpan.FromMinutes(1));
        var errors = new ConcurrentQueue<string>();
        var transport = new StdioClientTransport(new StdioClientTransportOptions
        {
            Command = "dotnet",
            Arguments = [McpTestSupport.HostAssembly(), "--output-directory",
                McpTestSupport.CreateOutputDirectory("legacy-license"), "--questpdf-license", "Community"],
            StandardErrorLines = errors.Enqueue
        });
        await using var client = await McpClient.CreateAsync(transport, cancellationToken: timeout.Token);
        Assert.IsTrue(errors.Any(line => line.Contains("--questpdf-license is deprecated and ignored", StringComparison.Ordinal)));
    }

    [TestMethod]
    public async Task Validate_invoice_reports_ubl_payment_postcode_and_endpoint_errors_over_stdio()
    {
        using var timeout = new CancellationTokenSource(TimeSpan.FromMinutes(3));
        var token = timeout.Token;
        var transport = CreateTransport(McpTestSupport.CreateOutputDirectory("ubl-validation"), line => TestContext.WriteLine(line));
        await using var client = await McpClient.CreateAsync(transport, cancellationToken: token);
        var invoice = XDocument.Load(Path.Combine(McpTestSupport.RepositoryRoot(), "src", "pax.XRechnung.NET.tests",
            "Resources", "standard", "02.01a-INVOICE_ubl.xml"));
        await AssertValidates(client, invoice.ToString(), "UBL", token);
        XNamespace cac = XmlInvoiceWriter.CommonAggregateComponents;
        XNamespace cbc = XmlInvoiceWriter.CommonBasicComponents;

        var missingTerms = new XDocument(invoice);
        missingTerms.Root!.Element(cbc + "DueDate")!.Remove();
        missingTerms.Root.Element(cac + "PaymentTerms")!.Remove();
        await AssertFinding(missingTerms, "BR-CO-25", "/ubl:Invoice");

        var delivery = new XDocument(invoice);
        delivery.Descendants(cac + "DeliveryLocation").Descendants(cbc + "PostalZone").Single().Value = "???";
        await AssertFinding(delivery, "BR-DE-12", "/ubl:Invoice/cac:Delivery/cac:DeliveryLocation/cac:Address/cbc:PostalZone");

        foreach (var party in new[] { "AccountingSupplierParty", "AccountingCustomerParty" })
        {
            var invalidEmail = new XDocument(invoice);
            invalidEmail.Descendants(cac + party).Descendants(cbc + "EndpointID").Single().Value = "Example GmbH";
            await AssertFinding(invalidEmail, "INV-EMAIL", $"/ubl:Invoice/cac:{party}/cac:Party/cbc:EndpointID");
        }

        async Task AssertFinding(XDocument xml, string code, string path)
        {
            var result = await Validate(client, xml.ToString(), token);
            var data = Data(result);
            Assert.IsTrue(result.IsError == true, code);
            Assert.IsFalse(data["isValid"]!.GetValue<bool>());
            Assert.AreEqual("UBL", data["format"]!.GetValue<string>());
            var findings = data["validation"]!["findings"]!.AsArray();
            Assert.IsTrue(findings.Any(f => f?["code"]?.GetValue<string>() == code &&
                f["path"]?.GetValue<string>() == path && f["severity"]?.GetValue<string>() == "error"),
                data.ToJsonString());
        }
    }

    [TestMethod]
    public async Task Official_client_generates_validates_and_reads_artifacts_over_stdio()
    {
        using var timeout = new CancellationTokenSource(TimeSpan.FromMinutes(3));
        var token = timeout.Token;
        var directory = McpTestSupport.CreateOutputDirectory("stdio");
        var errors = new ConcurrentQueue<string>();
        var transport = CreateTransport(directory, errors.Enqueue);
        await using var client = await McpClient.CreateAsync(transport, cancellationToken: token);
        try
        {
            var tools = await client.ListToolsAsync(cancellationToken: token);
            CollectionAssert.AreEquivalent(new[] { "generate_invoice", "validate_invoice" }, tools.Select(t => t.Name).ToArray());
            AssertInvoiceSchema(tools.Single(t => t.Name == "generate_invoice").JsonSchema);
            var validateSchema = tools.Single(t => t.Name == "validate_invoice").JsonSchema;
            Assert.AreEqual("string", validateSchema.GetProperty("properties").GetProperty("xml").GetProperty("type").GetString());

            var input = McpTestSupport.Sample();
            input.Remove("number");
            var missingNumber = await Generate(client, input, token);
            Assert.IsTrue(missingNumber.IsError == true);
            McpTestSupport.AssertDiagnostic(Data(missingNumber), "INV-REQUIRED", "Number");
            Assert.IsEmpty(await client.ListResourcesAsync(cancellationToken: token));

            input["number"] = RichInvoiceSamples.MixedVat().Number;
            input["lines"]![0]!["vat"]!["categoryCode"] = "AE";
            var unsupportedVat = await Generate(client, input, token);
            Assert.IsTrue(unsupportedVat.IsError == true);
            McpTestSupport.AssertDiagnostic(Data(unsupportedVat), "INV-UNSUPPORTED-VAT", "Lines[0].Vat");
            Assert.IsEmpty(await client.ListResourcesAsync(cancellationToken: token));

            input["lines"]![0]!["vat"]!["categoryCode"] = "S";
            input["inventedField"] = true;
            var unknownField = await Generate(client, input, token);
            Assert.IsTrue(unknownField.IsError == true);
            StringAssert.Contains(Data(unknownField).ToJsonString(), "inventedField");
            input.Remove("inventedField");

            var direct = InvoiceXmlGenerationService.Generate(RichInvoiceSamples.MixedVat());
            Assert.IsTrue(direct.IsValid);
            var generated = await Generate(client, input, token);
            Assert.IsFalse(generated.IsError == true, Data(generated).ToJsonString());
            var data = Data(generated);
            Assert.IsTrue(data["success"]!.GetValue<bool>());
            Assert.IsTrue(JsonNode.DeepEquals(JsonSerializer.SerializeToNode(direct.Invoice!.Totals, McpTestSupport.JsonOptions), data["totals"]));
            Assert.IsTrue(JsonNode.DeepEquals(JsonSerializer.SerializeToNode(direct.Invoice.VatBreakdown, McpTestSupport.JsonOptions), data["vatBreakdown"]));

            var artifacts = JsonSerializer.Deserialize<InvoiceArtifact[]>(data["artifacts"]!.ToJsonString(), McpTestSupport.JsonOptions)!;
            CollectionAssert.AreEquivalent(new[] { "invoice.ubl.xml", "factur-x.xml", "invoice.pdf", "validation-report.json", "snapshot.json" },
                artifacts.Select(a => a.Name).ToArray());
            Assert.AreEqual(artifacts.Length, generated.Content.OfType<ResourceLinkBlock>().Count());
            var bytesByName = new Dictionary<string, byte[]>(StringComparer.Ordinal);
            foreach (var artifact in artifacts)
            {
                var resource = await client.ReadResourceAsync(artifact.Uri, cancellationToken: token);
                Assert.HasCount(1, resource.Contents);
                var contents = resource.Contents[0];
                Assert.AreEqual(artifact.Uri, contents.Uri);
                Assert.AreEqual(artifact.MimeType, contents.MimeType);
                var bytes = contents switch
                {
                    TextResourceContents text => Encoding.UTF8.GetBytes(text.Text),
                    BlobResourceContents blob => blob.DecodedData.ToArray(),
                    _ => throw new AssertFailedException("Unexpected MCP resource content type.")
                };
                Assert.AreEqual(artifact.SizeBytes, (long)bytes.Length);
                Assert.AreEqual(artifact.Sha256.ToUpperInvariant(), McpTestSupport.Hash(bytes));
                CollectionAssert.AreEqual(File.ReadAllBytes(artifact.LocalPath), bytes);
                Assert.IsTrue(Path.GetFullPath(artifact.LocalPath).StartsWith(Path.GetFullPath(directory) + Path.DirectorySeparatorChar,
                    StringComparison.OrdinalIgnoreCase));
                bytesByName.Add(artifact.Name, bytes);
            }
            Assert.AreEqual(direct.UblXml, Encoding.UTF8.GetString(bytesByName["invoice.ubl.xml"]));
            Assert.AreEqual(direct.CiiXml, Encoding.UTF8.GetString(bytesByName["factur-x.xml"]));
            Assert.IsTrue(bytesByName["invoice.pdf"].AsSpan().StartsWith("%PDF-"u8));
            CollectionAssert.AreEqual(bytesByName["factur-x.xml"], Pdf.InvoicePdfRenderer.ExtractInvoice(bytesByName["invoice.pdf"]));
            var resources = await client.ListResourcesAsync(cancellationToken: token);
            CollectionAssert.AreEquivalent(artifacts.Select(a => a.Uri).ToArray(), resources.Select(r => r.Uri).ToArray());

            await AssertValidates(client, direct.UblXml!, "UBL", token);
            await AssertValidates(client, direct.CiiXml!, "CII", token);
            var invalidCii = XDocument.Parse(direct.CiiXml!);
            invalidCii.Descendants(XName.Get("DuePayableAmount", "urn:un:unece:uncefact:data:standard:ReusableAggregateBusinessInformationEntity:100"))
                .Single().Value = "1.00";
            var invalidResult = await Validate(client, invalidCii.ToString(), token);
            Assert.IsTrue(invalidResult.IsError == true);
            var findings = Data(invalidResult)["validation"]!["findings"]!.AsArray();
            Assert.IsTrue(findings.Any(f => f?["code"]?.GetValue<string>() == "FX-SCH-A-000122" &&
                !string.IsNullOrWhiteSpace(f["path"]?.GetValue<string>()) && f["severity"]?.GetValue<string>() == "error"),
                Data(invalidResult).ToJsonString());

            foreach (var invalidXml in new[]
            {
                "<Invoice>",
                "<notAnInvoice />",
                "<!DOCTYPE Invoice [<!ENTITY local 'must not expand'>]><Invoice>&local;</Invoice>"
            })
            {
                var result = await Validate(client, invalidXml, token);
                Assert.IsTrue(result.IsError == true, invalidXml);
                Assert.IsFalse(Data(result)["isValid"]!.GetValue<bool>());
                Assert.IsNotEmpty(Data(result)["validation"]!["findings"]!.AsArray());
            }

            foreach (var uri in new[]
            {
                "file:///etc/passwd", "invoice://unregistered/../invoice.ubl.xml",
                artifacts[0].Uri + "/../../outside.xml", "invoice://unregistered/%2e%2e/invoice.ubl.xml"
            })
                await Assert.ThrowsAsync<McpException>(async () => await client.ReadResourceAsync(uri, cancellationToken: token));

            // Same invoice number must create a new generation directory and leave every old byte intact.
            var regenerated = await Generate(client, input, token);
            Assert.IsFalse(regenerated.IsError == true, Data(regenerated).ToJsonString());
            var secondArtifacts = JsonSerializer.Deserialize<InvoiceArtifact[]>(Data(regenerated)["artifacts"]!.ToJsonString(), McpTestSupport.JsonOptions)!;
            Assert.IsFalse(artifacts.Select(a => a.Uri).Intersect(secondArtifacts.Select(a => a.Uri), StringComparer.Ordinal).Any());
            Assert.IsFalse(artifacts.Select(a => a.LocalPath).Intersect(secondArtifacts.Select(a => a.LocalPath), StringComparer.Ordinal).Any());
            foreach (var artifact in artifacts)
                CollectionAssert.AreEqual(bytesByName[artifact.Name], File.ReadAllBytes(artifact.LocalPath));
            Assert.HasCount(artifacts.Length + secondArtifacts.Length, await client.ListResourcesAsync(cancellationToken: token));

            await File.WriteAllTextAsync(Path.Combine(directory, "protocol-result.json"), data.ToJsonString(new JsonSerializerOptions { WriteIndented = true }), token);
            TestContext.WriteLine("MCP integration artifacts: " + directory);
        }
        finally
        {
            if (!errors.IsEmpty)
                TestContext.WriteLine("Host stderr:\n" + string.Join(Environment.NewLine, errors));
        }
    }

    [TestMethod]
    public async Task Host_exits_cleanly_on_stdin_eof_without_writing_nonprotocol_stdout()
    {
        using var timeout = new CancellationTokenSource(TimeSpan.FromSeconds(20));
        var start = new ProcessStartInfo("dotnet")
        {
            RedirectStandardInput = true,
            RedirectStandardOutput = true,
            RedirectStandardError = true,
            UseShellExecute = false,
            CreateNoWindow = true
        };
        start.ArgumentList.Add(McpTestSupport.HostAssembly());
        start.ArgumentList.Add("--output-directory");
        start.ArgumentList.Add(McpTestSupport.CreateOutputDirectory("eof"));
        using var process = Process.Start(start)!;
        try
        {
            var stdout = process.StandardOutput.ReadToEndAsync(timeout.Token);
            var stderr = process.StandardError.ReadToEndAsync(timeout.Token);
            process.StandardInput.Close();
            await process.WaitForExitAsync(timeout.Token);
            Assert.AreEqual(0, process.ExitCode, await stderr);
            Assert.AreEqual(string.Empty, await stdout, "stdout is reserved for MCP JSON-RPC.");
        }
        finally
        {
            if (!process.HasExited)
                process.Kill(entireProcessTree: true);
        }
    }

    private static void AssertInvoiceSchema(JsonElement schema)
    {
        var invoice = schema.GetProperty("properties").GetProperty("invoice");
        Assert.AreEqual("object", invoice.GetProperty("type").GetString());
        Assert.IsFalse(invoice.GetProperty("additionalProperties").GetBoolean());
        var properties = invoice.GetProperty("properties");
        foreach (var property in new[] { "number", "issueDate", "dueDate", "currencyCode", "buyerReference", "seller", "buyer", "payment", "lines", "documentAdjustments" })
            Assert.IsTrue(properties.TryGetProperty(property, out _), "Missing input schema property: " + property);
        Assert.IsTrue(properties.GetProperty("seller").GetProperty("properties").TryGetProperty("endpointSchemeId", out _));
        var line = properties.GetProperty("lines").GetProperty("items");
        Assert.IsTrue(line.GetProperty("properties").TryGetProperty("adjustments", out _));
        Assert.IsTrue(line.GetProperty("properties").GetProperty("vat").GetProperty("properties").TryGetProperty("categoryCode", out _));
    }

    private static Task<CallToolResult> Generate(McpClient client, JsonObject invoice, CancellationToken token) =>
        client.CallToolAsync("generate_invoice", new Dictionary<string, object?> { ["invoice"] = McpTestSupport.Element(invoice) }, cancellationToken: token).AsTask();

    private static Task<CallToolResult> Validate(McpClient client, string xml, CancellationToken token) =>
        client.CallToolAsync("validate_invoice", new Dictionary<string, object?> { ["xml"] = xml }, cancellationToken: token).AsTask();

    private static JsonObject Data(CallToolResult result)
    {
        Assert.IsNotNull(result.StructuredContent, "Tools must expose structured JSON results, including errors.");
        return JsonNode.Parse(JsonSerializer.Serialize(result.StructuredContent))!.AsObject();
    }

    private static async Task AssertValidates(McpClient client, string xml, string format, CancellationToken token)
    {
        var result = await Validate(client, xml, token);
        Assert.IsFalse(result.IsError == true, Data(result).ToJsonString());
        Assert.IsTrue(Data(result)["isValid"]!.GetValue<bool>());
        Assert.AreEqual(format, Data(result)["format"]!.GetValue<string>());
    }
}
