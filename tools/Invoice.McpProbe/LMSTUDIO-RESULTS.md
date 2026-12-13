# Historical Gemma trial with QuestPDF — 2026-12-01

**A live local model successfully generated the complete sample invoice through
the stdio MCP host after one correction to its structured-input mapping.**

Model: `google/gemma-4-e4b`, Q4_K_M, loaded in LM Studio with a 50,176-token
context. The sample used the loopback API at `127.0.0.1:1234`, temperature zero,
and the real MCP-discovered tool schemas. No model was downloaded or reloaded,
and no LM Studio configuration was changed.

The Python bridge in `lmstudio_probe.py` translates model function calls into
MCP requests. Gemma selected and populated `generate_invoice`; the bridge
executed that call, supplied the real result back to Gemma, retrieved resources,
and independently invoked XML validation. This verifies live model tool use
through the API, rather than operation of LM Studio's chat UI.

## Observed behavior

The initial prose trial failed to complete within four calls. Mapping errors
included an unsupported line `note` field, missing seller contact name, and a
misplaced adjustment with inconsistent VAT. The host rejected those calls with
actionable findings and no published artifacts.

A structured-JSON trial produced valid XML and correct totals but omitted the
first line's optional description. XML validity does not detect missing optional
facts from the original user request. The final probe therefore checks the
calculated snapshot against the original fixture, independently of the model's
submitted input.

In the retained verified run:

1. Gemma called `generate_invoice`; the output was valid but omitted the line
   description. The comparison identified `invoice.lines[0].description`.
2. The bridge supplied that precise discrepancy to Gemma. Gemma called the tool
   again and preserved every original business field, including German text,
   optional fields, all three lines, and all adjustments.
3. Gemma returned the corrected generation's actual file paths and payable
   amount, distinguishing XML validity from the tool's unverified PDF/A status.

The three model responses took approximately 16.3, 19.7, and 4.7 seconds. This is
one observed successful corrected run, not a reliability benchmark.

## Verified output

| Value | EUR |
| --- | ---: |
| Line net total | 150.51 |
| Document allowances / charges | 6.33 / 3.27 |
| Tax-exclusive total | 147.45 |
| 7% taxable base / VAT | 27.32 / 1.91 |
| 19% taxable base / VAT | 120.13 / 22.82 |
| VAT total | 24.73 |
| Payable | **172.18** |

All five artifacts were retrieved through MCP and matched their declared size,
hash, and local file bytes. Both XML formats pass the bundled validators. The
final PDF passes veraPDF PDF/A-3b validation and all **324 content/container
checks**. Both rendered pages were inspected: the previously omitted description
is visible, German glyphs and monetary values are intact, and no clipping or
overlap was observed. UBL retains informational finding `BR-DE-TMP-32` concerning
the absent delivery/service date or period.

Final PDF SHA-256:
`1d7cfe1f70dad4ddb5c0d577804fbbbd14a3c1268ab2f11ae7d8bd6eee1ba253`.

Evidence is retained under ignored `artifacts/invoice-gemma-verified`:

- `run-report.json`: model tool calls and both generations' field comparisons.
- `request-*.json`, `response-*.json`, `tool-result-*.json`, and
  `model-summary.txt`: the API/MCP exchange.
- `generation-2-1`: the corrected files and actual submitted model input.
- `mixed-vat`: copies of the corrected artifact bytes, the original expected
  fixture as `input.json`, actual model input as `model-input.json`, independent
  verification reports, extracted text, and rendered pages.

The original-fixture comparison is additional client-side sample verification,
not an MCP host guarantee. The final PDF checks were performed externally after
Gemma's response; the host continues to report per-call PDF validation as
unverified. See [running instructions](README.md#run-a-loaded-model-in-lm-studio).
