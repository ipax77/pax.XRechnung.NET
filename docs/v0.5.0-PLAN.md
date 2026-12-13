# ZUGFeRD and XRechnung release plan for v0.5.0

Implemented and verified locally on 2026-12-12. See the [release checks and results by filename](docs/compatibility-0.5.0.md) and [mapping limits](docs/zugferd-mapping.md). All 22 Comfort sources validate. Nineteen round-trip, 28 of 32 UBL invoices convert to both CII targets, and all nine BeInX previews remain available. Extended supports a subset of terms. The package has not been published.

All eight steps target **one v0.5.0 release**. Complete the compatibility work first, then expand EN16931 coverage, add XRechnung CII and address additional profiles and optional integrations. Run the release checks in step 8 against the combined package.

The [0.5.0 migration plan](docs/ZUGFeRD-PLAN.md) and [current mapping guide](docs/zugferd-mapping.md) describe the starting point. Keep the existing NuGet package, `XmlInvoice`, DTO mappers and local validation infrastructure. Use the archived ZUGFeRD-csharp repository for compatibility evidence only. Keep the core independent of the archived library, commercial SDKs and PDF engines.

## Starting point

The initial comparison used the development build at `6be78a2` and the German ZUGFeRD 2.3.3 examples under `documentation/zugferd233de` in ZUGFeRD-csharp tag `18.0.1`. The two code-list XML files are excluded.

| Check | Baseline |
|---|---:|
| Original EN16931 CII passes the pinned offline validator | 22/22 |
| Reader returns an invoice | 11/22 |
| CII can be written and read again with valid XML and unchanged amount due | 10/22 |
| Standard UBL invoices converted through the library to valid, readable CII with unchanged amount due | 12/32 |
| Standard UBL invoices with a validated BeInX CII preview | 9/32 |

These are sample results. The balance check alone cannot establish that all business data survived. BeInX deliberately supports fewer conversions than the library. Keep its editing, PDF and finalization limits unchanged throughout this roadmap.

## 1. Establish reproducible tests

- [x] Verify the 22 source files against the publisher's examples. Record origin, version, relative paths, hashes and attribution alongside the [existing provenance](src/pax.XRechnung.NET/Resources/Zugferd/2.3.3/PROVENANCE.md). Reuse the existing simple example. Keep the fixtures in test resources only, with no build-time dependency on a local clone or network.
- [x] Add a data-driven test for each example. Record original validation, mapping, serialization, output validation and re-import separately. For blocked cases assert the specific diagnostic and affected field. Do not treat any failure as an acceptable match.
- [x] Compare identifiers and schemes, notes, parties, references, dates, payment details, quantities, prices, adjustments, VAT groups and monetary totals. Ignore prefixes, formatting and equivalent decimal spellings. Track the 32 UBL conversions separately, with results by filename.

## 2. Fix project and document references

The 12 unsuccessful examples guide the work in steps 2–4.

| Cases | Observed obstacle | Planned handling |
|---|---|---|
| 1 — `Physiotherapeut` | Both project fields are empty. The writer emits a name without the required ID. | Omit the empty group. Reject a name without an ID before writing. Assert that the output validates. |
| 1 — `Elektron` | Project name differs from the ID. | Preserve both independently through CII and DTO/JSON. Keep the ID-only fallback for UBL input. Document the UBL limit for a distinct name. |
| 4 — `ElektronischeAdresse`, `Miete`, `RechnungsUebertragung`, `Rechnungskorrektur` | Despatch advice IDs are unmapped. | Map despatch and receipt advice IDs in both directions. Preserve their distinct roles. |
| 5 — `1_Teilrechnung`, `Innergemeinschaftliche_Lieferungen`, `Kraftfahrversicherung_Bruttopreise`, `Reisekostenabrechnung`, `Sachversicherung_berechneter_Steuersatz` | Gross/net price or declared line-net checks fail. | Examine each declaration against the pinned rules in step 3. Record the outcome per line. |
| 1 — `SEPA_Prenotification` | Direct debit requires creditor, mandate and debtor data. | Map and round-trip these fields in step 4. |

- [x] Map repeated preceding invoice references (BG-3) using the existing billing reference collection. Preserve BT-25 and optional BT-26. Test multiple references, missing dates and distinct despatch and receipt IDs.
- [x] Update `ZugferdXmlWriter.CheckConversion` and the reader together. Replace the existing negative despatch test in [ZugferdConversionTests](src/pax.XRechnung.NET.tests/ZugferdConversionTests.cs) with a positive round trip and retain a negative test for an unsupported field.

## 3. Protect declared amounts

- [x] Trace gross price, explicit discount, net price, base quantity, quantity, line adjustments and declared line net for each disputed line. Test values just above and below half-cent boundaries. Reuse pax decimal and exact arithmetic.
- [x] Preserve independent gross and net declarations when the profile permits them. Never invent a discount or infer one from a price difference. If an explicit discount conflicts with the amounts or a declaration cannot be represented safely, return a diagnostic with the line ID, relevant terms and observed values.
- [x] Keep source validation separate from conversion eligibility. Never change an imported declaration, drop a financial term or widen a rounding tolerance merely to pass a fixture.

## 4. Expand EN16931 payment, tax and reference mapping

- [x] Start with multiple credit-transfer accounts, then SEPA direct debit (including `SEPA_Prenotification`) and card payments. Preserve the distinctions between payment text, remittance reference, account holder, bank identifier, creditor ID, debtor account and mandate. Do not create a payment instruction when one is absent.
- [x] Map VAT accounting currency and its separate tax total, tax point date or applicable date code, tender references and invoice/line object identifiers. Keep object references distinct from supporting documents and invoice-currency VAT separate from accounting-currency VAT.
- [x] Reuse existing UBL properties wherever the business meaning matches. Add optional fields only for otherwise unrepresentable values. Test old JSON, both DTO families, repeated elements and absent optional groups. Report conflicting values when one syntax allows fewer occurrences.
- [x] Publish a business-term coverage table for read, write and cross-format preservation. Re-run both sample sets and report the remaining gaps by file. Require unchanged declared amounts in both conversion directions wherever both target profiles apply.

## 5. Add XRechnung CII and a shared invoice API

- [x] Pin the official XRechnung CII schemas, validation rules, code lists and positive and negative examples for the supported XRechnung version. Record hashes, notices and update instructions. Verify offline use on .NET and trimmed WebAssembly.
- [x] Reuse the CII mapping with profile-specific identifiers, constraints and validation. Detect input using the qualified root and profile identifiers. Return a clear unsupported-profile result for unknown combinations.
- [x] Add an optional common API with `InvoiceReader.Read(xml)` and `InvoiceWriter.Serialize(invoice, format)`. Initial `InvoiceFormat` values are `XRechnungUbl`, `XRechnungCii` and `ZugferdEn16931`. Preserve existing public APIs and require an explicit output format.
- [x] Validate each generated document against its intended profile. Include cases that pass Comfort but fail XRechnung, missing routing or endpoint data, and cross-format round trips. Never silently substitute one profile for another.

## 6. Extend ZUGFeRD profile support

- [x] Cover **Basic** first, then **Extended**. Add detection, validation and read support before generation. Require a separate fixture suite and documented data-loss checks for each profile.
- [x] Review Basic WL, Minimum, E-Reporting and legacy 1.x/2.0 against concrete consumer requirements. Document the supported operations for each profile and report unsupported combinations explicitly. Avoid reconstructing missing line data from summary-only documents.

## 7. Review optional integrations

- [x] Keep PDF attachment extraction and embedding in the optional PDF integration. Verify that embedded invoice bytes match the validated output.
- [x] Evaluate HTML rendering as a separate optional package. Keep MCP as a consumer of the shared invoice APIs.

## 8. Verify the combined v0.5.0 release

- [x] Validate all 22 original CII examples. Retain the ten successful round trips, verify the project and reference fixes and test SEPA direct debit. Document and test the reason for each remaining conversion failure. Preserve the existing 12 library conversions and nine BeInX previews by filename.
- [x] Run `dotnet test pax.XRechnung.NET.sln -c Release`, the [offline browser probe](tools/Validator.WasmProbe/README.md) and the [generation and PDF checks](tools/Invoice.GenerationProbe/README.md). Cover malformed XML, DTD rejection, unsupported profiles, deterministic UTF-8 and unchanged validated PDF attachments.
- [x] Pack v0.5.0 locally and verify BeInX against the exact package. Use a fresh NuGet cache or compare package hashes to rule out an earlier build with the same version. Run the BeInX tests with `BEINX_UBL_SAMPLES` pointing to the standard fixtures. Confirm all 32 UBL imports retain BT-115, unsupported conversions cannot finalize, and legacy CII import, save and reopen work offline.
- [x] Update the mapping guide, compatibility results and v0.5.0 release notes. Check the package, dependency graph and published browser assets for unintended dependencies. Keep fixture material outside the runtime package.
