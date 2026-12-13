# FeRD fixture rendering with miPDFlib 1.9.0

Verified on 2026-12-13 with .NET 10.0.16 on Windows x64.

The official fixture passed all 67 checks on one page. The stress fixture
passed all 68 checks on three pages. Both final PDFs passed veraPDF 1.30.4
with the PDF/A-3b profile. PdfPig and pypdf 6.21.4 recovered the exact CII
bytes. The invalid payable amount still produced rule diagnostics.

All four pages were rendered with Poppler and compared with the earlier
output. The table now uses alternating row shading. The stress invoice
keeps description paragraphs together and starts its second item on page
three. The repeated headers, totals and notes were legible on both samples.

See the [reproduction instructions](README.md). The following results were
recorded before the migration and describe the former renderer.

## Historical QuestPDF results from 2026-12-01

Decision: **proceed with QuestPDF as the renderer candidate for stage 2**.
The local rendering/packaging path passes the stage-1 experiment. This is not
production adoption or completion of the full invoicing POC. Consumer licensing,
additional platforms, rich inputs and end-to-end agent retrieval remain open.

### Environment and inputs

| Component | Tested version |
| --- | --- |
| OS/process | Windows build 26300, x64 |
| .NET SDK/runtime | 11.0.100 / 10.0.15; target net10.0 |
| QuestPDF | 2026.9.2, Community license for this open-source probe |
| PDF internals/text inspection | pypdf 6.21.4 |
| Independent PDF/A validator | veraPDF 1.30.4, Java 11.0.12 |
| XML validator | Repository ZUGFeRD 2.3.3 / Factur-X 1.07.3 EN16931 resources |
| Fonts | Package-bundled Lato; system fonts disabled |

Native Skia and QPDF libraries loaded successfully from the NuGet package.
Neither a browser nor a hosted rendering service was used. The existing BeInX
renderer was inspected read-only and informed the pagination and attachment
checks; it was not modified.

The official fixture is invoice 471102, dated 2018-03-05, from Lieferant GmbH
to Kunden AG Mitte. Independently specified expectations are:

| Item | Net EUR | VAT rate | VAT EUR |
| --- | ---: | ---: | ---: |
| 20 x 9.90, Trennblätter A4 | 198.00 | 19% | 37.62 |
| 50 x 5.50, Joghurt Banane | 275.00 | 7% | 19.25 |
| Total | 473.00 | | 56.87 |

Gross and payable are **529.87 EUR**; document charges, allowances and prepayment
are zero. The layout-stress fixture adds twelve German description paragraphs
to the first item without changing amounts. It is separately validated.

### Separate outcomes

| Proof | Official sample | Layout-stress sample |
| --- | --- | --- |
| Local CII XSD + Schematron | Passed | Passed |
| UBL generation/validation | Not implemented in this stage | Not implemented in this stage |
| Final PDF/A-3b, veraPDF | Passed, 146 rules / 9,302 checks, zero failures | Passed, 146 rules / 32,382 checks, zero failures |
| Attachment bytes equal validated CII | Passed | Passed |
| Selected Factur-X attachment/XMP conventions | Passed | Passed |
| Independent container/text checks including veraPDF | 67 passed | 68 passed |
| Pages | 1 | 3 |
| Visual review using rendered final pages | Passed | All three pages passed |

Visual review checked German glyphs, row/amount alignment, readable totals,
repeating table headers, page numbers and a single long item description flowing
onto the next page. There was no visible clipping or overlap. Extracted-field
checks support this review but do not independently prove visual semantics.

The renderer displays the same validated CII values, including both VAT
subtotals. This experiment does not yet test agreement with a new calculator
or a generated UBL representation. Full hybrid-invoice certification beyond
the tested container conventions is not claimed.

Negative checks passed:

- Changing the payable amount to 1.00 produces rule `FX-SCH-A-000122`
  (`BR-CO-16`) with the original error severity, XML path and message.
- Mutating the final embedded XML is detected by the byte-equality checks.
- Changing the final XMP profile to BASIC is detected by the profile check.

Existing regression suite: **106 passed, 0 failed, 0 skipped**. The first
sandboxed attempt was interrupted because the HTTP test waited for its local
loopback server; the complete run with loopback access passed. The probe builds
with zero warnings and errors.

### Retained evidence and reproduction

Final artifacts and machine-readable reports for this run are in
`artifacts/invoice-questpdf-verified/{official,layout-stress}/`. Each contains
the final PDF, exact input/extracted XML, display projection, local XML report,
veraPDF XML report, independent verification report, extracted XMP/text and
rendered PNG pages. Generation metadata and the negative XML report are in the
parent directory. These generated files are intentionally ignored by Git.

| Artifact | SHA-256 |
| --- | --- |
| Official CII | `8cdc72bb82ac87d8a320f8324352a7b290a88a604b6349be6cc3b5e8bf39baab` |
| Layout-stress CII | `aeaaf08e76913a0c1bd4a0ae3ebe2732f216dbaec01d8b1553c471faffa04f88` |
| Official final PDF | `557fa1a3e295166c1fbbaeef04c437d2b316a89b29d11b722186ed0c8e0e46f7` |
| Layout-stress final PDF | `fe840740f7bc82bab767ca43c87fccfb65bd5b4d1c0d0186f29f3b1e18194daf` |

PDF hashes are specific to this run: generated identifiers and timestamps may
change. Compare invoice content and XML attachment bytes across runs.

Additional evidence is retained at:

- `artifacts/invoice-questpdf-final/regression/questpdf-regression.trx`.
- `artifacts/invoice-questpdf-negative/negative-verifier-report.json` and the
  two deliberately modified PDFs used to check the verifier.
- `artifacts/verapdf/`: official installer, unattended-install configuration
  and workspace-local CLI installation.

The [pinned veraPDF installer](https://software.verapdf.org/releases/1.30/verapdf-greenfield-1.30.4-installer.zip)
has SHA-256 `04415ef3f149526a3048b9889723e81320ddf013bd891bcc7f0f297f3eadcc23`.
No global installation was made.

Follow the [README commands](README.md#reproduce) with a new output directory.
This run used the same `dotnet run`, Python verifier and `pdftoppm` commands;
the verifier received `artifacts/verapdf/cli/verapdf.bat` and the preinstalled
Python runtime supplying pypdf 6.21.4.

### Remaining proofs

Stage 2 must supply the decimal-rich input model and central calculated
snapshot, mixed-VAT fractional quantities/prices, line/document discounts and
charges, bank-transfer data, UBL and CII generation, actionable input errors,
and cross-format agreement. Stage 3 must supply the stdio MCP service and agent
retrieval demonstration. Other operating systems, self-contained publication,
trimming/AOT and browser execution were not tested. No browser support is
required by this POC.
