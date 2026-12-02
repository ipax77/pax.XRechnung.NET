using System.Text;
using System.Text.Json;
using System.Text.Json.Nodes;
using Microsoft.VisualStudio.TestTools.UnitTesting;
using pax.XRechnung.CII;
using pax.XRechnung.NET.tests;
using QuestPDF.Infrastructure;

namespace pax.XRechnung.Mcp.tests;

[TestClass]
public sealed class InvoiceToolServiceTests
{
    [TestMethod]
    [DataRow("null")]
    [DataRow("[]")]
    [DataRow("42")]
    [DataRow("\"invoice\"")]
    public async Task Generate_rejects_nonobject_input_without_creating_artifacts(string json)
    {
        var directory = McpTestSupport.CreateOutputDirectory("invalid-shape");
        var store = new ArtifactStore(directory);
        var response = await new InvoiceToolService(store).GenerateAsync(
            McpTestSupport.Element(JsonNode.Parse(json)), CancellationToken.None);

        Assert.IsTrue(response.IsError);
        McpTestSupport.AssertError(response.Data);
        Assert.IsEmpty(response.Artifacts);
        Assert.IsEmpty(store.List());
        Assert.IsEmpty(Directory.GetFiles(directory, "*", SearchOption.AllDirectories));
    }

    [TestMethod]
    [DataRow("root")]
    [DataRow("seller")]
    [DataRow("line")]
    [DataRow("vat")]
    public async Task Generate_rejects_unknown_fields_at_each_model_level(string level)
    {
        var input = McpTestSupport.Sample();
        var target = level switch
        {
            "seller" => input["seller"]!.AsObject(),
            "line" => input["lines"]![0]!.AsObject(),
            "vat" => input["lines"]![0]!["vat"]!.AsObject(),
            _ => input
        };
        target["inventedField"] = "ignored fields would conceal agent mistakes";
        var store = new ArtifactStore(McpTestSupport.CreateOutputDirectory("unknown-field"));
        var response = await new InvoiceToolService(store).GenerateAsync(McpTestSupport.Element(input), CancellationToken.None);

        Assert.IsTrue(response.IsError, response.Data.ToJsonString());
        McpTestSupport.AssertError(response.Data);
        Assert.IsEmpty(response.Artifacts);
        Assert.IsEmpty(store.List());
        StringAssert.Contains(response.Data.ToJsonString(), "inventedField");
    }

    [TestMethod]
    [DataRow("root", "$.Number")]
    [DataRow("seller", "$.seller.name")]
    public async Task Generate_rejects_case_colliding_json_properties(string level, string path)
    {
        // Build raw JSON so a case-insensitive JsonObject cannot replace the original field.
        var json = McpTestSupport.Sample().ToJsonString();
        json = level == "root"
            ? json.Insert(json.Length - 1, ",\"Number\":\"conflicting invoice number\"")
            : json.Replace("\"seller\":{", "\"seller\":{\"Name\":\"conflicting seller name\",", StringComparison.Ordinal);
        using var input = JsonDocument.Parse(json);
        var store = new ArtifactStore(McpTestSupport.CreateOutputDirectory("duplicate-field"));
        var response = await new InvoiceToolService(store).GenerateAsync(input.RootElement, CancellationToken.None);

        Assert.IsTrue(response.IsError, response.Data.ToJsonString());
        McpTestSupport.AssertDiagnostic(response.Data, "MCP-DUPLICATE-PROPERTY", path);
        Assert.IsEmpty(response.Artifacts);
        Assert.IsEmpty(store.List());
    }

    [TestMethod]
    public async Task Validate_accepts_bom_prefixed_ubl_and_cii()
    {
        var generated = InvoiceXmlGenerationService.Generate(RichInvoiceSamples.MixedVat());
        Assert.IsTrue(generated.IsValid);
        var store = new ArtifactStore(McpTestSupport.CreateOutputDirectory("bom-xml"));
        var service = new InvoiceToolService(store);

        foreach (var (format, xml) in new[] { ("UBL", generated.UblXml), ("CII", generated.CiiXml) })
        {
            var response = await service.ValidateAsync("\uFEFF" + xml, CancellationToken.None);
            Assert.IsFalse(response.IsError, response.Data.ToJsonString());
            Assert.IsTrue(response.Data["isValid"]!.GetValue<bool>());
            Assert.AreEqual(format, response.Data["format"]!.GetValue<string>());
            Assert.IsEmpty(response.Artifacts);
        }
        Assert.IsEmpty(store.List());
    }

    [TestMethod]
    public async Task Validate_rejects_xml_nested_beyond_64_levels()
    {
        var xml = "<Invoice xmlns=\"urn:oasis:names:specification:ubl:schema:xsd:Invoice-2\">" +
            string.Concat(Enumerable.Repeat("<nested>", 65)) +
            string.Concat(Enumerable.Repeat("</nested>", 65)) + "</Invoice>";
        var store = new ArtifactStore(McpTestSupport.CreateOutputDirectory("deep-xml"));
        var response = await new InvoiceToolService(store).ValidateAsync(xml, CancellationToken.None);

        Assert.IsTrue(response.IsError);
        Assert.IsFalse(response.Data["isValid"]!.GetValue<bool>());
        var finding = response.Data["validation"]!["findings"]!.AsArray().Single()!;
        Assert.AreEqual("MCP-XML-PARSE", finding["code"]!.GetValue<string>());
        StringAssert.Contains(finding["message"]!.GetValue<string>(), "nesting depth");
        Assert.IsEmpty(response.Artifacts);
        Assert.IsEmpty(store.List());
    }

    [TestMethod]
    [DataRow("seller")]
    [DataRow("buyer")]
    [DataRow("payment")]
    [DataRow("lines")]
    public async Task Generate_reports_null_model_members_as_tool_errors(string property)
    {
        var input = McpTestSupport.Sample();
        input[property] = null;
        var store = new ArtifactStore(McpTestSupport.CreateOutputDirectory("null-member"));
        var response = await new InvoiceToolService(store).GenerateAsync(McpTestSupport.Element(input), CancellationToken.None);

        Assert.IsTrue(response.IsError, response.Data.ToJsonString());
        McpTestSupport.AssertError(response.Data);
        Assert.IsEmpty(response.Artifacts);
        Assert.IsEmpty(store.List());
    }

    [TestMethod]
    public async Task Generate_withholds_artifacts_when_xml_business_validation_fails()
    {
        var input = McpTestSupport.Sample();
        input["seller"]!["vatId"] = "ZZ123456789";
        var directory = McpTestSupport.CreateOutputDirectory("invalid-xml");
        var store = new ArtifactStore(directory);
        var response = await new InvoiceToolService(store).GenerateAsync(McpTestSupport.Element(input), CancellationToken.None);

        Assert.IsTrue(response.IsError, response.Data.ToJsonString());
        StringAssert.Contains(response.Data.ToJsonString(), "BR-CO-09");
        Assert.IsEmpty(response.Artifacts);
        Assert.IsEmpty(store.List());
        Assert.IsEmpty(Directory.GetFiles(directory, "*", SearchOption.AllDirectories));
    }

    [TestMethod]
    public async Task Artifact_store_detects_changed_content_and_does_not_import_previous_outputs()
    {
        QuestPDF.Settings.License = LicenseType.Community;
        var directory = McpTestSupport.CreateOutputDirectory("artifact-integrity");
        var store = new ArtifactStore(directory);
        var response = await new InvoiceToolService(store).GenerateAsync(McpTestSupport.Element(McpTestSupport.Sample()), CancellationToken.None);
        Assert.IsFalse(response.IsError, response.Data.ToJsonString());
        var artifact = response.Artifacts.Single(a => a.Name == "invoice.ubl.xml");
        var original = store.Read(artifact.Uri);
        CollectionAssert.AreEqual(File.ReadAllBytes(artifact.LocalPath), original.Bytes);

        // Same byte count still fails: the registry checks the bytes, not just file length.
        var changed = original.Bytes.ToArray();
        changed[^1] ^= 1;
        File.WriteAllBytes(artifact.LocalPath, changed);
        Assert.ThrowsExactly<InvalidDataException>(() => store.Read(artifact.Uri));

        var restartedStore = new ArtifactStore(directory);
        Assert.IsEmpty(restartedStore.List());
        Assert.ThrowsExactly<FileNotFoundException>(() => restartedStore.Read(artifact.Uri));
    }

    [TestMethod]
    [DataRow("file:///etc/passwd")]
    [DataRow("invoice://unregistered/../invoice.ubl.xml")]
    [DataRow("invoice://unregistered/%2e%2e/invoice.ubl.xml")]
    public void Artifact_store_rejects_unregistered_and_traversal_uris(string uri)
    {
        var directory = McpTestSupport.CreateOutputDirectory("resource-scope");
        File.WriteAllText(Path.Combine(directory, "invoice.ubl.xml"), "not a registered artifact", Encoding.UTF8);
        var store = new ArtifactStore(directory);
        Assert.ThrowsExactly<FileNotFoundException>(() => store.Read(uri));
    }
}
