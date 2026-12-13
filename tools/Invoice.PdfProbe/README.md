# miPDFlib invoice feasibility probe

Stage 1 of [the agent-invoicing POC](../../docs/agent-invoicing-poc.md) runs
on .NET 10 using [miPDFlib 1.9.0](https://www.nuget.org/packages/miPDFlib/1.9.0).
The standalone probe uses the same layout, fonts and Factur-X packaging as
the optional PDF integration. It reads a pinned CII fixture directly to
preserve its original bytes.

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
general CII importer. There is intentionally no
arbitrary XML input option. Rich business inputs, central calculations,
adjustments, UBL/CII generation, bank-transfer details and MCP belong to stages
2 and 3.

## Reproduce

Run from the repository root with .NET 10 or later installed:

```powershell
dotnet restore tools/Invoice.PdfProbe
dotnet run --project tools/Invoice.PdfProbe -- artifacts/invoice-pdf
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
./artifacts/invoice-probe-venv/Scripts/python.exe -m pip install -r tools/Invoice.PdfProbe/requirements.txt
./artifacts/invoice-probe-venv/Scripts/python.exe tools/Invoice.PdfProbe/verify.py artifacts/invoice-pdf --verapdf C:/tools/verapdf/verapdf.bat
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
pdftoppm -r 120 -png artifacts/invoice-pdf/official/invoice.pdf artifacts/invoice-pdf/official/page
pdftoppm -r 120 -png artifacts/invoice-pdf/layout-stress/invoice.pdf artifacts/invoice-pdf/layout-stress/page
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
| PDF/A setting | `PDF/A-3b` |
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

[FacturX.Attach](https://github.com/Mibuw/miPDFlib/blob/main/docs/guide/attachments.md)
with `FacturXProfile.EN16931` generates the PDF/A-3b metadata, XMP extension
schema and associated file in memory. PdfPig extracts the attachment for a
byte comparison before the probe saves each PDF.

## Fonts and licensing

The renderer embeds Lato Regular, SemiBold and Bold from
[Google Fonts](https://github.com/google/fonts/tree/main/ofl/lato) under the
[SIL Open Font License](../../src/pax.XRechnung.Pdf/Fonts/OFL.txt).
No system font installation or license selection is required. Characters
outside the font's coverage cause a rendering error with the Unicode code
point. miPDFlib is managed code under the
[Apache License 2.0](../../src/pax.XRechnung.Pdf/miPDFlib/LICENSE).
See its [NOTICE](../../src/pax.XRechnung.Pdf/miPDFlib/NOTICE) for attributions.
