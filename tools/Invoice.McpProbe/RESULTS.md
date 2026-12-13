# MCP preview 3 with miPDFlib 1.9.0

Verified on 2026-12-13 with .NET 10.0.16 on Windows x64. All 390 core
and 28 MCP tests passed in Release. The local `0.1.0-preview.3` tool
package declared MIT and included the license, third-party notices and
managed PDF renderer. The package check found no QuestPDF binaries or
dependencies. A legacy client using `--questpdf-license` connected
successfully and received a deprecation warning on stderr.

The isolated tool installation and both cold and warm `dnx` launches
generated, validated and retrieved all three sample invoices. The installed
tool's PDFs passed all 980 independent checks, including validation with
veraPDF 1.30.4 under the PDF/A-3b profile. This run used the scripted client.
No package was published.

See the [reproduction instructions](README.md). The following results were
recorded before the migration and describe the former renderer.

## Historical QuestPDF results from 2026-12-01

Status: **implemented and verified locally on Windows x64**. The stdio host
exposes `generate_invoice` and `validate_invoice`, delegates to the existing
invoice services, and returns files through local paths and MCP resources.
Stages 1 and 2 were committed first as `dba94da`.

### Protocol and service proof

The host uses `ModelContextProtocol` 2.4.0, Microsoft.Extensions.Hosting 10.0.15,
and the existing QuestPDF 2026.9.2 integration. It targets .NET 10; local checks
used SDK 11.0.100 and runtime 10.0.15. MCP protocol 2025-11-25 was negotiated by
the independent JSON-RPC client.

Both the official SDK client tests and a separate standard-library Python client
ran against a real child stdio process. Discovery returned exactly the two
requested tools and the nested invoice schema. The clients submitted incomplete
input, received an actionable `INV-REQUIRED` diagnostic, corrected the input,
generated invoices, and retrieved the artifacts. The SDK test also corrected an
unsupported VAT category before generation.

For all three representative invoices, the Python client verified:

- Calculated totals and VAT breakdown match direct-service reference snapshots.
- UBL and CII match the direct-service XML bytes exactly.
- All five resources can be read; their bytes match their local files, sizes, and
  SHA-256 hashes. PDF resources decode correctly from base64.
- Both XML formats pass validation through `validate_invoice`.
- Malformed XML returns a structured tool error.
- All fifteen artifacts appear in resource discovery, and stdin EOF shuts the
  host down with exit code zero.

This stage-3 proof demonstrates a scripted agent/client workflow. The subsequent
[live Gemma trial](LMSTUDIO-RESULTS.md) exercises model tool selection through
LM Studio's local API; client UI behavior remains unverified. No model or remote
service is part of the host implementation.

### Artifact proof

The independent inspector ran against the exact files retrieved through MCP,
including PDFs after embedding and metadata processing. These were compared
against the same business inputs and independently specified expected totals
used by stage 2.

| Check | Mixed VAT | Line charge | Layout stress |
| --- | --- | --- | --- |
| Payable, EUR | 172.18 | 173.51 | 172.18 |
| Pages | 2 | 2 | 3 |
| UBL and CII local validation | Passed | Passed | Passed |
| Content/container checks | 324 passed | 332 passed | 324 passed |
| veraPDF PDF/A-3b | Passed | Passed | Passed |
| veraPDF passed rules | 146 | 146 | 146 |
| veraPDF passed checks | 12,877 | 13,157 | 33,832 |
| veraPDF failed rules/checks | 0 / 0 | 0 / 0 | 0 / 0 |
| Extracted attachment equals validated CII | Passed | Passed | Passed |
| Visual review of every rendered page | Passed | Passed | Passed |

All seven pages were rendered and inspected. German characters, fractional
values, adjustment reasons, VAT breakdowns, totals, and payment details are
legible. The long description continues across pages under repeated headers,
with no observed clipping, overlap, broken glyphs, or missing content. The mixed
VAT example retains the renderer's sparse second page for payment details.

SHA-256 of the final retrieved PDFs:

| Sample | SHA-256 |
| --- | --- |
| mixed-vat | `f37c31d92cfd16da36e344451dd03d6cc688db69d867f4319975560f95eb300b` |
| line-charge | `e3d82d2da5771ac950993a74083a96c5768890f24ec5c36ca58561eed2f65d8a` |
| layout-stress | `c5b98a719b9145c6425a35fd7c1e7746f8331da1c17f768532497c9bc32e8798` |

The host deliberately reports per-call PDF validation as `unverified`; it does
not invoke veraPDF. The passing external results above apply to these retained
samples. They are separate XML, PDF/A, selected container-metadata, and content
checks, not a blanket claim of complete hybrid-invoice certification.

### Tests and retained evidence

**184 tests passed, zero failed or skipped:** 161 existing core/rich-invoice tests
and 23 new MCP tests. The solution builds with zero warnings and errors. The
shared artifact inspector still passes all 980 stage-2 checks after adding support
for MCP's camelCase snapshots and validation reports.

MCP coverage includes official client discovery, corrective retries, field/null
errors, preservation of rule codes/paths/severities, withholding artifacts on XML
validation failure, BOM-prefixed XML, duplicate JSON field casing, XML nesting
limits, DTD rejection, unknown resource/traversal rejection, file-integrity checks,
fresh generation directories, session-only resource registration, and clean EOF.

Evidence retained locally under ignored `artifacts` directories:

- `invoice-mcp-verified/probe-report.json`, `discovered-tools.json`, and
  `failed-invoice-response.json`: independent protocol workflow.
- `invoice-mcp-verified/{mixed-vat,line-charge,layout-stress}/`: inputs, retrieved
  files, generation response, inspection reports, veraPDF report, extracted text,
  and rendered pages.
- `invoice-mcp-verified/regression/stage3-core.trx`: 161 existing tests.
- `mcp-tests/results/stage3-mcp.trx`: 23 MCP tests.
- `mcp-tests/stdio-*/`: SDK client round-trip outputs and repeated generations.

See [reproduction and client setup](README.md). Files persist after host exit;
resource URIs are registered only for the generating process. The host has no
automatic retention policy. Only the documented positive-invoice VAT/payment
scope and Windows x64 deployment were verified.
