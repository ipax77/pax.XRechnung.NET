# POC: agent invoice generation with QuestPDF

Status: stages 1–3 implemented and verified locally on Windows x64, including a
scripted stdio client workflow and a [live local Gemma trial](../tools/Invoice.McpProbe/LMSTUDIO-RESULTS.md).
See the [MCP host and probe](../tools/Invoice.McpProbe/README.md),
its [recorded results](../tools/Invoice.McpProbe/RESULTS.md), the [rich generation API and probe](../tools/Invoice.GenerationProbe/README.md),
its [recorded results](../tools/Invoice.GenerationProbe/RESULTS.md), and the earlier
[QuestPDF feasibility results](../tools/Invoice.QuestPdfProbe/RESULTS.md).

Date: 2026-12-01

## Goal

Demonstrate a local agent generating validated invoice XML and PDF from structured
business data, using `pax.XRechnung.NET` as the foundation. The reusable invoice
engine should support richer invoices than BeInX, while BeInX remains a
lightweight freelancer application using its existing simplified API.

The richer API is additive in `src/pax.XRechnung.NET/Invoicing`. Optional CII
generation and PDF rendering live in `src/pax.XRechnung.CII` and
`src/pax.XRechnung.Pdf`. The reproducible stage-2 runner lives under
`tools/Invoice.GenerationProbe`. The original stage-1 experiment remains under
`tools/Invoice.QuestPdfProbe`; its fixture projection is separate from the richer
public API. The stdio executable lives in `src/pax.XRechnung.Mcp`, its protocol
tests in `src/pax.XRechnung.Mcp.tests`, and its reproducible client probe in
`tools/Invoice.McpProbe`.

## Architecture

| Layer | Responsibility |
| --- | --- |
| Invoice library | Rich invoice model, calculations, UBL mapping and serialization, validation, and code lists |
| Optional format and rendering integrations | CII generation and QuestPDF rendering, including PDF/A-3b packaging |
| Local MCP host | Accept structured input, call the generation service, and return artifacts and actionable diagnostics |
| BeInX | Continue providing its simplified workflow through the existing library API |

Add the richer model alongside the existing DTOs. Use `decimal` for amounts,
prices, quantities, and tax rates. Calculate totals centrally and have the XML
writers and PDF renderer consume the same calculated invoice snapshot. Callers
provide the business inputs; calculated totals are the engine's responsibility.

Keep QuestPDF and MCP dependencies in separate integration projects so the core
library remains usable without them. Preserve the existing simplified public API
and its compatibility tests.

The XML models represent per-line VAT, multiple VAT subtotals, line adjustments,
and additional monetary totals. Stage 2 adds document-level adjustments and
their tax category to those models. The simplified DTO mapper does not expose
all of these capabilities. CII generation is implemented in its separate
integration, using the core library's existing local ZUGFeRD CII validator.

## Initial scope

- Ordinary invoices with one invoice currency and bank-transfer payment details.
- Explicit VAT category and rate per line, demonstrated with mixed standard VAT
  rates.
- Fixed-amount line and document discounts and charges. Each document adjustment
  explicitly identifies its VAT category and rate.
- Caller-supplied seller, buyer, payment details, dates, and invoice number.
- XRechnung UBL XML and a human-readable PDF/A-3b invoice containing ZUGFeRD
  EN16931 CII XML, with matching business data and totals.
- Local processing without a browser or hosted invoice service.

Tax treatment must be explicit. The richer API must not inherit the simplified
mapper's assumption that zero tax means the German small-business exemption.
Only tax cases covered by the POC are advertised as supported; unsupported cases
produce actionable errors.

Customer storage, automatic numbering, sending, payment tracking, recurring
invoices, credit notes, and percentage-discount allocation are outside this first
POC. Broader payment methods and tax cases can follow as separate extensions.

## Staged proofs

### 1. QuestPDF feasibility

Use [QuestPDF 2026.9.2](https://www.nuget.org/packages/QuestPDF/2026.9.2) in a
small local .NET probe. Generate a readable invoice PDF/A-3b, attach a known-valid
CII invoice, and supply matching invoice metadata and display data.

Evaluate the documented PDF/A setting, attachment API, and XMP extension API.
The [official ZUGFeRD example](https://www.questpdf.com/examples/zugferd.html)
targets version 2.1; adapt the metadata and attachment conventions to the target
profile rather than assuming that example establishes compatibility. Align the
CII output with the library's existing ZUGFeRD 2.3.3 / Factur-X 1.07.3 EN16931
validation support.

Record the package version, native dependencies, licensing conditions, generated
sample, and validation results. This evaluates the local .NET process;
browser/WASM support is not required. QuestPDF remains a candidate until the
generated artifacts pass the checks below.

### 2. Richer invoice generation

Implement a narrow path from structured invoice data through calculation to UBL,
CII, and QuestPDF output. Demonstrate mixed VAT and fixed-amount line/document
adjustments using the richer API, independently of the global-tax mapper.

Validate the generated UBL and CII locally. Embed the exact validated CII bytes
into the PDF and validate the final PDF artifact after attachment and metadata
processing. Use one calculated snapshot for both XML formats and the visible
invoice, including the VAT breakdown and payable amount.

### 3. Local agent integration

Expose the proven generation service through a local stdio MCP host:

| Operation | Input | Result |
| --- | --- | --- |
| `generate_invoice` | Structured invoice data | Generated artifacts, calculated totals, and validation report |
| `validate_invoice` | Supported invoice XML | Structured validation findings |

Preserve validation rule codes, paths, messages, and severities. Return artifact
references usable by the client. The host contains no duplicate invoice
calculations and does not require an LLM inside the generation service.

Demonstrate an agent selecting the invoice tool, supplying complete structured
data, handling a validation failure, and retrieving the generated files.

Implemented with the official C# MCP SDK 2.4.0. Both an SDK client integration
test and a separate JSON-RPC probe exercise discovery, corrective retry, inline
XML validation, and artifact retrieval. A subsequent live Gemma trial exercises
model tool selection through LM Studio's local API, with business-field comparison
and corrective retry; client UI behavior remains unverified. Independent PDF
checks run on the retrieved files; the host reports per-call PDF validation as
unverified because it does not invoke veraPDF itself.

## Acceptance criteria

- [x] A representative invoice with two VAT rates, fractional quantities/prices,
  a line discount, and document discounts/charges passes the applicable UBL and
  CII validators. Include a line charge in an additional case.
- [x] Calculator results match independently specified expected totals for the
  representative cases, including fractional values and mixed-VAT adjustments.
- [x] Calculated totals and VAT breakdowns agree across both XML representations
  and the visible PDF.
- [x] The final PDF passes independent PDF/A-3b validation with veraPDF.
- [x] Extracting the embedded XML reproduces the exact validated CII bytes.
- [x] Attachment naming, associated-file relationship, and XMP metadata match the
  selected ZUGFeRD profile.
- [x] Multi-page invoices, long descriptions, and German characters render
  legibly without clipping or missing glyphs.
- [x] Missing required data, inconsistent adjustments, and unsupported cases
  produce actionable errors rather than apparently successful documents.
- [x] MCP and direct service calls produce equivalent invoice content; identical
  PDF bytes are not required for timestamps or generated identifiers.
- [x] Existing simplified-API tests continue to pass.

Checked items refer to the recorded representative cases on Windows x64, with
standard-rated VAT (`S`), payment means `30`, fixed adjustments, and the numeric
limits documented by the new API. Other tax/payment cases remain unsupported;
this evidence is not a blanket claim of hybrid-invoice certification.

## POC report and decision

Retain the sample inputs, generated artifacts, dependency versions, reproduction
commands, and validation reports. Report separate outcomes for:

1. UBL and CII XML validity.
2. Final PDF/A-3b validity.
3. Invoice-container metadata and attachment correctness.
4. Agreement between calculated data, the visible invoice, and embedded XML.
5. Local deployment and the agent's ability to retrieve artifacts.

Record unrun checks as unverified. XML validation alone does not establish PDF/A
or complete hybrid-invoice conformance. Adopt QuestPDF only after evaluating the
results, deployment requirements, and applicable licensing terms. A failed
renderer trial should leave the core invoice and MCP interfaces reusable with
another renderer.

## References

- [QuestPDF document operations](https://www.questpdf.com/concepts/document-operations.html)
- [QuestPDF document settings](https://www.questpdf.com/concepts/document-settings.html)
- [QuestPDF ZUGFeRD example](https://www.questpdf.com/examples/zugferd.html)
- [QuestPDF licensing](https://www.questpdf.com/license/)
- [MCP C# SDK](https://github.com/modelcontextprotocol/csharp-sdk)
- [veraPDF](https://verapdf.org/)
