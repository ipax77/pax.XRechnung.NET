# QuestPDF invoice feasibility probe

Stage 1 of [the agent-invoicing POC](../../docs/agent-invoicing-poc.md), using
**QuestPDF 2026.9.2** in a local **.NET 10** process. This project is deliberately
outside the library solution, like the existing WASM probe. It does not add
renderer dependencies to the core library or establish the later integration
project structure.

## What it proves

The probe validates the official FeRD EN16931 CII fixture using the library's
existing ZUGFeRD 2.3.3 / Factur-X 1.07.3 validator, projects its business values
into a readable invoice, and attaches the original XML bytes to the PDF. The
fixture hash is pinned to prevent silently changing the evidence. A second case
adds a long German product description to that fixture, validates it again, and
exercises a table row flowing across pages. Neither case calculates new totals.

Both PDFs show the seller/buyer identifiers and addresses, invoice and delivery
dates, product identifiers, quantities and prices, explicit line VAT categories
and rates, VAT subtotals, monetary totals, payment terms and invoice notes.
The official fixture has no bank account; this probe does not invent one.

`FixtureInvoice` is an internal projection for these controlled fixtures, not a
general CII importer or the future rich invoice model. There is intentionally no
arbitrary XML input option. Rich business inputs, central calculations,
adjustments, UBL/CII generation, bank-transfer details and MCP belong to stages
2 and 3.

## Reproduce

Run from the repository root with .NET 10 or later installed:

```powershell
dotnet restore tools/Invoice.QuestPdfProbe
dotnet run --project tools/Invoice.QuestPdfProbe -- artifacts/invoice-questpdf
```

The output directory must be absent or empty. Use another directory for another
run; the probe preserves previous evidence. It exits nonzero on validation,
rendering or fixture-expectation failures. CII validation occurs before PDF
generation. The original validator codes, paths, messages and severities are
retained in JSON, including a deliberately inconsistent payable-amount case.

For independent checks, install the pinned Python dependency in a local virtual
environment and supply a local [veraPDF CLI](https://docs.verapdf.org/install/):

```powershell
python -m venv artifacts/invoice-probe-venv
./artifacts/invoice-probe-venv/Scripts/python.exe -m pip install -r tools/Invoice.QuestPdfProbe/requirements.txt
./artifacts/invoice-probe-venv/Scripts/python.exe tools/Invoice.QuestPdfProbe/verify.py artifacts/invoice-questpdf --verapdf C:/tools/verapdf/verapdf.bat
```

On Linux/macOS, use `artifacts/invoice-probe-venv/bin/python` and the `verapdf`
launcher. Java is needed by veraPDF, not by the renderer. Omitting `--verapdf`
runs the container/text checks and explicitly leaves PDF/A validity unverified.

The verifier inspects the final `invoice.pdf`, extracts the attachment byte for
byte, checks the document-level associated file and name tree, checks MIME and
Factur-X XMP including the extension schema, and compares extracted display
values with the XML. It returns nonzero on a failed check. Text presence cannot
establish correct table alignment or visual legibility; render and inspect every
page separately, for example with Poppler:

```powershell
pdftoppm -r 120 -png artifacts/invoice-questpdf/official/invoice.pdf artifacts/invoice-questpdf/official/page
pdftoppm -r 120 -png artifacts/invoice-questpdf/layout-stress/invoice.pdf artifacts/invoice-questpdf/layout-stress/page
dotnet test src/pax.XRechnung.NET.tests/pax.XRechnung.NET.tests.csproj
```

The existing HTTP validator test requires local loopback networking. If running
under a restricted environment, enable it for that test run. The sample invoice
data and XML validation never require network access after package restore.

## Retained outputs

Each of `official/` and `layout-stress/` contains:

- `factur-x.xml`: exact validated CII bytes used for the attachment.
- `display-data.json`: the decimal-valued display projection read from that XML.
- `validation.json`: local CII schema and Schematron findings.
- `invoice-base.pdf`: PDF/A generation before attachment/metadata operations.
- `invoice.pdf`: final invoice container; validate and distribute this file.
- After verification: `verification-report.json`, extracted XML, XMP and text;
  with veraPDF, its raw XML report and stderr are also retained.

`probe-report.json` records runtime, package version, hashes, expected amounts
and stage boundaries. It records external checks as unverified at generation
time; `verification-report.json` is the subsequent independent result for its
recorded final-PDF hash. `negative-validation.json` retains the failed payable
amount rule. Generated outputs live under the repository's ignored `artifacts/`
directory; [RESULTS.md](RESULTS.md) retains the measured outcome in source control.

## Container conventions

The official ZUGFeRD 2.3.3 specification, sections 5.2-5.3 (printed pages
22-27), supplies the profile-specific conventions:

| Field | Value |
| --- | --- |
| PDF/A setting | `PDFA_Conformance.PDFA_3B` |
| Attachment name, `/F`, `/UF` | `factur-x.xml` |
| MIME | `text/xml` |
| Catalog `/AF` relationship | `Alternative` (German EN16931 invoice) |
| Factur-X XMP namespace | `urn:factur-x:pdfa:CrossIndustryDocument:invoice:1p0#` |
| `DocumentType` | `INVOICE` |
| `DocumentFileName` | `factur-x.xml` |
| `Version` | `1.0` (the XMP value, not `1.07.3` or `2.3.3`) |
| `ConformanceLevel` | `EN 16931` |

The source is the official `ZF233_EN_01.zip` already used by the library; see
[fixture and schema provenance](../../src/pax.XRechnung.NET/Resources/Zugferd/2.3.3/PROVENANCE.md).
`factur-x-metadata.xml` declares all four custom properties in the PDF/A XMP
extension schema. `DocumentOperation.ExtendMetadata` preserves the base XMP.
The [QuestPDF example](https://www.questpdf.com/examples/zugferd.html) targets
ZUGFeRD 2.1; its `Source` relationship is not copied into this German EN16931 case.

## Dependencies and licensing

The pinned NuGet package supplies Lato fonts and the native `questpdf_skia` and
`questpdf_qpdf` libraries. Its `net10.0` target adds no further managed package
dependencies. The package includes Windows x86/x64/arm64, Linux x64/arm64,
Linux musl x64, and macOS x64/arm64 native assets; only Windows x64 was exercised
here. Native-library loading, platform compatibility and font coverage still
need verification on any deployment target. The probe disables system fonts
and fails on missing glyphs. It uses no browser or Node runtime.

The probe selects the Community license for this MIT open-source repository.
QuestPDF has its own license; the core library's MIT license does not convey
QuestPDF rights to every consumer. Review the [license selection guide](https://www.questpdf.com/license/guide.html),
[Community terms](https://www.questpdf.com/license/community.html) and
[commercial/evaluation terms](https://www.questpdf.com/license/professional-enterprise.html)
before production adoption. Community eligibility includes qualifying open-source
projects and organizations below the stated revenue threshold, with exclusions.
The separate commercial evaluation permits limited internal nonproduction use.
These are the July 2026 terms included in the pinned package, reviewed 2026-12-01.

See also the [pinned package](https://www.nuget.org/packages/QuestPDF/2026.9.2),
[release notes](https://github.com/QuestPDF/QuestPDF/releases/tag/2026.9.2),
[document settings](https://www.questpdf.com/concepts/document-settings.html),
and [document operations](https://www.questpdf.com/concepts/document-operations.html).

## BeInX reference

The existing sibling BeInX project was inspected read-only. Its browser-based
`pdf-lib` renderer under `src/BlazorInvoice.Pdf/Typescript/` provides useful
invoice layout and attachment test patterns. Its `pdf-a3-converter.ts` currently
uses `invoice.xml`, `application/xml` and basic PDF/A metadata without the
Factur-X extension. Those settings are not reused for this profile.
`pdf-generator.ts` calculates its summary with one global tax rate; this probe
instead displays the validated XML's separate VAT subtotals. Its single-row
description pagination motivated the multi-page description case here.

BeInX's `src/beinx.db/Services/ZugferdMapper.cs` is a useful reference for the
later CII integration, but its global-tax and small-business assumptions do not
define the richer API's supported tax treatment.
