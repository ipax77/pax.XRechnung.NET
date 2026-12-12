# Rich invoice generation - stage 2

This implements [stage 2 of the agent-invoicing POC](../../docs/agent-invoicing-poc.md).
One calculator produces a detached invoice snapshot. The UBL writer, CII writer
and PDF renderer consume that snapshot without calculating their own totals.
The original simplified DTO/mapping API remains available.

## Projects and API

| Project | Responsibility |
| --- | --- |
| `src/pax.XRechnung.NET` | `Invoicing` input model, validation, decimal calculator, immutable snapshot and UBL mapping |
| `src/pax.XRechnung.CII` | CII writer and the validated two-format generation service |
| `src/pax.XRechnung.Pdf` | Optional QuestPDF 2026.9.2 renderer and Factur-X packaging |
| `tools/Invoice.GenerationProbe` | Reproducible local JSON-to-artifacts demonstration |

The optional PDF project now includes PdfPig 0.1.16 for
`InvoicePdfRenderer.ExtractInvoice(pdfBytes)`. The 0.5.0 probe checks the
extracted bytes against the validated CII before saving each final PDF.
The independent Python verifier also extracts the attachment. See the
[combined release results](../../docs/compatibility-0.5.0.md).

The new integrations are project references in this POC, not published NuGet
packages. The core library references neither integration, QuestPDF nor MCP.
The new integration projects are included in the solution build. Tests reference
CII but do not load QuestPDF; the probe exercises the native renderer separately.

For core-only calculation and UBL generation:

```csharp
using pax.XRechnung.NET.Invoicing;

InvoiceInput input = GetBusinessInputs();
var calculation = InvoiceCalculator.Calculate(input);
if (!calculation.IsValid)
{
    foreach (var diagnostic in calculation.Diagnostics)
        Console.WriteLine($"{diagnostic.Code}: {diagnostic.Path}: {diagnostic.Message}");
    return;
}
var snapshot = calculation.Invoice!;
var ubl = UblInvoiceGenerator.Serialize(snapshot);
// The low-level writer maps/serializes only. Validate before using the XML.
var validation = await pax.XRechnung.NET.XmlInvoiceValidator.ValidateSchematron(ubl);
```

For both formats, use the generation service, which calculates once and validates
both XML representations locally:

```csharp
using pax.XRechnung.CII;

var result = InvoiceXmlGenerationService.Generate(input);
if (!result.IsValid)
{
    // InputDiagnostics preserve codes, property paths, messages and severities.
    // UblValidation and CiiValidation preserve original XML validator findings.
    // Neither XML artifact is exposed unless BOTH formats pass.
    return;
}
File.WriteAllText("invoice.ubl.xml", result.UblXml!, new System.Text.UTF8Encoding(false));
File.WriteAllText("factur-x.xml", result.CiiXml!, new System.Text.UTF8Encoding(false));
```

Optional PDF generation uses the same snapshot:

```csharp
using pax.XRechnung.Pdf;

// Configure the QuestPDF license appropriate to your application before rendering.
var pdf = InvoicePdfRenderer.Render(result.Invoice!);
File.WriteAllBytes("invoice.pdf", pdf);
```

The PDF integration generates deterministic CII from that snapshot, validates it,
and embeds those exact bytes. Independent extraction checks verify that these
bytes equal the CII returned by the two-format service. This avoids accepting an
unrelated externally supplied XML attachment. Rendering sets no global license
or font settings; the probe chooses the Community license for this open-source
repository, disables system fonts and enables missing-glyph errors. Each
consumer must review [QuestPDF's applicable license](https://www.questpdf.com/license/).
The integration's MIT license does not replace QuestPDF's terms.

## Input and calculation contract

Input records are in `pax.XRechnung.NET.Invoicing`. A complete example is
[RichInvoiceSamples.cs](../../src/pax.XRechnung.NET.tests/RichInvoiceSamples.cs),
shared by the test suite and the probe. Each generated case retains its JSON
input, so it can also be edited and supplied through the command line.

- Ordinary invoices (type 380), one ISO invoice currency, positive quantities,
  nonnegative net unit prices and a price base quantity of one.
- Required invoice number, issue/due dates, buyer reference, seller/buyer names
  and addresses, and explicit electronic addresses/schemes. The seller also
  supplies its VAT registration and contact name, email and telephone.
- Explicit VAT category `S` with a positive rate no greater than 100. No VAT
  treatment is inferred from zero. Exempt, zero-rated and reverse-charge cases
  are rejected. The caller determines the applicable tax treatment.
- Bank transfer, payment means code `30`, with an IBAN. The IBAN receives
  format/checksum validation and is normalized in the snapshot; BIC, account
  holder and payment reference are optional. This does not verify bank ownership.
- Fixed allowances/charges have positive amounts of at most two fractional
  digits and a reason. Every document adjustment supplies its own VAT category
  and rate. A line adjustment inherits its line VAT; an explicitly conflicting
  VAT value is rejected.
- Currency, country, unit and endpoint-scheme codes are checked against the
  library's code lists. XML business rules are still applied after mapping;
  passing input validation alone does not establish invoice validity.

The calculation order is:

1. For each line, quantity times unit price plus fixed charges minus fixed
   allowances; round the resulting net amount to two decimals.
2. Sum the rounded lines. Group their net amounts by VAT category and rate,
   adding/subtracting document adjustments within the matching group.
3. Calculate and round VAT once per group. Sum those VAT amounts and add them
   to the invoice net amount to obtain gross/payable.

Monetary midpoints round away from zero. Internally, exact base-10 integer
coefficients preserve multiplication and adjustment precision until the final
cent rounding; this prevents an intermediate decimal rounding from moving a
value across a half-cent boundary. Public inputs and calculated money use
`decimal`. Quantity, price and rate inputs retain their decimal precision in
XML and the visible PDF. Fixed adjustments are never silently rounded.
Negative line amounts and negative VAT-group bases are
rejected. Prices, monetary intermediates and totals are limited to
`999999999999999999.99` in magnitude to preserve cents within decimal capacity;
out-of-range values and arithmetic overflow return actionable errors.

Calculated totals cannot be supplied by callers. The snapshot constructor is
internal; every collection is defensively copied and read-only. Mutating a
caller's original line or adjustment list after calculation cannot change XML
or PDF generated from the snapshot.

Prepayments, payment rounding, alternative price base quantities, credit notes,
percentage-discount allocation and broader tax/payment cases remain outside
this implementation. There is no MCP host yet.

The calculation order follows the supported
[line net amount rule](https://docs.peppol.eu/poacc/billing/3.0/rules/ubl-peppol/PEPPOL-EN16931-R120/),
[VAT group basis rule](https://docs.peppol.eu/poacc/billing/3.0/rules/ubl-tc434/BR-S-08/)
and [VAT rounding rule](https://docs.peppol.eu/poacc/billing/3.0/rules/ubl-tc434/BR-CO-17/).

## Reproduce the complete proof

From the repository root, with .NET 10 or later:

```powershell
dotnet restore pax.XRechnung.NET.sln
dotnet build pax.XRechnung.NET.sln --no-restore
dotnet test src/pax.XRechnung.NET.tests --no-build
dotnet run --project tools/Invoice.GenerationProbe -- artifacts/invoice-generation
```

Use a fresh output directory for each run. Built-in cases are `mixed-vat`,
`line-charge` and `layout-stress`. The last case adds a long German description
to the mixed-VAT input without changing monetary values. A rejected-input
example also retains diagnostics and demonstrates withholding artifacts.

For a custom structured input:

```powershell
dotnet run --project tools/Invoice.GenerationProbe -- artifacts/my-invoice path/to/input.json
```

Unknown JSON properties are rejected, so misspelled fields or unsupported
percentage adjustments cannot be silently ignored. Invalid business inputs
write a generation report, return a nonzero exit code and produce no invoice
XML or PDF. The output directory must be empty or absent to preserve earlier
evidence. The probe does not send, upload or automatically number invoices.

Independent PDF verification uses the stage-1 Python dependency and a locally
installed veraPDF CLI. Follow [the stage-1 setup](../Invoice.QuestPdfProbe/README.md#reproduce)
if those tools are not already available:

```powershell
python tools/Invoice.GenerationProbe/verify.py artifacts/invoice-generation --verapdf C:/tools/verapdf/verapdf.bat
pdftoppm -r 120 -png artifacts/invoice-generation/mixed-vat/invoice.pdf artifacts/invoice-generation/mixed-vat/page
pdftoppm -r 120 -png artifacts/invoice-generation/line-charge/invoice.pdf artifacts/invoice-generation/line-charge/page
pdftoppm -r 120 -png artifacts/invoice-generation/layout-stress/invoice.pdf artifacts/invoice-generation/layout-stress/page
```

The verifier checks the final PDF after packaging, exact attachment equality,
Factur-X metadata, values across the snapshot and both XML formats, and visible
fields/adjustments. It also checks independently specified expected totals.
Text extraction cannot prove visual alignment or clipping; inspect every rendered
page. Omitting veraPDF explicitly leaves PDF/A validity unverified.

The same Factur-X conventions and licensing/deployment constraints established
by [stage 1](../Invoice.QuestPdfProbe/README.md#container-conventions) apply.
Windows x64 is the tested deployment. Linux/macOS, trimming/AOT and standalone
publication remain unverified. Local test execution needs loopback networking
for the test host and the existing HTTP validator test; invoice generation and
validation remain offline after dependencies are restored.

## Retained evidence

Each sample directory retains `input.json`, `snapshot.json`,
`generation-report.json`, `invoice.ubl.xml`, `factur-x.xml` and final `invoice.pdf`.
Verification adds reports, extracted attachment/XMP/text and the raw veraPDF
report. `probe-report.json` records hashes and generator versions; external
checks remain unverified in that generation-time report and are recorded later
in the verification reports. Generated files are ignored under `artifacts/`.
[RESULTS.md](RESULTS.md) records the verified run and remaining scope.
