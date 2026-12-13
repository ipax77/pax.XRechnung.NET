using System.Reflection;
using Microsoft.Extensions.DependencyInjection;
using Microsoft.Extensions.Hosting;
using Microsoft.Extensions.Logging;
using ModelContextProtocol.Protocol;
using pax.XRechnung.Mcp;

return await RunAsync(args);

static async Task<int> RunAsync(string[] arguments)
{
    var version = typeof(ArtifactStore).Assembly.GetCustomAttribute<AssemblyInformationalVersionAttribute>()!
        .InformationalVersion.Split('+')[0];
    const string usage = """
        pax-invoice-mcp --output-directory <path>

        Local invoice MCP server using stdin/stdout. Diagnostics are written to stderr.
        --output-directory  Directory for generated invoice artifacts (required).
        --help              Show this help on stderr and exit.
        --version           Show the package version on stderr and exit.
        """;

    if (arguments is ["--help"] or ["-h"])
    {
        await Console.Error.WriteLineAsync(usage);
        return 0;
    }

    if (arguments is ["--version"])
    {
        await Console.Error.WriteLineAsync(version);
        return 0;
    }

    string? outputDirectory = null;
    string[] legacyLicenses = ["Community", "Professional", "Enterprise", "Evaluation"];
    var licenseSpecified = false;
    for (var index = 0; index < arguments.Length; index++)
    {
        var option = arguments[index];
        if (option is not ("--output-directory" or "--questpdf-license") ||
            index + 1 >= arguments.Length || arguments[index + 1].StartsWith("--", StringComparison.Ordinal))
        {
            await Console.Error.WriteLineAsync($"Invalid or incomplete option: {option}\n{usage}");
            return 2;
        }

        var value = arguments[++index];
        if (option == "--output-directory")
        {
            if (outputDirectory is not null || string.IsNullOrWhiteSpace(value))
            {
                await Console.Error.WriteLineAsync("Specify --output-directory exactly once with a nonempty path.");
                return 2;
            }
            outputDirectory = value;
        }
        else
        {
            if (licenseSpecified || !legacyLicenses.Contains(value, StringComparer.OrdinalIgnoreCase))
            {
                await Console.Error.WriteLineAsync("Invalid or repeated --questpdf-license. Remove this obsolete option.");
                return 2;
            }
            licenseSpecified = true;
            await Console.Error.WriteLineAsync("Warning: --questpdf-license is deprecated and ignored. Remove it before the next preview.");
        }
    }

    if (outputDirectory is null)
    {
        await Console.Error.WriteLineAsync($"--output-directory is required.\n{usage}");
        return 2;
    }

    try
    {
        var store = new ArtifactStore(outputDirectory);
        var endpoint = new McpEndpoint(new InvoiceToolService(store), store);
        var builder = Host.CreateApplicationBuilder(new HostApplicationBuilderSettings
        {
            Args = [],
            DisableDefaults = true
        });
        builder.Logging.AddConsole(options => options.LogToStandardErrorThreshold = LogLevel.Trace);
        builder.Logging.SetMinimumLevel(LogLevel.Warning);
        builder.Services.AddMcpServer(options =>
        {
            options.ServerInfo = new Implementation { Name = "pax.XRechnung.Mcp", Version = version };
            options.ServerInstructions = "Generate local XRechnung UBL, ZUGFeRD/Factur-X EN16931 CII, and PDF invoices from structured business data, or validate supplied invoice XML. Artifacts remain in the configured local output directory.";
        })
            .WithStdioServerTransport()
            .WithListToolsHandler(endpoint.ListToolsAsync)
            .WithCallToolHandler(endpoint.CallToolAsync)
            .WithListResourcesHandler(endpoint.ListResourcesAsync)
            .WithReadResourceHandler(endpoint.ReadResourceAsync);

        using var host = builder.Build();
        await host.RunAsync();
        return 0;
    }
    catch (Exception exception)
    {
        await Console.Error.WriteLineAsync($"Invoice MCP host failed: {exception.Message}");
        return 1;
    }
}
