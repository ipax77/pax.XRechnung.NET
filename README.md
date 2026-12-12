![NuGet Version](https://img.shields.io/nuget/v/pax.XRechnung.NET)
[![.NET](https://github.com/ipax77/pax.XRechnung.NET/actions/workflows/dotnet.yml/badge.svg)](https://github.com/ipax77/pax.XRechnung.NET/actions/workflows/dotnet.yml)

# Introduction

**pax.XRechnung.NET** is a .NET library that helps validate, map, and generate [XRechnung](https://xeinkauf.de/xrechnung/) XML invoices, following [specification 3.0.2](https://xeinkauf.de/app/uploads/2024/07/302-XRechnung-2024-06-20.pdf).

## Features
- ✅ **Validation**: Ensure XML invoices conform to XRechnung 3.0.2 schema and Schematron rules.
- 🔁 **Mapping**: Convert XML invoices into strongly typed DTOs.
- 🧾 **Generation**: Create compliant XML invoices from C# objects.
- Read and write [XRechnung UBL and CII, ZUGFeRD Basic, EN16931 and Extended](#zugferd-import-and-export) with the same invoice model.


## Semantic invoice API

The working tree adds `InvoiceDraft`, immutable `InvoiceModel` snapshots and
versioned targets for XRechnung 3.0.2 and ZUGFeRD 2.3.3 and 2.6. Existing
`InvoiceFormat` callers keep their previous versions. XRechnung 4.0 preview
targets provide field checks only.

```csharp
var target = InvoiceTargets.Zugferd.V26.En16931;
var read = InvoiceReader.ReadModel(xml, target);
if (read.Model is { } invoice)
{
    var exported = InvoiceWriter.Export(invoice, InvoiceTargets.XRechnung.V302.Ubl);
    // Inspect exported.Diagnostics. XML is available only after successful validation.
}
```

ZUGFeRD releases share profile identifiers. Specify a source release when
reading CII or inspect `read.Candidates`. See the [API guide and mapping matrix](https://github.com/ipax77/pax.XRechnung.NET/blob/main/docs/semantic-invoices.md)
for creation, editing and conversion limits. Extended support is partial.

## Getting started

### Rich invoice generation (POC)

The additive `pax.XRechnung.NET.Invoicing` API accepts decimal business inputs,
explicit per-line VAT and fixed line/document adjustments, and calculates one
immutable snapshot for UBL, CII and PDF generation. The original simplified API
remains available. The core package includes the CII reader and writer. The
calculated generation adapter and QuestPDF renderer live in integration projects.
See the [stage-2 API and reproducible generation probe](tools/Invoice.GenerationProbe/README.md)
for supported cases, validation diagnostics, sample inputs and commands.

The [local stdio MCP host](tools/Invoice.McpProbe/README.md) exposes
`generate_invoice` and `validate_invoice`, returning structured diagnostics and
retrievable XML, PDF, snapshot, and report resources. MCP dependencies live in a
separate executable project. See its [verification results](tools/Invoice.McpProbe/RESULTS.md).

### Invoice MCP CLI tool (preview)

The [pax.XRechnung.Mcp package on NuGet](https://www.nuget.org/packages/pax.XRechnung.Mcp)
installs the `pax-invoice-mcp` stdio server. Each tool version bundles its own
invoice library. **0.1.0-preview.2** includes `pax.XRechnung.NET` **0.4.0** and
adds UBL validation for positive balances without payment terms or a due date,
symbol-only delivery postcodes, and invalid email endpoints. The MCP tool
schemas are unchanged.

Use the .NET 10 SDK or newer to install the latest published preview from
NuGet.org. For an existing installation, replace `install` with `update`
and use the original tool directory.

```sh
dotnet tool install pax.XRechnung.Mcp --prerelease --tool-path ./artifacts/invoice-tools
```

#### Build and verify a local preview

Install the .NET 10 SDK (or a newer SDK plus the .NET 10 runtime), Python 3,
and build the local package from this checkout:

```sh
python eng/verify-tool.py --output artifacts/tool-preview
```

The output directory must be new. This runs Release tests, packs the executable,
checks package contents and notices, and exercises an isolated installation plus
cold/warm `dnx` launches. Evidence and the `.nupkg` are retained in that directory.
It neither publishes packages nor changes your global tool installation.
The report records whether the source checkout contained uncommitted changes;
a public release should be rebuilt from a clean, committed revision.

To try that package with `dnx` (use an absolute output path):

```sh
dnx pax.XRechnung.Mcp@0.1.0-preview.2 --configfile artifacts/tool-preview/NuGet.Config --verbosity quiet -- --output-directory /absolute/path/invoices --questpdf-license Community
```

On Windows, use a Windows absolute output path. `dotnet dnx` is an equivalent
launcher that avoids a `.cmd` wrapper in programmatic clients. SDK versions that
prompt for package execution may require their `--yes` option before `--` for
an unattended MCP client. Use that option only for a package you trust.
`dnx` needs the SDK and caches the package; it does not supply the .NET 10 runtime.
The generated NuGet configuration uses only the local feed.

For an installed executable, choose a new tool directory:

```sh
dotnet tool install pax.XRechnung.Mcp --version 0.1.0-preview.2 --tool-path ./artifacts/invoice-tools --configfile artifacts/tool-preview/NuGet.Config
./artifacts/invoice-tools/pax-invoice-mcp --help
./artifacts/invoice-tools/pax-invoice-mcp --version
```

#### Run the installed server

Use `pax-invoice-mcp.exe` on Windows. The installed tool needs the .NET 10 runtime
but no SDK or package download to run. Retain the whole installation directory,
including `.store`. Linux x64 and Windows x64 are the verification targets;
other platforms are not verified by this packaging change.

Example MCP client configuration after installation:

```json
{
  "mcpServers": {
    "invoice": {
      "command": "/absolute/path/invoice-tools/pax-invoice-mcp",
      "args": ["--output-directory", "/absolute/path/invoices", "--questpdf-license", "Community"]
    }
  }
}
```

Choose the QuestPDF license applicable to your use; the Community default does
not determine eligibility. Help, version, and diagnostics go to stderr; stdout
is reserved for MCP JSON-RPC. The server exposes `generate_invoice` and
`validate_invoice`; see the [MCP guide](tools/Invoice.McpProbe/README.md) for
inputs, output artifacts, validation limits, and probe details.

The tool package references the repository's existing [GPL-3.0 LICENSE](LICENSE)
and carries third-party notices. This does not change the existing library
package license declarations.

### Library installation

```bash
dotnet add package pax.XRechnung.NET
```

## Usage

### Read and edit a standard XRechnung UBL Invoice

Validate the incoming XML string before deserialization. The local validator runs
the schema and bundled Schematron rules. It also checks BR-CO-25 for positive
balances, rejects symbol-only delivery postcodes under BR-DE-12 and reports
`INV-EMAIL` for invalid EM endpoints. The postcode check does not verify a postal
directory or country-specific formats. Inspect warnings even when `IsValid` is true.

```csharp
var validation = await XmlInvoiceValidator.ValidateSchematron(xmlText);
if (!validation.IsValid) throw new InvalidDataException("Invalid input invoice.");

using var reader = new StringReader(xmlText);
var invoice = (XmlInvoice)new XmlSerializer(typeof(XmlInvoice)).Deserialize(reader)!;
var mapper = new InvoiceMapper();
var dto = mapper.FromXml(invoice);
dto.BuyerParty.BuyerReference = "updated-reference";
var output = XmlInvoiceWriter.Serialize(mapper.ToXml(dto));
var result = await XmlInvoiceValidator.ValidateSchematron(output);
```

The default and annotated DTOs keep declared amounts. For example, an invoice
paid in full retains its prepayment and zero balance after a reference edit.

| Data | XML model | Built-in DTOs |
|---|---|---|
| Notes | `Notes` | `Note` and `AdditionalNotes` retain the raw subject prefixes. `XmlInvoiceNote.Content` can parse and format them. |
| Endpoints and registrations | `Party.EndpointId`, `Party.PartyTaxSchemes` | `EndpointId`, `PartyTaxSchemes`, `CompanyIdScheme`, `ContactName`. For new DTOs without an endpoint the mapper uses the contact email with scheme EM. |
| Orders, periods and parties | `OrderReference`, `BillingReferences`, `InvoicePeriod`, `Delivery`, `PayeeParty`, `TaxRepresentativeParty` | Same names and types. Each preceding invoice has its own optional date. |
| Payments | `PaymentInstructions` | `PaymentMeans` and `AdditionalPaymentMeans`. Card details and mandates are separate from transfer accounts. |
| VAT and totals | `TaxTotals`, `LegalMonetaryTotal` | Same names and types. These include accounting currency VAT, prepayments and rounding. |
| Lines | `PriceDetails`, `Allowances`, `Item` | `ExactQuantity`, `ExactUnitPrice`, `PriceBaseQuantity`, `PriceDiscount`, `Allowances`, `ClassifiedTaxCategory`, `CommodityClassifications` and `Attributes`. |
| Supporting documents and objects | `AdditionalDocumentReferences`, line `DocumentReference` | Type code 130 identifies an invoiced object. Attachments can carry an external reference or embedded base64 content with filename and MIME type. |

For a **new DTO**, leave `LegalMonetaryTotal` and `TaxTotals` unset or empty for
calculation. Line VAT overrides the global defaults. The separate `InvoiceCalculator`
API covers type 380, transfer code 30, positive standard VAT rates and fixed
adjustments. It requires a due date, street and seller VAT ID.

For **financial edits to an imported DTO**, update the declared amounts and VAT
breakdown together. Changing quantity or price clears the declared line net
amount. Clear or update `LineExtensionAmount` yourself after changing a price
base or line adjustments. Export checks the line sum, balance and document
currency against the declared totals. Always validate the resulting XML.
Some nested UBL objects are shared by the mapper. Keep the original XML for
archival use, unknown elements and exact formatting. Persist concrete DTOs
to retain the extra fields beyond the original interfaces.

**Validate XML schema**
```csharp
    var xmlText = "<Invoice>...</invoice>";
    var serializer = new XmlSerializer(typeof(XmlInvoice));
    using var stream = new MemoryStream(Encoding.UTF8.GetBytes(xmlText));
    stream.Position = 0;
    var xmlInvoice = (XmlInvoice?)serializer.Deserialize(stream);
    Assert.IsNotNull(xmlInvoice);
    var validationResult = XmlInvoiceValidator.Validate(xmlInvoice);
    Assert.IsTrue(validationresult.IsValid);
```

### Handle Sample Invoice
```csharp
public static InvoiceBaseDto GetInvoiceBaseDto()
{
    return new()
    {
        GlobalTaxCategory = "S",
        GlobalTaxScheme = "VAT",
        GlobalTax = 19.0m,
        Id = "1",
        IssueDate = new DateTime(2025, 05, 01),
        InvoiceTypeCode = "380",
        DocumentCurrencyCode = "EUR",
        SellerParty = new PartyBaseDto()
        {
            Name = "Seller Name",
            StreetName = "Test Street",
            City = "Test City",
            PostCode = "123456",
            CountryCode = "DE",
            Telefone = "1234/54321",
            Email = "seller@example.com",
            RegistrationName = "Seller Name",
            TaxId = "DE12345678"
        },
        BuyerParty = new PartyBaseDto()
        {
            Name = "Buyer Name",
            StreetName = "Test Street",
            City = "Test City",
            PostCode = "123456",
            CountryCode = "DE",
            Telefone = "1234/54321",
            Email = "buyer@example.com",
            RegistrationName = "Buyer Name",
            BuyerReference = "04011000-12345-34",
        },
        PaymentMeans = new PaymentMeansBaseDto()
        {
            Iban = "DE12 1234 1234 1234 1234 12",
            Bic = "BICABCDE",
            Name = "Bank Name",
            PaymentMeansTypeCode = "30",
        },
        PaymentTermsNote = "Zahlbar innerhalb von 14 Tagen nach Erhalt der Rechnung.",
        PayableAmount = 119.0m,
        InvoiceLines = [
            new InvoiceLineBaseDto()
            {
                Id = "1",
                Quantity = 1.0m,
                QuantityCode = "HUR",
                UnitPrice = 100.0m,
                Name = "Test Job"
            }
        ]
    };
}
```

**Serialize DTO to XML**
```csharp
    var invoiceBaseDto = GetInvoiceBaseDto();
    var mapper = new InvoiceMapper();
    var xmlInvoice = mapper.ToXml(invoiceBaseDto);
    var xmlText = XmlInvoiceWriter.Serialize(xmlInvoice);
```

**Validate schema and Schematron locally (.NET and Blazor WASM)**
```csharp
    var invoiceBaseDto = GetInvoiceBaseDto();
    var mapper = new InvoiceMapper();
    XmlInvoice xmlInvoice = mapper.ToXml(invoiceBaseDto);
    var result = await XmlInvoiceValidator.ValidateSchematron(xmlInvoice);
    var resultText = string.Join(Environment.NewLine, result.Validations.Select(s => $"{s.RuleSeverity}:\t{s.Code}: {s.Message}"));
    Assert.IsTrue(result.IsValid, resultText);
```
**The InvoiceBaseDto is designed to be easily extended see [BaseDtoExtensionTests](src/pax.XRechnung.NET.tests/BaseDtoExtensionTests.cs)**

`ValidateSchematron` now runs locally when no server URI is supplied. It supports
standard XRechnung 3.0 UBL Invoice documents with customization ID
`urn:cen.eu:en16931:2017#compliant#urn:xeinkauf.de:kosit:xrechnung_3.0`.
The embedded rules are pinned to KoSIT configuration **2026-08-31**, using
EN 16931 **1.3.16** and XRechnung Schematron **2.6.0**. Extension, CVD, UBL
Use `InvoiceReader.Validate(xml, InvoiceFormat.XRechnungCii)` for standard CII. UBL CreditNote and extensions are outside local support.

The validator uses **[The Saxon XSLT and XQuery Processor from Saxonica Limited](https://www.saxonica.com/)**
(SaxonCS-HE 13.0.0). It works offline after application assets load and caches
compiled stylesheets. `Code`, `Path`, and `RuleSeverity` preserve business-rule
details. Warnings and information do not invalidate an invoice. Because
`XmlSeverityType` has only Error and Warning, informational messages have
`Severity == Warning` and `RuleSeverity == "information"`. Processing failures
set `Error`; ordinary rule failures appear in `Validations`. Local results have
an empty `HttpStatusCode`.

Release-published, trimmed .NET 10 Blazor WASM was tested in Chromium, including
validation with networking disabled. This is not a guarantee for all browsers
or AOT builds. The measured cold validation took about **10.7 seconds**, and
cached validations about **100 ms**, for the small test fixture on this machine.
The validation executes on the calling thread, so cold compilation can block
the browser UI. The probe's framework assets total **13.4 MB Brotli-compressed**,
compared with **2.5 MB** for a minimal matching Blazor app. These are artifact
sizes, not measured BeInX download sizes. See [the reproducible browser probe](tools/Validator.WasmProbe/README.md).

For a consumer such as BeInX, invoke `ValidateSchematron(invoice)` even when the
configured server URL is empty. If an external validator is configured, pass
its URI explicitly:

```csharp
var result = await XmlInvoiceValidator.ValidateSchematron(
    xmlInvoice,
    string.IsNullOrWhiteSpace(config.SchematronValidationUri)
        ? null
        : new Uri(config.SchematronValidationUri));
```

## ZUGFeRD import and export

Version 0.5.0 adds a shared API in the existing NuGet package. It detects the
qualified root and profile, validates the source, then maps supported terms.
Choose the target explicitly. Serialization checks the exact output and throws
`NotSupportedException` if conversion or target validation fails.

```csharp
var source = InvoiceReader.Read(File.ReadAllText("invoice.xml"));
if (source.IsSuccess)
{
    var cii = InvoiceWriter.Serialize(source.Invoice!, InvoiceFormat.XRechnungCii);
    File.WriteAllText("xrechnung-cii.xml", cii);
}
```

Other targets are `XRechnungUbl`, `ZugferdBasic`, `ZugferdEn16931` and
`ZugferdExtended`. For unsupported terms inspect `source.Diagnostics`.
See [coverage and limitations](docs/zugferd-mapping.md) and
[results by fixture](docs/compatibility-0.5.0.md). The following lower-level
APIs continue to target EN16931 (Comfort).
Use `pax.XRechnung.NET` and `pax.XRechnung.NET.XmlModels` for these APIs.

```csharp
var read = ZugferdXmlReader.Read(File.ReadAllText("factur-x.xml"));
if (!read.IsSuccess)
{
    Console.Error.WriteLine(read.Validation.Error);
    foreach (var finding in read.Validation.Validations)
        Console.Error.WriteLine($"{finding.Code} {finding.Path} {finding.Message}");
    foreach (var issue in read.Diagnostics)
        Console.Error.WriteLine($"{issue.Path} {issue.Message}");
    return;
}

XmlInvoice invoice = read.Invoice!;
Console.WriteLine(invoice.LegalMonetaryTotal.PayableAmount.Value);
var xml = ZugferdXmlWriter.Serialize(invoice);
if (ZugferdXmlValidator.Validate(xml).IsValid)
    File.WriteAllText("checked.xml", xml);
```

For a DTO use `mapper.ToXml(dto)`. For a calculated snapshot use
`UblInvoiceGenerator.Map(snapshot)`. Pass the resulting model to
`ZugferdXmlWriter.CheckConversion(invoice)` to inspect limitations before
calling `Serialize` or `SerializeUtf8`. Both reject inconsistent or unsupported
declarations with `NotSupportedException`. Validate the resulting XML before
using it. See the [mapping and conversion limits](docs/zugferd-mapping.md).

## ZUGFeRD XML validation (EN16931 / Comfort)

```csharp
var xml = GetGeneratedCiiXml();
var result = ZugferdXmlValidator.Validate(xml);
if (!result.IsValid)
{
    var details = result.Error ?? string.Join(Environment.NewLine,
        result.Validations.Select(m => $"{m.Code}: {m.Message} ({m.Path})"));
    // Report the errors before passing this exact XML to PDF generation.
}
```

This API validates CII with guideline ID `urn:cen.eu:en16931:2017` against
**ZUGFeRD 2.3.3 / Factur-X 1.07.3 EN16931**. Other profiles and syntaxes are
rejected. Validation checks the profile XSD first, then its compiled Schematron
XSLT and code lists; it runs locally on .NET and Blazor WASM. Compiled resources
are cached and each call uses its own validation state. Warnings do not reject
invoices; processing failures set `Error`. No invoice data leaves the process.

All normative artifacts and the test fixture come directly from the official
FeRD `ZF233_EN_01.zip`. Official filenames, relative paths, import paths, and
bytes are preserved. The complete schema dependency closure and six embedded
resource hashes are verified. See [provenance and licenses](src/pax.XRechnung.NET/Resources/Zugferd/2.3.3/PROVENANCE.md)
and [offline browser measurements](tools/Validator.WasmProbe/README.md).

This API validates the XML only. It does not certify the PDF carrier, upgrade
an invoice writer, or apply XRechnung/Peppol CIUS rules to the Comfort profile.

## Java Schematron Validator
External validation remains available through an explicit URI, or directly
through `InvoiceKositValidator.Validate(xmlText)`, whose default is still
`http://localhost:8080`. It requires a running [KoSIT](https://github.com/itplr-kosit/validator)
validation server. Setup: [XRechnung usage](https://github.com/itplr-kosit/validator-configuration-xrechnung/blob/master/docs/usage.md).

```csharp
var result = await XmlInvoiceValidator.ValidateSchematron(
    xmlInvoice, new Uri("http://localhost:9090"));
```

The supplied URI must expose KoSIT's raw XML/HTML response; a JSON API wrapper
requires its own client. Browser HTTP validation also requires the server to
permit the application's origin through CORS.

Server start:
`java -jar .\validationtool-1.5.0-standalone.jar -s .\scenarios.xml  -r ${PWD} -D`

# ChangeLog

<details open="open"><summary>v0.5.0</summary>

>- **Breaking change** — `GlobalTax`, `PayableAmount`, `Quantity`, `UnitPrice` and `LineTotal` changed from `double` to `decimal` in both DTO families and their interfaces. Update custom DTOs and the `tax` parameter in `LineToXml` and `InvoiceLineMapperBase.ToXml` overrides. `InvoiceMapperUtils.RoundAmount` now accepts only `decimal`. Use literals such as `19.0m`.
>- Add `InvoiceReader` and `InvoiceWriter` for standard XRechnung UBL and CII and Factur-X 1.07.3 Basic, EN16931 and a subset of Extended. Validation runs offline.
>- Preserve project names, advice and billing references, direct debits, cards, multiple transfers, accounting VAT, tax points and object identifiers. Both supplied DTO families preserve absent payment instructions. Existing JSON defaults to the previous payment behavior.
>- Keep independent price declarations and check line amounts with exact arithmetic. Conversion diagnostics identify unsupported terms separately from source validation.
>- Add byte-preserving Factur-X extraction to the optional PDF integration. Core package dependencies are unchanged.

</details>

<details><summary>v0.4.0</summary>

>- **Breaking change** — `XmlTaxCategory.Percent` is now `decimal?`. An omitted VAT rate stays absent. Set the rate explicitly when required.
>- Preserve declared totals, prepayments, rounding, VAT breakdowns and exact line prices when editing imported XRechnung 3.0.2 UBL invoices. The built-in DTO mappers reject inconsistent line sums or balances on export.
>- Preserve electronic addresses, repeated notes, references, delivery details, payment accounts, card payments, direct debit mandates and item classifications. All 32 standard samples pass local validation after XML and DTO round trips.
>- Add local checks for payment terms or a due date on positive balances (BR-CO-25), symbol-only delivery postcodes and invalid EM endpoints.
>- Add `InvoiceCalculator` and `UblInvoiceGenerator` for new invoices with multiple standard VAT rates and fixed line and document adjustments.

</details>

<details><summary>v0.3.4</summary>

>- Update System.Security.Cryptography.Xml and its transitive System.Security.Cryptography.Pkcs dependency to 10.0.15 to resolve known security vulnerabilities.
>- Update Microsoft.Extensions.Http to 10.0.15 and MSTest to 4.5.3. The library continues to target .NET 10.

</details>

<details><summary>v0.3.3</summary>

>- Add local ZUGFeRD 2.3.3 / Factur-X 1.07.3 EN16931 (Comfort) XML validation using untouched official FeRD schemas, compiled XSLT, and code lists. Includes offline browser verification and pinned artifact hashes.

</details>

<details><summary>v0.3.2</summary>

>- Update to dotnet 10

</details>

<details><summary>v0.3.1</summary>

>- **Breaking Changes**
>- Code Lists fix to receive meta information
>- DTO rework to be more flexible and robust:
>- PaymentMeansTypeCode to PaymentMeans
>- BuyerReference to BuyerParty

</details>

<details><summary>v0.3.0</summary>

>- **Breaking Changes**
>- DTO rework to be more flexible and robust.
>- InvoiceAnnotationDto now available with Required fields and CodeList validation

</details>

<details><summary>v0.2.0</summary>

>- **Breaking Changes**
>- Fixed/Renamed XmlInvoice properties and dependencies. All existing properties are now xml schema conform.
>- Added Kosit schematron validation. See [Java Schematron Validator](#java-schematron-validator)
>- Replaced all DTOs with InvoiceBaseDto

</details>

<details><summary>v0.1.0</summary>

>- **Breaking Changes**
>- Added FinancialInstitutionBranch to FinancialAccountType (XmlPaymentInstructions)
>- Seller/Buyer cleanup and reference XmlParty
>- Changed XmlAdditionalDocumentReference to XmlAdditionalDocumentReferences as list

</details>

<details><summary>v0.0.1</summary>

>- Initial release
>- Support for invoice validation and serialization
>- Partial DTO implementation

</details>

