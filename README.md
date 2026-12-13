![NuGet Version](https://img.shields.io/nuget/v/pax.XRechnung.NET)
[![.NET](https://github.com/ipax77/pax.XRechnung.NET/actions/workflows/dotnet.yml/badge.svg)](https://github.com/ipax77/pax.XRechnung.NET/actions/workflows/dotnet.yml)

# pax.XRechnung.NET

**0.5.0** lets you create, read, convert and validate [XRechnung](https://xeinkauf.de/xrechnung/)
and ZUGFeRD / Factur-X XML invoices in .NET 10. Schema and Schematron validation
run offline.

## Handle Sample Invoice

Install the package in a .NET 10 console project.

```sh
dotnet add package pax.XRechnung.NET --version 0.5.0
```

Paste this example into `Program.cs`. It bills two hours at €50 each plus 19% VAT.
`InvoiceDraft.Calculate()` computes the **€119.00** balance once. Both exports
use the same immutable `InvoiceModel`.

```csharp
using pax.XRechnung.NET;
using pax.XRechnung.NET.Invoicing;

var draft = new InvoiceDraft
{
    Number = "INV-2026-001",
    IssueDate = new DateOnly(2026, 12, 1),
    Delivery = new() { ActualDeliveryDate = new DateOnly(2026, 11, 30) },
    DueDate = new DateOnly(2026, 12, 15),
    CurrencyCode = "EUR",
    BuyerReferences = { new("04011000-12345-34") },
    Seller = new InvoiceParty
    {
        Name = "Musterlösungen GmbH", VatId = "DE123456789",
        Street = "Lieferantenstraße 20", City = "München", Postcode = "80333", CountryCode = "DE",
        EndpointSchemeId = "EM", EndpointValue = "rechnung@example.com",
        ContactName = "Erika Muster", Email = "rechnung@example.com", Phone = "+49 89 1234567"
    },
    Buyer = new InvoiceParty
    {
        Name = "Kunden AG",
        Street = "Kundenstraße 15", City = "Frankfurt am Main", Postcode = "60311", CountryCode = "DE",
        EndpointSchemeId = "EM", EndpointValue = "einkauf@example.org"
    },
    Payment = new InvoicePayment { Iban = "DE89 3704 0044 0532 0130 00" },
    Lines =
    {
        new InvoiceLineDraft
        {
            Id = "1", Name = "Consulting", Quantity = 2m, UnitCode = "HUR", UnitPrice = 50m,
            Vat = new InvoiceVat { CategoryCode = "S", Rate = 19m }
        }
    }
};

var calculation = draft.Calculate();
if (calculation.Model is not { } invoice)
{
    foreach (var issue in calculation.Diagnostics)
        Console.Error.WriteLine($"{issue.Path} {issue.Message}");
    return;
}

Console.WriteLine($"{invoice.Totals.PayableAmount.Value:F2} {invoice.CurrencyCode}");
Save(InvoiceWriter.Export(invoice, InvoiceTargets.XRechnung.V302.Ubl), "xrechnung.xml");
Save(InvoiceWriter.Export(invoice, InvoiceTargets.Zugferd.V26.En16931), "factur-x.xml");

static void Save(InvoiceExportResult result, string path)
{
    foreach (var issue in result.Diagnostics)
        Console.Error.WriteLine($"{result.Target} {issue.Severity} {issue.Code} {issue.Path} {issue.Message}");

    if (result.Xml is { } xml)
        File.WriteAllText(path, xml);
}
```

For a single output, `draft.Export(target)` calculates and exports in one
call. To generate only XRechnung CII, keep the draft and the `Save` helper
and replace the code between them with this line.

```csharp
Save(draft.Export(InvoiceTargets.XRechnung.V302.Cii), "xrechnung-cii.xml");
```

Each export checks the selected target and validates the serialized XML before
returning it. Calculation can succeed even when a target requires more data.
For example, XRechnung 3.0.2 requires a buyer reference. The CII example
can report warnings `CII-DT-045` and `CII-DT-046` and still return valid XML.

## Supported formats

| Format | Targets under `InvoiceTargets` |
| --- | --- |
| [XRechnung 3.0.2](https://xeinkauf.de/app/uploads/2024/07/302-XRechnung-2024-06-20.pdf) | `XRechnung.V302.Ubl`, `XRechnung.V302.Cii` |
| ZUGFeRD 2.3.3 / Factur-X 1.07.3 | `Zugferd.V233.Basic`, `Zugferd.V233.En16931`, `Zugferd.V233.Extended` |
| ZUGFeRD 2.6 / Factur-X 1.10.0 | `Zugferd.V26.Basic`, `Zugferd.V26.En16931`, `Zugferd.V26.Extended` |

**Extended mapping is partial.** A valid XML invoice can contain fields that
cannot be imported or represented in another format. See the [API guide and mapping matrix](docs/semantic-invoices.md)
and [0.5.0 compatibility results](docs/compatibility-0.5.0.md) for tested cases.
`XRechnung.V400Preview` provides experimental field checks only.

The core package works with XML. For PDF generation and embedded Factur-X XML,
see the [optional PDF integration](tools/Invoice.GenerationProbe/README.md).
XML validation does not certify the PDF container.

## ZUGFeRD import and export

ZUGFeRD 2.3.3 and 2.6 share profile identifiers. Pass the release agreed with
the sender to `ReadModel`. If you omit it and the identifier is ambiguous,
the result includes `INV-AMBIGUOUS` and the matching `Candidates`.

Append this to the first example to convert its ZUGFeRD file to XRechnung UBL.

```csharp
var source = InvoiceTargets.Zugferd.V26.En16931;
var read = InvoiceReader.ReadModel(File.ReadAllText("factur-x.xml"), source);
foreach (var issue in read.Diagnostics)
    Console.Error.WriteLine($"{issue.Stage} {issue.Code} {issue.Path} {issue.Message}");

if (read.Model is { } imported)
    Save(InvoiceWriter.Export(imported, InvoiceTargets.XRechnung.V302.Ubl), "converted.xml");
```

`ReadModel` validates the original XML before mapping it. Check `read.Validation`
for the source validation result and `read.Diagnostics` for mapping issues and
warnings. Keep the original file if you need to preserve its exact bytes.

## Read and edit a standard XRechnung UBL Invoice

Use `InvoiceForms.Open` to edit an imported invoice while retaining the
original amounts. This example updates the buyer reference in `xrechnung.xml`
from the first example and uses the same `Save` helper.

```csharp
var ubl = InvoiceTargets.XRechnung.V302.Ubl;
var original = InvoiceReader.ReadModel(File.ReadAllText("xrechnung.xml"), ubl);
if (original.Model is not { } model)
{
    foreach (var issue in original.Diagnostics)
        Console.Error.WriteLine($"{issue.Code} {issue.Message}");
    return;
}

var form = InvoiceForms.Open(model);
form.BuyerReferences.Clear();
form.BuyerReferences.Add(new("customer-123"));
var edited = form.Build();
if (edited.Model is { } updated)
    Save(InvoiceWriter.Export(updated, ubl), "updated.xml");
else
    foreach (var issue in edited.Diagnostics)
        Console.Error.WriteLine($"{issue.Path} {issue.Message}");
```

For supported changes to prices or quantities, use `form.Recalculate()` and
check its diagnostics. Use `InvoiceForms.OpenBase` for a plain `InvoiceBaseDto`.
See [BaseDtoExtensionTests](src/pax.XRechnung.NET.tests/BaseDtoExtensionTests.cs)
for custom DTOs.

<details>
<summary>Existing DTO and XML APIs</summary>

`InvoiceReader.Read`, `InvoiceWriter.Serialize` and `InvoiceFormat` retain their
original targets, XRechnung 3.0.2 and ZUGFeRD 2.3.3. The lower-level
`ZugferdXmlReader`, `ZugferdXmlWriter` and `ZugferdXmlValidator` target
ZUGFeRD 2.3.3 EN16931 (Comfort). See the [conversion guide](docs/zugferd-mapping.md).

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

</details>

## Validate XML offline

Use `InvoiceReader.ValidateTarget` to check a file without mapping it. The
example uses the ZUGFeRD file from [Handle Sample Invoice](#handle-sample-invoice).

```csharp
var validation = InvoiceReader.ValidateTarget(
    File.ReadAllText("factur-x.xml"), InvoiceTargets.Zugferd.V26.En16931);

if (validation.Error is { } error)
    Console.Error.WriteLine(error);
foreach (var finding in validation.Validations)
    Console.WriteLine($"{finding.RuleSeverity} {finding.Code} {finding.Path} {finding.Message}");

Console.WriteLine(validation.IsValid ? "Valid" : "Invalid");
```

Processing failures set `Error`. Warnings and informational messages in
`Validations` do not invalidate the invoice. Check `RuleSeverity` to distinguish
them. The validator caches compiled stylesheets using [SaxonCS-HE](https://www.saxonica.com/).

- **XRechnung** uses KoSIT configuration **2026-08-31**, EN 16931 **1.3.16**
  and XRechnung Schematron **2.6.0**. Local validation covers standard UBL
  Invoice and CII. UBL CreditNote, extensions and CVD are outside its scope.
- **ZUGFeRD** uses the schemas, Schematron rules and code lists bundled for
  each release and profile. See the sources and licenses for
  [2.3.3](src/pax.XRechnung.NET/Resources/Zugferd/2.3.3/PROVENANCE.md)
  and [2.6](src/pax.XRechnung.NET/Resources/Zugferd/2.6/PROVENANCE.md).
- **Blazor WebAssembly** can validate offline once application assets load.
  The first validation compiles stylesheets on the calling thread and can
  block the browser UI. See the [browser probe and measurements](tools/Validator.WasmProbe/README.md).

## Java Schematron Validator

`XmlInvoiceValidator.ValidateSchematron` runs locally by default for XRechnung
UBL. To send the XML to a running [KoSIT server](https://github.com/itplr-kosit/validator-configuration-xrechnung/blob/master/docs/usage.md),
pass its URI explicitly.

```csharp
var remote = await XmlInvoiceValidator.ValidateSchematron(
    File.ReadAllText("xrechnung.xml"), new Uri("http://localhost:9090"));
```

The endpoint must return KoSIT's raw XML/HTML response. Browser clients also
require CORS access. Calling `InvoiceKositValidator.Validate(xmlText)` directly
uses `http://localhost:8080` by default.

## Changelog

<details open="open"><summary>v0.5.0</summary>

>- **Breaking change** — `GlobalTax`, `PayableAmount`, `Quantity`, `UnitPrice` and `LineTotal` changed from `double` to `decimal` in both DTO families and their interfaces. Update custom DTOs and the `tax` parameter in `LineToXml` and `InvoiceLineMapperBase.ToXml` overrides. `InvoiceMapperUtils.RoundAmount` now accepts only `decimal`. Use literals such as `19.0m`.
>- Create invoices with `InvoiceDraft`, calculate immutable `InvoiceModel` snapshots and edit imports with `InvoiceForms`.
>- Read, write and validate XRechnung 3.0.2 UBL and CII and ZUGFeRD 2.3.3 and 2.6 XML offline. Versioned targets cover Basic, EN16931 and Extended, with partial mapping for Extended.
>- Preserve project names, advice and billing references, direct debits, cards, multiple transfers, accounting VAT, tax points and object identifiers. Both supplied DTO families preserve absent payment instructions. Existing JSON defaults to the previous payment behavior.
>- Keep independent price declarations and check line amounts with exact arithmetic. Conversion diagnostics identify unsupported terms separately from source validation.
>- Add byte-preserving Factur-X extraction to the optional PDF integration. Core package dependencies are unchanged.
>- Replace QuestPDF with [miPDFlib](https://github.com/Mibuw/miPDFlib) for rendering Factur-X PDFs in `pax.XRechnung.Pdf`.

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

## Invoice MCP CLI tool (preview)

The [pax.XRechnung.Mcp package on NuGet](https://www.nuget.org/packages/pax.XRechnung.Mcp)
installs the `pax-invoice-mcp` stdio server. It exposes `generate_invoice` and
`validate_invoice` with diagnostics and retrievable XML, PDF, snapshot and
report resources. The tool is versioned separately from the library. Each
published package bundles its own library version. See the
[MCP verification results](tools/Invoice.McpProbe/RESULTS.md).

Use the .NET 10 SDK or newer to install the latest published preview from
NuGet.org. For an existing installation, replace `install` with `update`
and use the original tool directory.

```sh
dotnet tool install pax.XRechnung.Mcp --prerelease --tool-path ./artifacts/invoice-tools
```

### Create a sample PDF

After installation, run this command from the repository root with Python 3.

```sh
python tools/Invoice.McpProbe/generate_pdf.py
```

The script starts `pax-invoice-mcp`, calls `generate_invoice` with
[example-invoice.json](tools/Invoice.McpProbe/example-invoice.json) and prints
the full path to `invoice.pdf`. Each run creates a new folder under
`artifacts/invoices/host-files/`. To use your own invoice, append its JSON
file path to the command. This checkout uses miPDFlib with embedded Lato fonts.

### Build and verify a local preview

Install Python 3 and the .NET 10 SDK (or a newer SDK plus the .NET 10 runtime).
Then build the local package from this checkout.

```sh
python eng/verify-tool.py --output artifacts/tool-preview
```

The output directory must be new. This runs Release tests, packs the executable,
checks package contents and notices, and exercises an isolated installation plus
cold/warm `dnx` launches. Evidence and the `.nupkg` are retained in that directory.
It neither publishes packages nor changes your global tool installation.
The report records whether the source checkout contained uncommitted changes.
A public release should be rebuilt from a clean, committed revision.

To try that package with `dnx`, use an absolute output path.

```sh
dnx pax.XRechnung.Mcp@0.1.0-preview.3 --configfile artifacts/tool-preview/NuGet.Config --verbosity quiet -- --output-directory /absolute/path/invoices
```

On Windows, use a Windows absolute output path. `dotnet dnx` is an equivalent
launcher that avoids a `.cmd` wrapper in programmatic clients. SDK versions that
prompt for package execution may require their `--yes` option before `--` for
an unattended MCP client. Use that option only for a package you trust.
`dnx` needs the SDK and caches the package. It does not supply the .NET 10 runtime.
The generated NuGet configuration uses only the local feed.

For an installed executable, choose a new tool directory.

```sh
dotnet tool install pax.XRechnung.Mcp --version 0.1.0-preview.3 --tool-path ./artifacts/invoice-tools --configfile artifacts/tool-preview/NuGet.Config
./artifacts/invoice-tools/pax-invoice-mcp --help
./artifacts/invoice-tools/pax-invoice-mcp --version
```

### Run the installed server

Use `pax-invoice-mcp.exe` on Windows. The installed tool needs the .NET 10 runtime
but no SDK or package download to run. Retain the whole installation directory,
including `.store`. Linux x64 and Windows x64 are the verification targets.
Other platforms are not verified by this packaging change.

Configure your MCP client with the installed command and an absolute output path.

```json
{
  "mcpServers": {
    "invoice": {
      "command": "/absolute/path/invoice-tools/pax-invoice-mcp",
      "args": ["--output-directory", "/absolute/path/invoices"]
    }
  }
}
```

Help, version and diagnostics go to stderr. Stdout is reserved for MCP JSON-RPC.
Preview 3 accepts the legacy `--questpdf-license` option with a warning and
ignores its value. Remove the option before the next preview. See the
[MCP guide](tools/Invoice.McpProbe/README.md) for inputs and validation limits.

## License

The project is licensed under the [MIT License](LICENSE). The optional PDF
renderer uses [miPDFlib](https://github.com/Mibuw/miPDFlib) and PdfPig
(Apache-2.0) with embedded Lato fonts (SIL OFL 1.1). Third-party libraries,
fonts, schemas and validation rules retain their respective licenses.
See the [third-party notices](src/pax.XRechnung.Mcp/THIRD-PARTY-NOTICES.md).
