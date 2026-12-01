using System.Security.Cryptography;
using System.Text.Json;
using System.Text.Json.Nodes;
using Microsoft.VisualStudio.TestTools.UnitTesting;
using pax.XRechnung.NET.tests;

[assembly: DoNotParallelize]

namespace pax.XRechnung.Mcp.tests;

internal static class McpTestSupport
{
    internal static readonly JsonSerializerOptions JsonOptions = new(JsonSerializerDefaults.Web);

    internal static JsonObject Sample() =>
        JsonSerializer.SerializeToNode(RichInvoiceSamples.MixedVat(), JsonOptions)!.AsObject();

    internal static JsonElement Element(JsonNode? value) =>
        JsonSerializer.SerializeToElement(value, JsonOptions);

    internal static string Hash(byte[] bytes) => Convert.ToHexString(SHA256.HashData(bytes));

    internal static string CreateOutputDirectory(string purpose)
    {
        var path = Path.Combine(RepositoryRoot(), "artifacts", "mcp-tests", purpose + "-" + Guid.NewGuid().ToString("N"));
        Directory.CreateDirectory(path);
        return path;
    }

    internal static string RepositoryRoot()
    {
        for (var directory = new DirectoryInfo(AppContext.BaseDirectory); directory is not null; directory = directory.Parent)
            if (File.Exists(Path.Combine(directory.FullName, "pax.XRechnung.NET.sln")))
                return directory.FullName;
        throw new DirectoryNotFoundException("Cannot locate the repository containing the MCP host.");
    }

    internal static string HostAssembly()
    {
        // ProjectReference builds the executable before these tests. Launch its own output so its
        // runtimeconfig, dependencies and native PDF assets resolve just as for a local MCP client.
        var testOutput = new DirectoryInfo(AppContext.BaseDirectory);
        var configuration = testOutput.Parent!.Name;
        var path = Path.Combine(RepositoryRoot(), "src", "pax.XRechnung.Mcp", "bin", configuration,
            "net10.0", "pax.XRechnung.Mcp.dll");
        Assert.IsTrue(File.Exists(path), "Build the MCP host before running its integration tests: " + path);
        return path;
    }

    internal static void AssertDiagnostic(JsonObject data, string code, string path)
    {
        var diagnostics = data["inputDiagnostics"]!.AsArray();
        Assert.IsTrue(diagnostics.Any(d => d?["code"]?.GetValue<string>() == code &&
            d?["path"]?.GetValue<string>() == path), data.ToJsonString());
        Assert.IsTrue(diagnostics.All(d => !string.IsNullOrWhiteSpace(d?["message"]?.GetValue<string>())));
    }

    internal static void AssertError(JsonObject data)
    {
        Assert.IsFalse(data["success"]!.GetValue<bool>(), data.ToJsonString());
        Assert.IsFalse(string.IsNullOrWhiteSpace(data.ToJsonString()));
    }
}
