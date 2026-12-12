# A central InvoiceModel with dedicated UBL and CII XML models

**Status:** Proposed architecture, 12 December 2026. No implementation or release version is implied.

Make `InvoiceModel` the single source of truth for the business information the library can represent. Read and write UBL and CII through dedicated XML models. First demonstrate that the new path preserves the behavior of 0.5.0. Then add ZUGFeRD 2.6 and XRechnung 4.0 independently, with explicit support limits for each target.

## Why change the model?

Today [XmlInvoice](src/pax.XRechnung.NET/XmlModels/XmlInvoice.cs) describes a UBL Invoice and also carries data imported from CII. Extended advances live in an XML-ignored property. The [CII generator](src/pax.XRechnung.CII/CiiInvoiceGenerator.cs) even calls `UblInvoiceGenerator.Map` to produce CII. Both DTO families expose XML types through [InvoiceDetails](src/pax.XRechnung.NET/BaseDtos/InvoiceDetails.cs).

This works until the business data outgrows the UBL shape. For example, the XRechnung 4.0 preview allows several buyer references with schemes. The current XML model and buyer DTO each have one string. A new DTO alone would still lose information when mapped through that string.

## Proposed architecture

```mermaid
flowchart LR
    UBL["UBL XML"] <--> U["UblInvoiceXml"]
    CII["CII XML"] <--> C["CiiInvoiceXml"]
    U <-->|UBL mapper| M["InvoiceModel"]
    C <-->|CII mapper| M
    D["Authoring DTOs"] <-->|DTO mappers| M
    L["Legacy XmlInvoice"] <-->|Compatibility adapter| M
    I["InvoiceInput"] --> A["InvoiceCalculator"] --> S["CalculatedInvoice"] --> M
    T["Versioned target"] --> V["Conversion checks and output validation"]
    M --> V
```

Names other than `InvoiceModel` are working names. Start within the existing core package. Leave PDF, MCP and application concerns in their current projects.

| Component | Responsibility |
|---|---|
| `InvoiceModel` | Represent invoice facts using business terms and groups. Own identifiers and schemes, parties, references, lines, payments, adjustments, taxes and monetary totals. Use plain .NET and semantic value types without XML attributes, namespaces or profile defaults. |
| `UblInvoiceXml` | Represent the UBL Invoice document structure, including element order, attributes and namespaces. Reuse existing UBL types where their XML contract fits. Keep the public `XmlInvoice` contract intact. |
| `CiiInvoiceXml` | Represent CII document context, exchanged document, trade agreement, delivery, settlement and lines. Share this syntax model across XRechnung CII and ZUGFeRD wherever their bindings agree. |
| Bidirectional mappers | Translate each XML model directly to and from `InvoiceModel`. Isolate binding-specific code translations, grouping and presence rules. Introduce revision-specific XML types where a schema changes the structure. |
| Target definitions | Bind a supported specification, release, profile and syntax to its identifiers, syntax revision, mapping constraints, code lists and pinned validation bundle. |
| DTOs | Provide convenient editing and authoring views. Keep UI annotations local to those views. Use target rules for conditional requirements. |

### Data preservation rules

- Keep business data separate from source metadata. A read result records the detected syntax, identifiers, selected validation bundle and diagnostics. Keep original bytes separately when archival fidelity matters.
- Preserve absence, explicit zero, repeated values, schemes, currencies and units. Represent money and quantities exactly within supported precision. Reject values that would silently round during parsing.
- Preserve declared amounts on import. Check reconciliation independently of XML validity. Calculate a new invoice once from `InvoiceInput` and map its snapshot to both formats. Never recalculate an import to make conversion succeed.
- Model shared concepts once. Give genuinely profile-specific information, such as individual advances, typed fields or groups with documented meaning. Keep raw XML and serializer types out of the semantic model.
- Reject a projection that would discard a supported value, including projections into older DTOs. Identify the term, occurrence or line, destination and reason. Never truncate a collection, invent a discount or silently select another profile.

### Reading, writing and version selection

1. **Read** the qualified root and specification identifier with DTDs and external resolution disabled. Distinguish the invoice specification from the business process identifier. When several releases share an identifier, report the ambiguity and allow explicit source selection. A passing validator alone cannot identify the original release.
2. **Validate the source** against the selected local artifacts. Parse into the corresponding XML model and account for unmapped elements, attributes and extra occurrences before returning a successful semantic result. Keep validation-only access available even when mapping fails.
3. **Check conversion** against an explicit output target. Report unsupported terms, conflicting cardinalities and inconsistent amounts before writing. Leave the input model unchanged so callers can try another target.
4. **Write** through the destination XML model. Derive the target specification identifier from the target definition. Validate the exact output against its XSD and Schematron before releasing it through the shared writer.

Keep the existing [InvoiceFormat, InvoiceReader and InvoiceWriter](src/pax.XRechnung.NET/InvoiceFormats.cs) signatures, return types and current target mappings. Introduce a separate semantic read result and explicit versioned entry points. Existing callers must never switch standards because a newer bundle was installed.

## Migration milestones

### 1. Capture the 0.5.0 contract

- [ ] Turn the [mapping guide](docs/zugferd-mapping.md) into a coverage matrix by business term, cardinality, XML path, DTO field and target. Record supported transformations and specific rejection reasons.
- [ ] Use the [compatibility results](docs/compatibility-0.5.0.md) and [fixture tests](src/pax.XRechnung.NET.tests/CompatibilityTests.cs) as the baseline. Compare business values independently of the new mappers, including schemes, absent groups and all declared amounts.
- [ ] Preserve the successful cases by filename, including 19 of 22 Comfort round trips, 28 of 32 UBL conversions to both CII targets and nine BeInX previews. Retain the expected diagnostics for blocked examples, including BT-131 discrepancies.

**Exit condition** — The current behavior is reproducible before the implementation changes. The [previous release plan](docs/v0.5.0-PLAN.md) remains historical context.

### 2. Introduce the model and prove one complete conversion

- [ ] Define the semantic types and versioned targets for the five existing formats. Separate release identity from the revision of its validation artifacts.
- [ ] Build a small vertical slice using one existing UBL invoice and one EN16931 CII invoice. Include buyer reference, seller, buyer, one line, VAT, payment and totals. Map through dedicated UBL and CII types in both directions.
- [ ] Exercise a negative case with a distinct CII project name that UBL cannot preserve. Verify that a failed UBL export leaves subsequent CII export unchanged.

**Exit condition** — Both same-syntax and cross-syntax round trips preserve the selected terms. The new CII path has no dependency on UBL mapping or `XmlInvoice`.

### 3. Migrate existing formats and consumers

- [ ] Expand both mappers to the full 0.5.0 coverage matrix. Test XRechnung 3.0.2 UBL and CII, then ZUGFeRD 2.3.3 EN16931, Basic and the supported Extended subset. Run old and new paths side by side before redirecting callers.
- [ ] Add compatibility adapters for `XmlInvoice`, both built-in DTO families and custom mapping contracts. Test old JSON, optional payment instructions, repeated notes, declared totals and CII-only fields. Keep low-level serializer behavior documented.
- [ ] Route calculated snapshots directly through `InvoiceModel`. Preserve the generation service's requirement that both outputs validate before either is returned.
- [ ] Verify the [offline WebAssembly probe](tools/Validator.WasmProbe/README.md), [generation and PDF checks](tools/Invoice.GenerationProbe/README.md), MCP and BeInX against the locally packed library. Preserve existing editor and finalization limits.

**Exit condition** — The full Release test suite and integration checks pass. Each baseline fixture retains its expected result. The public API and saved DTOs remain usable without migrating callers.

### 4. Add ZUGFeRD 2.6 independently

The [FeRD 2.6 release](https://www.ferd-net.de/publikationen-produkte/publikationen/detailseite/zugferd-26-english) uses CII D25A-1 and updates validation resources by profile. It adopts parts of EN 16931-1:2026. Treat each profile as a separate target.

- [ ] Compare the official 2.6 package with the pinned 2.3.3 resources. Record provenance, licensing, hashes, binding changes and fixture expectations. Keep both rule sets available offline.
- [ ] Prioritize validation and import, then generation. Start with EN16931, followed by Basic and Extended. Record unsupported groups explicitly and keep summary-only profiles outside the initial authoring scope.
- [ ] Test Extended negative unit prices and VAT-inclusive prices independently. Distinguish VAT-inclusive pricing from the existing gross price before discount. Verify that older targets retain their existing restrictions.

**Exit condition** — Publish coverage per profile and operation. Test shared identifiers, explicit release selection and conversion back to older targets, including precise refusals where necessary.

### 5. Prepare XRechnung 4.0 against the published preview

Use the [KoSIT preview](https://xeinkauf.de/app/uploads/2026/09/XRechnung-4.0.0-Vorversion-2026-09-15.pdf) for design and experimental fixtures. Review the [official release status](https://xeinkauf.de/xrechnung/version-4/) before enabling production targets. This work can proceed independently of milestone 4.

| Preview change | Model and conversion test |
|---|---|
| Buyer references (BT-10) | Preserve multiple values and optional schemes at invoice level. Reject a projection to one string when it loses information. |
| Issue time (BT-166) | Preserve an optional time separately from the date. Distinguish midnight from absence. |
| Purchase orders and deliveries | Distinguish header order ID (BT-13), line order ID (BT-188) and order line ID. Test header versus line placement and line delivery information (BG-37). |
| Early payment discounts (BG-35) | Preserve structured discounts independently of payment text. Require a tested, reversible mapping before translating to older conventions. |
| Third-party charges (BG-34) | Preserve the group and verify its effect on totals against the final rules. |
| XML attachments | Check target-specific MIME rules and preserve attachment bytes without interpreting the content. |

- [ ] Reconcile the preview with the final specification, UBL and CII bindings, code lists, validation artifacts and official examples. Document any changes to the proposed model.
- [ ] Verify 3.0.2 and 4.0 side by side for each supported syntax. Test valid upgrades, blocked downgrades and rejection of mismatched identifiers or validation bundles.

**Exit condition** — Enable each 4.0 target only after its final artifacts and positive and negative fixtures pass offline. Document remaining gaps separately from 3.0.2 support.

## Authoring DTOs after the migration

Defer the decision on `InvoiceZugferdDto` until the semantic mappings and target rules have been exercised in BeInX. If a distinct editing workflow warrants it, add a thin projection over `InvoiceModel` and reuse common party, payment and line types. Avoid a separate DTO hierarchy for every release. A smaller editor must either preserve unedited fields or refuse an edit it cannot save safely.
