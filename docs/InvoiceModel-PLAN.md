# A central InvoiceModel with dedicated UBL and CII XML models

**Status** — Implemented through milestone 4 and the experimental part of milestone 5 on 12 December 2026. See the [usage guide, fixture results and mapping matrix](docs/semantic-invoices.md). No package has been published.

The final XRechnung 4.0 technical bundle remains an external dependency. Preview metadata and semantic tests cover the proposed business groups. Production 4.0 XML remains disabled.

Use `InvoiceDraft` to create invoices, `InvoiceModel` to preserve and exchange invoice facts, and `InvoiceAnnotationDto` to edit them in a frontend. Both UBL and CII get dedicated XML models. First demonstrate that the new path preserves the behavior of 0.5.0. Then add ZUGFeRD 2.6 and XRechnung 4.0 independently, with explicit support limits for each target.

## Why change the model?

In the 0.5.0 baseline, [XmlInvoice](src/pax.XRechnung.NET/XmlModels/XmlInvoice.cs) described a UBL Invoice and also carried data imported from CII. Extended advances lived in an XML-ignored property. The [CII generator](src/pax.XRechnung.CII/CiiInvoiceGenerator.cs) called `UblInvoiceGenerator.Map` to produce CII. Both legacy DTO families expose XML types through [InvoiceDetails](src/pax.XRechnung.NET/BaseDtos/InvoiceDetails.cs).

This works until the business data outgrows the UBL shape. For example, the XRechnung 4.0 preview allows several buyer references with schemes. The current XML model and buyer DTO each have one string. A new DTO alone would still lose information when mapped through that string.

## Proposed architecture

```mermaid
flowchart LR
    UBL["UBL XML"] <--> U["UblInvoiceXml"]
    CII["CII XML"] <--> C["CiiInvoiceXml"]
    U <-->|UBL mapper| M["InvoiceModel · immutable snapshot"]
    C <-->|CII mapper| M
    F["InvoiceAnnotationDto"] -->|New invoice| D["InvoiceDraft"]
    D --> A["InvoiceCalculator"] --> M
    M -->|Load for editing| F
    F -->|Apply edits to original| E["Preserve or reconcile amounts"]
    E -->|New snapshot| M
    L["Existing API and custom DTOs"] <-->|Adapters| M
    T["InvoiceTarget"] --> R["Field metadata and target rules"]
    R -->|Guide editing| F
    R -->|Check export| V["Conversion checks"]
    M --> V
```

The core package contains the semantic types and both bindings. PDF, MCP and application concerns stay in their current projects.

| Component | Responsibility |
|---|---|
| `InvoiceDraft` | Mutable input for new invoices. Accept incomplete business data while the caller adds parties, lines, VAT and payment details. The calculator owns derived amounts. |
| `InvoiceModel` | Complete, immutable snapshot of calculated or imported facts. Own identifiers and schemes, parties, references, lines, payments, adjustments, taxes and monetary totals. Keep XML attributes, UI annotations and target defaults outside the model. |
| `InvoiceAnnotationDto` | Mutable view for forms. Use nullable inputs where an empty field differs from zero. Keep display hints and universal constraints in DataAnnotations. Evaluate conditional requirements against the selected target. |
| `UblInvoiceXml` | Represent the UBL Invoice document structure, including element order, attributes and namespaces. Reuse existing UBL types where their XML contract fits. Keep the public `XmlInvoice` contract intact. |
| `CiiInvoiceXml` | Represent CII document context, exchanged document, trade agreement, delivery, settlement and lines. Share this syntax model across XRechnung CII and ZUGFeRD wherever their bindings agree. |
| Bidirectional mappers | Translate each XML model directly to and from `InvoiceModel`. Isolate binding-specific code translations, grouping and presence rules. Introduce revision-specific XML types where a schema changes the structure. |
| `InvoiceTarget` | Immutable definition of a supported specification, release, profile and syntax. Bind these to the applicable semantic rules, identifiers, syntax revision, code lists and pinned validation bundle. |

### Creating, importing and editing

**Create.** Make `InvoiceDraft` the developer-facing successor to [InvoiceInput](src/pax.XRechnung.NET/Invoicing/InvoiceInput.cs). A caller can supply a draft directly or map a new form to one. Accept explicit inputs such as quantities, unit prices, VAT, adjustments and prepayments. Derive line amounts, VAT breakdowns and totals once. Return either a detached `InvoiceModel` or actionable diagnostics. Copy nested collections and mutable buffers so later edits cannot change a previous snapshot.

Offer a convenience operation such as `draft.Export(target)` over the same calculation, target checks and writer that advanced callers can invoke separately. A caller exporting to several targets can reuse one snapshot. Separate the [current calculator's](src/pax.XRechnung.NET/Invoicing/InvoiceCalculator.cs) authoring restrictions from the new calculation logic. For example, a missing buyer reference can block a particular export without preventing the calculation of totals.

**Import.** Map the validated XML directly to `InvoiceModel`. Preserve the declared amounts and check their consistency independently of XML validity. An invoice can be readable even when its pricing features exceed the calculator's scope. Never pass an import through a draft to make it exportable.

**Edit.** Keep the original snapshot alongside the form and apply only the intended changes. Preserve fields outside the editor's scope or refuse a save that would lose them. An edit produces a new snapshot. BeInX retains responsibility for autosave, persistence and finalization.

| Change | Required behavior |
|---|---|
| Correct a buyer reference or add an attachment | Preserve every financial declaration, including a zero balance on a fully paid invoice. |
| Change quantity, price, VAT, currency or an adjustment | Block export of stale amounts. Require consistent revised declarations or explicit recalculation that covers every affected feature. |
| Switch the output target | Re-evaluate the entered data in place. Report incompatible values and retain them when switching back. |
| Request an unsupported recalculation | Identify the unsupported feature and leave the original and pending edits intact. |

### Calendar dates and issue time

Follow the existing [invoice input](src/pax.XRechnung.NET/Invoicing/InvoiceInput.cs) and [XML date](src/pax.XRechnung.NET/XmlModels/XmlDate.cs) convention. Use `DateOnly` for calendar dates in `InvoiceModel` and `DateOnly?` for optional dates and unfinished draft inputs. A draft can omit its issue date while being edited. A completed invoice requires one.

Preserve the existing `DateTime` and `DateTime?` properties and JSON contracts of [InvoiceBaseDto](src/pax.XRechnung.NET/BaseDtos/InvoiceBaseDto.cs) and [InvoiceAnnotationDto](src/pax.XRechnung.NET/AnnotatedDtos/InvoiceAnnotationDto.cs). Map calendar components without a time zone conversion. Keep optional issue time (BT-166) separate so midnight and absence remain distinct.

### Data preservation rules

- Keep business data separate from source metadata. A read result records the detected syntax, identifiers, selected validation bundle and diagnostics. Keep original bytes separately when archival fidelity matters.
- Preserve absence, explicit zero, repeated values, schemes, currencies and units. Use `decimal` for amounts, prices, percentages and quantities. Retain exact intermediate arithmetic and reject values that would silently round during parsing.
- Model shared concepts once. Give genuinely profile-specific information, such as individual advances, typed fields or groups with documented meaning. Keep raw XML and serializer types out of the semantic model.
- Reject a projection that would discard a supported value, including projections into older DTOs. Identify the term, occurrence or line, destination and reason. Never truncate a collection, invent a discount or silently select another profile.

### Target rules, field metadata and diagnostics

Expose named targets such as `InvoiceTargets.XRechnung.V302.Ubl` and `InvoiceTargets.Zugferd.V26.En16931`. Reserve `V400` for the final XRechnung release and distinguish any experimental `V400Preview` targets. Record the resolved target and validation bundle separately for reproducible exports.

Give frontends and validators the same field definitions. A lookup such as `InvoiceMetadata.For(target).GetField(InvoiceFields.BuyerReferences)` should expose the business term, support, minimum and maximum occurrences, and applicable code list. Evaluate conditional rules with the current invoice as context. For example, a form should retain both BT-10 values when switching from a repeatable field to a target that accepts one, and explain why export is blocked.

| Validation stage | When it runs | Example finding |
|---|---|---|
| Input | While editing or submitting a draft | A line quantity is blank. |
| Semantic | When building or checking a snapshot | A declared line amount disagrees with its inputs. |
| Target | On target change and before export | A profile cannot represent multiple buyer references. |
| XML | On source import and final output | An official XSD or Schematron rule fails. |

Use one diagnostic shape across these stages. Include a stable code, severity, stage and message. Attach the business term or group, indexed property path, original rule ID and XML location when available. This lets a frontend highlight the affected field without running Schematron on every keystroke.

### Reading, writing and version selection

1. **Read** the qualified root and specification identifier with DTDs and external resolution disabled. Distinguish the invoice specification from the business process identifier. When several releases share an identifier, report the ambiguity and allow explicit source selection. A passing validator alone cannot identify the original release.
2. **Validate the source** against the selected local artifacts. Parse into the corresponding XML model and account for unmapped elements, attributes and extra occurrences before returning a successful semantic result. Keep validation-only access available even when mapping fails.
3. **Check conversion** against an explicit output target. Report unsupported terms, conflicting cardinalities and inconsistent amounts before writing. Leave the input model unchanged so callers can try another target.
4. **Write** through the destination XML model. Derive the target specification identifier from the target definition. Validate the exact output against its XSD and Schematron before releasing it through the shared writer.

Keep the existing [InvoiceFormat, InvoiceReader and InvoiceWriter](src/pax.XRechnung.NET/InvoiceFormats.cs) signatures, return types and current target mappings. Introduce a separate semantic read result and explicit versioned entry points. Existing callers must never switch standards because a newer bundle was installed.

## Migration milestones

### 1. Capture the 0.5.0 contract

- [x] Turn the [mapping guide](docs/zugferd-mapping.md) into a coverage matrix by business term, cardinality, XML path, DTO field and target. Record supported transformations and specific rejection reasons.
- [x] Use the [compatibility results](docs/compatibility-0.5.0.md) and [fixture tests](src/pax.XRechnung.NET.tests/CompatibilityTests.cs) as the baseline. Compare business values independently of the new mappers, including schemes, absent groups and all declared amounts.
- [x] Preserve the successful cases by filename, including 19 of 22 Comfort round trips, 28 of 32 UBL conversions to both CII targets and nine BeInX previews. Retain the expected diagnostics for blocked examples, including BT-131 discrepancies.

**Exit condition** — The current behavior is reproducible before the implementation changes. The [previous release plan](docs/v0.5.0-PLAN.md) remains historical context.

### 2. Introduce the model and prove one complete conversion

- [x] Define the semantic types and versioned targets for the five existing formats. Separate release identity from the revision of its validation artifacts.
- [x] Map one existing UBL invoice and one EN16931 CII invoice through the dedicated XML models in both directions. Include buyer reference, seller, buyer, one line, VAT, payment and totals.
- [x] Create an equivalent invoice from an `InvoiceDraft`. Verify that both writers use the same calculated snapshot and that changing a draft line after calculation leaves that snapshot unchanged.
- [x] Exercise a negative case with a distinct CII project name that UBL cannot preserve. Verify that a failed UBL export leaves subsequent CII export unchanged.

**Exit condition** — Both same-syntax and cross-syntax round trips preserve the selected terms. The new CII path has no dependency on UBL mapping or `XmlInvoice`.

### 3. Migrate existing formats, authoring and consumers

- [x] Expand both mappers to the full 0.5.0 coverage matrix. Test XRechnung 3.0.2 UBL and CII, then ZUGFeRD 2.3.3 EN16931, Basic and the supported Extended subset. Run old and new paths side by side before redirecting callers.
- [x] Add compatibility adapters for `XmlInvoice`, both built-in DTO families and custom mapping contracts. Test old JSON, optional payment instructions, repeated notes, declared totals and CII-only fields. Keep low-level serializer behavior documented.
- [x] Keep `InvoiceCalculator.Calculate(InvoiceInput)` and its [CalculatedInvoice](src/pax.XRechnung.NET/Invoicing/CalculatedInvoice.cs) result available. Share arithmetic with the draft workflow and verify identical totals for overlapping cases. Route both generation paths through `InvoiceModel`. Preserve the generation service's requirement that both outputs validate before either is returned.
- [x] Verify that existing DTO dates and saved JSON round-trip without calendar shifts. Cover a leap day, an absent due date and an unfinished draft with no issue date.
- [x] Extend the [editing tests](src/pax.XRechnung.NET.tests/InvoiceRoundTripTests.cs) to preserve a paid balance after a reference edit, block stale totals after a price edit and protect fields outside the annotated form.
- [x] Test field metadata and diagnostics against the same target rules. Switch a draft without a buyer reference between ZUGFeRD EN16931 and XRechnung 3.0.2. Verify that only the latter requires BT-10 and that neither changes the draft.
- [x] Verify the [offline WebAssembly probe](tools/Validator.WasmProbe/README.md), [generation and PDF checks](tools/Invoice.GenerationProbe/README.md), MCP and BeInX against the locally packed library. Preserve existing editor and finalization limits.

**Exit condition** — The full Release test suite and integration checks pass. Each baseline fixture retains its expected result. The public API and saved DTOs remain usable without migrating callers.

### 4. Add ZUGFeRD 2.6 independently

The [FeRD 2.6 release](https://www.ferd-net.de/publikationen-produkte/publikationen/detailseite/zugferd-26-english) uses CII D25A-1 and updates validation resources by profile. It adopts parts of EN 16931-1:2026. Treat each profile as a separate target.

- [x] Compare the official 2.6 package with the pinned 2.3.3 resources. Record provenance, licensing, hashes, binding changes and fixture expectations. Keep both rule sets available offline.
- [x] Prioritize validation and import, then generation. Start with EN16931, followed by Basic and Extended. Record unsupported groups explicitly and keep summary-only profiles outside the initial authoring scope.
- [x] Test Extended negative unit prices and VAT-inclusive prices independently. Distinguish VAT-inclusive pricing from the existing gross price before discount. Verify that older targets retain their existing restrictions.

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

- [x] Test preview field metadata, header and line placement, midnight, XML attachments, early payment discounts and the third-party balance calculation. Retain multiple buyer references when switching targets. Reject preview export and lossy projection to older targets.
- [ ] Reconcile the preview with the final specification, UBL and CII bindings, code lists, validation artifacts and official examples. Document any changes to the proposed model.
- [ ] Verify 3.0.2 and 4.0 side by side for each supported syntax. Test valid upgrades, blocked downgrades and rejection of mismatched identifiers or validation bundles. Switch a form with two buyer references to 3.0.2 and back. Verify that both references and schemes survive.

**Exit condition** — Enable each 4.0 target only after its final artifacts and positive and negative fixtures pass offline. Document remaining gaps separately from 3.0.2 support.

## Decisions deferred until after migration

- Keep `InvoiceBaseDto` and custom DTO mapping contracts available. Evaluate a dedicated `InvoiceZugferdDto` only if a concrete workflow still needs a different form after BeInX exercises the shared metadata.
- Test editing through the annotated DTOs first. Consider a public `InvoiceEditor` service if several consumers need the same change tracking and reconciliation workflow.
- Keep Blazor dependencies out of the core. Consider an optional `EditContext` adapter once field diagnostics have been exercised in BeInX.
