# Local invoice MCP host (stage 3)

## Packaged CLI verification

This checkout builds `pax.XRechnung.Mcp` version `0.1.0-preview.2` with
`pax.XRechnung.NET` 0.4.0. See [NuGet](https://www.nuget.org/packages/pax.XRechnung.Mcp)
for published versions and the [root README](../../README.md#invoice-mcp-cli-tool-preview)
for installation, `dnx`, runtime prerequisites, and MCP configuration.

For UBL invoices, `validate_invoice` reports `BR-CO-25` for a positive balance
without a due date or payment terms, `BR-DE-12` for a symbol-only delivery
postcode, and `INV-EMAIL` for an invalid seller or buyer email endpoint
(`schemeID="EM"`). Each finding includes the XML path and severity.

From the repository root:

```sh
python eng/verify-tool.py --output artifacts/tool-preview
```

Use a new output directory for each run. The script runs the Release solution
tests, gathers dependency license metadata/notices, packs the tool, validates
package contents, and launches it from a temporary directory outside the source
checkout. It uses a local-only feed and separate installation and `dnx` caches.
All three launch probes (installed, cold `dnx`, warm `dnx`) generate the three
fixtures, retrieve all five artifacts per invoice, compare totals and XML to
the direct-service reference, validate both XML formats, and require clean EOF
shutdown. Every stdout line must parse as MCP JSON-RPC. It also checks the
advertised server version and installed-command help/version/error handling.

To probe an already installed tool against existing direct-service references:

```sh
python tools/Invoice.McpProbe/probe.py --host /absolute/path/invoice-tools/pax-invoice-mcp --reference artifacts/invoice-direct-reference --output artifacts/installed-probe --expected-version 0.1.0-preview.2
```

`--host` accepts a DLL (launched with `dotnet`) or a native executable shim.
For a launcher with prefix arguments, use `--command-json` with a JSON array of
executable and arguments; it is mutually exclusive with `--host`. The probe
appends `--output-directory` and `--questpdf-license Community` itself. On
Windows, use `dotnet dnx` rather than a `.cmd` path for programmatic invocation.

The package keeps trimming and AOT disabled and includes PDF native assets and
embedded validation resources. Verification is about packaging and protocol
compatibility; it does not expand the supported invoice profiles or establish
new PDF/A certification claims.


`src/pax.XRechnung.Mcp` is a .NET 10 console host using the official
`ModelContextProtocol` C# SDK 2.4.0. It exposes two tools over stdio:

| Tool | Arguments | Result |
| --- | --- | --- |
| `generate_invoice` | `{ "invoice": { ... } }` | Calculated totals, VAT breakdown, validation reports, and five artifact references |
| `validate_invoice` | `{ "xml": "...complete XML text..." }` | Detected format (`UBL` or `CII`), validity, and rule findings |

Generation calls the existing invoice generation service and PDF renderer. The
host adds no invoice arithmetic. XRechnung UBL and ZUGFeRD 2.3.3 / Factur-X 1.07.3
EN16931 CII use the bundled local validators. All processing is local; no LLM,
HTTP endpoint, external validation server, or credentials are required.

See the [recorded stage-3 results](RESULTS.md), [complete example invoice](example-invoice.json),
and [rich API scope](../Invoice.GenerationProbe/README.md).

## Build and launch

From the repository root with a .NET 10 SDK or newer:

```powershell
dotnet restore src/pax.XRechnung.Mcp/pax.XRechnung.Mcp.csproj
dotnet build src/pax.XRechnung.Mcp/pax.XRechnung.Mcp.csproj --no-restore
dotnet src/pax.XRechnung.Mcp/bin/Debug/net10.0/pax.XRechnung.Mcp.dll --output-directory artifacts/invoice-host --questpdf-license Community
```

The last command waits for MCP JSON-RPC on stdin. Stdout carries protocol messages
only; logs and CLI errors go to stderr. Closing stdin stops the process. Use
`--help` to see CLI options. Output directory is required and is resolved relative
to the host's working directory; use an absolute path in client configuration.

Launch the built DLL from your client. Building with `dotnet run` as the MCP command
can put build messages on the protocol stream. Keep the entire build output
directory, including its managed dependencies, runtime configuration, and native
QuestPDF assets. The host requires a compatible .NET 10 runtime. Windows x64 was
verified locally; other platforms have not been verified by this POC.

Example configuration for clients using the common `mcpServers` JSON format
(replace both absolute paths):

```json
{
  "mcpServers": {
    "invoice": {
      "command": "dotnet",
      "args": [
        "C:/path/to/pax.XRechnung.NET/src/pax.XRechnung.Mcp/bin/Debug/net10.0/pax.XRechnung.Mcp.dll",
        "--output-directory", "C:/path/to/invoice-artifacts",
        "--questpdf-license", "Community"
      ]
    }
  }
}
```

QuestPDF license selection accepts `Community`, `Professional`, `Enterprise`, or
`Evaluation`, case-insensitively. Community is the default for this open-source
POC. Select the license applicable to your use; the flag does not grant a license.
See the [renderer dependency and licensing notes](../Invoice.QuestPdfProbe/README.md).

## Tool contract

Discover `tools/list` for the nested invoice JSON schema. The advertised property
names are camelCase; the parser also accepts PascalCase, rejects unknown fields,
and rejects duplicate names including case-insensitive collisions. Dates use
`YYYY-MM-DD`; monetary values, quantities, and rates are JSON numbers. Send decimal
values without converting through a binary floating-point type if preserving
their full precision matters. The invoice engine remains the authority for
required business fields and supported combinations.

For `generate_invoice`, wrap the contents of `example-invoice.json` in an `invoice`
argument. The example includes fractional quantities/prices, two VAT rates, a line
discount, and document discounts/charges. Its payable amount is EUR 172.18.
Only ordinary positive invoices, one currency, VAT category `S` with positive
rates, credit transfer (`30`), and fixed-amount adjustments are supported.

Successful tool results include the same JSON in `structuredContent` and a text
content block for clients that do not consume structured output. Generation returns:

- `success`, `invoiceNumber`, `totals`, and `vatBreakdown`.
- `inputDiagnostics`, `validation.ubl`, and `validation.cii`.
- `pdfValidation.status: "unverified"`: the renderer requests PDF/A-3b, but the
  host does not run veraPDF on every call.
- `artifacts`, plus MCP resource-link content blocks. Each reference includes
  `uri`, `name`, `mimeType`, `localPath`, `sha256`, and `sizeBytes`.

Every successful generation writes a new GUID directory below the configured
output directory containing `invoice.ubl.xml`, `factur-x.xml`, `invoice.pdf`,
`validation-report.json`, and `snapshot.json`. The PDF embeds the exact validated
CII. The standalone validation report describes input/XML checks and the separate
PDF verification status; its artifact list is empty because it is prepared before
the batch is published. Use the tool result to locate the generated files.

Use `resources/list` to discover registered artifacts and `resources/read` with a
returned `invoice://...` URI to retrieve them. XML and JSON use text content; PDF
uses base64 blob content. The returned local path is also usable by a local client.
Resource registration lasts for the host process; files remain after shutdown.
A restarted host does not import prior outputs. Resource reads reject unknown
URIs, filesystem links at the artifact directories/files, and changed file bytes.

Invalid invoice inputs or failed XML validation set the MCP result's `isError`
to true and return diagnostics without publishing artifacts. Preserve and display
each diagnostic's `code`, `path`, `message`, and `severity`; paths from the core
calculator retain its C# property names, such as `Number` or `Lines[0].Vat`.
Correct the business input and call the tool again. Unknown tool/resource names
produce protocol errors. Tools do not accept caller-selected file paths or URLs.

`validate_invoice` accepts inline UBL Invoice or CII CrossIndustryInvoice XML and
returns `success`, `isValid`, `format`, and `validation` with `findings`. It checks
XML only, including supported profile rules; it does not validate PDFs. Malformed
XML, DTDs/entities, unsupported roots/profiles, and business-rule failures return
structured errors. It creates no artifacts.

Operational bounds are 2 MiB UTF-8 per invoice/inline XML, JSON nesting depth 32,
XML depth 64, 500 invoice lines, 100 adjustments per line or document, 32 MiB per
artifact, and 64 MiB per generation batch. Synchronous rendering/validation finishes
before observing cancellation; a cancellation observed before publication prevents
the batch from being published. Generation and validation are serialized within
each host process. There is no total disk-retention limit; manage retained outputs
outside the host.

## Reproduce the protocol proof

The probe uses only Python's standard library. Generate fresh direct-service
references first, then compare them with output obtained through a real child
stdio host. Both probe output directories must be new or empty:

```powershell
dotnet run --project tools/Invoice.GenerationProbe -- artifacts/invoice-direct-reference
python tools/Invoice.McpProbe/probe.py --reference artifacts/invoice-direct-reference --output artifacts/invoice-mcp
```

The probe initializes MCP, discovers the two tools, sends an incomplete invoice,
inspects the diagnostic, retries with complete data, and retrieves all five files
for each of three cases. It compares totals/VAT and exact XML bytes against the
direct service, validates both XML formats through MCP, verifies every retrieved
size/hash/local file, and checks clean shutdown on stdin EOF. Decimal number scale
is retained in requests. Results include `probe-report.json`, discovered schemas,
the failed-input response, generated responses, and retrieved files.

This protocol probe is a scripted agent/client workflow. A later
[live Gemma trial](LMSTUDIO-RESULTS.md) exercised model tool selection through
LM Studio's local API; client UI behavior remains unverified.
The separate .NET test project also uses the official MCP SDK client:

```powershell
dotnet test pax.XRechnung.NET.sln
```

Independently verify the retrieved PDFs and cross-format agreement using the
shared artifact inspector (`pypdf` required; Java and veraPDF for PDF/A validation):

```powershell
python tools/Invoice.GenerationProbe/verify.py artifacts/invoice-mcp --verapdf C:/tools/verapdf/verapdf.bat
pdftoppm -png -scale-to 1600 artifacts/invoice-mcp/layout-stress/invoice.pdf artifacts/invoice-mcp/layout-stress/page
```

Render and inspect every sample's pages for layout. Without `--verapdf`, PDF/A
conformance remains unverified. Original MCP JSON artifacts remain unchanged by
the inspector, which accepts both camelCase and PascalCase model properties.

## Run a loaded model in LM Studio

With LM Studio's local server running and a tool-capable model loaded, use the
standard-library Python bridge. It discovers the actual MCP tools, passes their
schemas to `/v1/chat/completions`, executes the model's calls over MCP stdio,
and returns the tool results to the model. Start with the structured fixture:

```powershell
python tools/Invoice.McpProbe/lmstudio_probe.py --model google/gemma-4-e4b --structured --output artifacts/invoice-gemma
```

Omit `--structured` to try the [natural-language prompt](lmstudio-sample-prompt.txt).
The probe compares each generated snapshot against `example-invoice.json`,
including optional text fields, and sends mismatches back to the model for
correction. It allows up to four model turns. This sample check has known expected
business inputs; ordinary MCP generation cannot detect that a model omitted an
optional detail from an earlier conversation. With custom prompts, supply the
corresponding complete expected invoice via `--expected`.

Only the selected local model endpoint and the two invoice tools are used.
The bridge retrieves and checks the artifacts and validates XML itself; these
verification operations are distinct from the model's own tool calls. The model
responses, actual arguments, tool results, business-field comparisons, and final
summary are retained in the output directory. External PDF validation and visual
inspection remain separate checks.

For LM Studio's chat UI, merge an `invoice` entry from the configuration example
above into your existing `mcpServers` object using **Program > Install > Edit
mcp.json**, then enable the invoice tools in the chat. Preserve your other MCP
entries. Paste the contents of `example-invoice.json` with an instruction to call
`generate_invoice` using it exactly, or try the prose prompt. The API bridge does
not edit LM Studio configuration or create a chat in its UI.
See [LM Studio's MCP setup](https://lmstudio.ai/docs/app/mcp) and
[function-calling API](https://lmstudio.ai/docs/developer/openai-compat/tools).
