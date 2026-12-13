# Invoice generation with miPDFlib 1.9.0

Verified on 2026-12-13 with .NET 10.0.16 on Windows x64.

| Sample | Pages | Independent checks | veraPDF 1.30.4 PDF/A-3b |
| --- | ---: | ---: | --- |
| Mixed VAT | 2 | 324/324 | Passed |
| Line charge | 2 | 332/332 | Passed |
| Layout stress | 3 | 324/324 | Passed |

All three invoices passed UBL and CII validation. PdfPig and pypdf 6.21.4
recovered the exact validated XML. All seven rendered pages were compared
with the previous output. Page counts were unchanged, with alternating row
shading and different line breaks. The stress sample retained all twelve
paragraphs in order. The invalid input produced diagnostics without invoice
artifacts.

See the [reproduction instructions](README.md). The following results were
recorded before the migration and describe the former renderer.

## Historical QuestPDF results from 2026-12-01

Status: **implemented and verified for the documented POC scope on Windows x64**.
Structured inputs now produce a calculated snapshot, locally validated UBL/CII,
and a readable PDF/A-3b container containing the exact validated CII. The later
[stage-3 results](../Invoice.McpProbe/RESULTS.md) cover the stdio MCP host and
scripted client retrieval demonstration.

### Calculation and XML outcomes

The representative input has fractional quantities/prices, a line allowance,
two VAT rates and four document adjustments. Expected values are independently
specified in tests rather than derived by reusing the calculator.

| Value, EUR | Mixed VAT | With additional line charge |
| --- | ---: | ---: |
| Line 1 net | 47.64 | 48.75 |
| Line 2 net | 27.78 | 27.78 |
| Line 3 net | 75.09 | 75.09 |
| Line net total | 150.51 | 151.62 |
| Document allowances | 6.33 | 6.33 |
| Document charges | 3.27 | 3.27 |
| Tax-exclusive total | 147.45 | 148.56 |
| 7% taxable base / VAT | 27.32 / 1.91 | 27.32 / 1.91 |
| 19% taxable base / VAT | 120.13 / 22.82 | 121.24 / 23.04 |
| VAT total | 24.73 | 24.95 |
| Gross / payable | 172.18 | 173.51 |

The layout-stress input adds a twelve-paragraph German description to the first
line of the mixed-VAT case; its monetary values remain the same.

All three generated UBL invoices pass the repository's XSD and local XRechnung
3.0.2 rules (KoSIT configuration 2026-08-31, EN16931 1.3.16, XRechnung Schematron
2.6.0). All three CII invoices pass the bundled ZUGFeRD 2.3.3 / Factur-X 1.07.3
EN16931 schema and Schematron. The generation service returns artifacts only
after both formats pass.

The calculator preserves exact base-10 products until monetary rounding. Tests
cover half cents, VAT rounding once per group, a quantity infinitesimally below
one, a tiny exact negative amount masked by ordinary decimal multiplication,
high-precision VAT immediately below a half-cent threshold, and large inputs
whose intermediate decimal rounding would otherwise change the result by a
cent. Explicit monetary limits protect cent precision during aggregation.

### PDF and consistency outcomes

| Check | Mixed VAT | Line charge | Layout stress |
| --- | --- | --- | --- |
| Pages | 2 | 2 | 3 |
| veraPDF PDF/A-3b | Passed | Passed | Passed |
| veraPDF passed rules | 146 | 146 | 146 |
| veraPDF passed checks | 12,877 | 13,157 | 33,832 |
| veraPDF failed rules/checks | 0 / 0 | 0 / 0 | 0 / 0 |
| Independent artifact checks | 324 passed | 332 passed | 324 passed |
| Extracted CII equals validated CII bytes | Passed | Passed | Passed |
| Selected Factur-X attachment/XMP conventions | Passed | Passed | Passed |
| Snapshot, UBL and CII amounts/VAT/adjustments agree | Passed | Passed | Passed |
| Visual review of final rendered pages | Passed | Passed | Passed |

All seven final pages were inspected. Fractional prices/quantities, German
characters, line and document adjustments, VAT bases/taxes, totals and bank
instructions are legible. The long item description flows across pages, table
headers repeat, and adjustment reasons remain with their VAT labels. No clipping,
overlap or missing glyphs was observed. The stress description check extracts
the description column across page breaks so repeated headers and adjacent
numeric columns cannot hide missing words.

These are separate XML, PDF/A, selected container-metadata and content-agreement
checks, not a blanket claim of complete hybrid-invoice certification.

### Validation and regression coverage

Full suite: **161 passed, 0 failed, 0 skipped** (106 existing tests and 55 new
rich-invoice tests). Solution and generation-probe builds have zero warnings
and errors. Stage-1 verification still passes after making its inspector
reusable by the new probe.

Invalid/missing fields, null collections/items, unsupported VAT/payment cases,
duplicate line IDs, fractional-cent/negative adjustments, conflicting line VAT,
negative lines or taxable bases, numeric limits and overflow all yield input
diagnostics without a snapshot. A seller VAT identifier that passes structural
input checks but fails XML rule `BR-CO-09` demonstrates that the service retains
the calculated data and original rule findings while withholding **both** XML
artifacts. An independent negative check changing only UBL payable to `0.01`
is detected by the snapshot comparison.

The JSON runner's invalid-input demonstration returns exit code 1, retains the
input and actionable report, and writes no XML or PDF. The built-in invalid
case reports `INV-REQUIRED` at `Number` and `INV-UNSUPPORTED-VAT` at
`Lines[0].Vat`.

### Versions and retained evidence

Tested with SDK 11.0.100 targeting .NET 10, runtime 10.0.15, Windows x64 build
26300, QuestPDF 2026.9.2, bundled Lato fonts, pypdf 6.21.4 and veraPDF 1.30.4
on Java 11.0.12. The CII writer adds no third-party package dependency. Native
rendering and PDF operations use QuestPDF's bundled Skia/QPDF assets.

The final generated inputs, snapshots, UBL/CII/PDF files, hashes, extracted XML,
XMP/text, PNG page renders and raw validation reports are retained locally under
`artifacts/invoice-generation-final/{mixed-vat,line-charge,layout-stress}/`.
Generated outputs are ignored by Git and can be recreated with the
[README commands](README.md#reproduce-the-complete-proof), using a fresh output
directory. Each JSON verification report records hashes for the checked files.

| Final PDF | SHA-256 |
| --- | --- |
| Mixed VAT | `fdba7b76b0a8e065c1ae558e7bcee2fccfbd470c64ad129aeed8d6af9daf4e8b` |
| Line charge | `30f4d34a3e45de4f174009b1da30e591b2623252dbf2b9f5bf18a586f80fa74e` |
| Layout stress | `0c73d400ae48ae031df588562badc3e34ff12d528a300726595c4ac770ed0b35` |

PDF timestamps/identifiers can change on subsequent runs. Compare business
content and attachment bytes, not PDF byte equality between runs.

Additional reports:

- `artifacts/invoice-generation/regression/stage2-final.trx`.
- `artifacts/invoice-generation-verifier-negative/negative-verifier-report.json`.
- `artifacts/invoice-generation-invalid/custom/generation-report.json`.
- `artifacts/DecimalProbe/result.json`: the numerical counterexamples that
  motivated exact intermediates; these record the **old** behavior, now covered
  by passing regression tests.

Production licensing, other operating systems, self-contained publication,
trimming/AOT and broader tax/payment cases remain outside this proof. The MCP
host, tool-call equivalence and agent artifact retrieval remain stage 3.
