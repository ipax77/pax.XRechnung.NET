# Semantic invoices

The API lives in `pax.XRechnung.NET`, with draft inputs in `.Invoicing` and immutable value types in `.Semantics`. Existing callers can continue using `InvoiceReader.Read`, `InvoiceWriter.Serialize`, `InvoiceFormat`, `InvoiceInput` and the 0.5.0 DTOs. Their version choices remain fixed.

## Read and convert

```csharp
var source = InvoiceTargets.Zugferd.V26.En16931;
var read = InvoiceReader.ReadModel(xml, source);
if (read.Model is not { } invoice)
{
    foreach (var finding in read.Diagnostics)
        Console.WriteLine($"{finding.Stage} {finding.Path} {finding.Message}");
    return;
}

var target = InvoiceTargets.XRechnung.V302.Ubl;
var export = InvoiceWriter.Export(invoice, target);
if (export.Xml is { } output)
    File.WriteAllText("invoice.xml", output);
else
    foreach (var finding in export.Diagnostics)
        Console.WriteLine($"{finding.Code} {finding.Term} {finding.Message}");
```

With no explicit source, a shared ZUGFeRD identifier returns `INV-AMBIGUOUS` and `Candidates`. Select a release from the sender's agreement or other external context. A successful validation against one release does not establish which release produced the XML. Keep original bytes if exact reproduction matters.

ZUGFeRD 2.6 accepts an absent `ram:ApplicableHeaderTradeDelivery` and omits it on export when there are no delivery details, despatch references or receipt references. ZUGFeRD 2.3.3 and XRechnung 3.0.2 CII require the element even when it is empty.

Use `InvoiceReader.ValidateTarget(xml, target)` to check XML without mapping. A valid document may contain unsupported groups. Inspect `Validation` separately from `Diagnostics`. UBL imports retain declared amounts and report reconciliation differences as warnings. CII conversion retains strict reconciliation. All exports through `InvoiceWriter.Export` validate the exact serialized XML before returning it.

## Create and edit

Populate an `InvoiceDraft` with a number, `DateOnly` issue date, currency, parties and lines with explicit VAT. Quantities and unit prices can be blank during editing. Supply optional payment instructions, adjustments and a prepayment as needed. Call `draft.Calculate()` to freeze one snapshot, or `draft.Export(target)` for one output. `CalculatedInvoice.ToModel()` adapts a legacy calculation without repeating it.

Draft calculations cover standard positive VAT rates, exempt VAT, fixed adjustments, net prices per unit, two-decimal monetary totals and an optional credit transfer. For exempt lines and document adjustments use `new InvoiceVat { CategoryCode = "E", Rate = 0, ExemptionReason = "…" }` with the same reason throughout the invoice. The reason is written on the VAT breakdown (BT-120). Zero-rated VAT is a separate category and remains outside draft scope. The legacy `InvoiceInput` calculator still requires positive standard VAT.

On a new annotated form, use `GlobalTaxCategory = "E"`, `GlobalTax = 0` and `ExemptionReason`. The existing small-business default (`S` and zero on an undeclared form) is retained. Imported declarations support a broader range. A missing buyer reference can pass calculation and still block an XRechnung export. A negative unit price or a separately declared VAT-inclusive price requires the 2.6 Extended target.

```csharp
var edit = InvoiceForms.Open(invoice);
edit.BuyerReferences.Clear();
edit.BuyerReferences.Add(new("customer-123"));
var changed = edit.Build();
```

Use `InvoiceForms.OpenBase` for the plain DTO, or `InvoiceForms.Open(original, mapper.FromXml, mapper.ToXml)` for a custom mapper. Keep the form and original together. Use `Build(restoredData)` after restoring an edited form against its original source. Standalone legacy projection via `InvoiceForms.ToLegacy` rejects unrepresentable fields. `InvoiceForms.FromLegacy` detaches an existing XML model without validation. A form that normalizes the source can safely update references, losslessly mapped notes and supporting documents. Other changes require a faithful projection. Never submit the detached DTO alone as a replacement for the original snapshot.

Use `InvoiceForms.Calculate(data)` for a new annotated form without declarations. On an existing annotated form, use `Build()` for consistent declarations or explicitly request `Recalculate()` for supported financial edits. Check the returned diagnostics. The original and editable data remain unchanged on failure. The old DTOs retain their `DateTime` contracts. Calendar date mapping never applies a time-zone offset.

Use `InvoiceMetadata.For(target).Check(model)` before export and `CheckReferences(edit.BuyerReferences)` while editing. For buyer reference and seller email DataAnnotations, set `context.Items[typeof(InvoiceTarget)] = target` on the validation context. Omitting it preserves legacy XRechnung behavior. Metadata covers the fields in `InvoiceFields`. Official validation remains necessary for all cross-field and syntax rules.

## Targets and verification

| Named target under `InvoiceTargets` | XML validation | Mapping and generation |
|---|---|---|
| `XRechnung.V302.Ubl` | KoSIT 2026-08-31 | 32 standard UBL invoices retain their business values |
| `XRechnung.V302.Cii` | KoSIT 2026-08-31 | 28 of 32 standard UBL invoices convert to both CII targets and back |
| `Zugferd.V233.Basic`, `.En16931`, `.Extended` | Factur-X 1.07.3 | [0.5.0 results and blocked cases](compatibility-0.5.0.md) |
| `Zugferd.V26.Basic` | 3 of 3 samples | 3 round trips |
| `Zugferd.V26.En16931` | 26 of 26 | 26 round trips, including a standalone remittance reference |
| `Zugferd.V26.Extended` | 28 of 28 | 2 round trips, X10_01 and X13_01. Other samples have specific mapping diagnostics. |
| `XRechnung.V400Preview.Ubl`, `.Cii` | Unavailable | Experimental field checks only. Import and export stay disabled. |

These are fixture results. The [2.6 suite](../src/pax.XRechnung.NET.tests/Version26Tests.cs) verifies resource and example hashes and compares every field of the re-imported snapshot. Blockers include document names, parent lines, extra order identifiers, test indicators, discount bases and absent trade groups. The [2.6 resources](../src/pax.XRechnung.NET/Resources/Zugferd/2.6/PROVENANCE.md) add D25A-1 schemas, revised code lists and separate profile rules. The two releases share guideline identifiers. The library does not reconstruct Minimum or Basic WL invoices.

The [KoSIT preview](https://xeinkauf.de/app/uploads/2026/09/XRechnung-4.0.0-Vorversion-2026-09-15.pdf) informs experimental handling of BT-10, BT-166, BT-188, BG-34, BG-35 and BG-37. BG-34 charges affect the amount due and leave the VAT basis unchanged. A discount has an end date and a percentage or amount. These cases need rechecking against the final bundle. No production 4.0 conformance is claimed.

## Mapping matrix

Paths omit namespaces and common document wrappers. Cardinality describes the semantic snapshot for supported documents. Restrictions can be tighter in the chosen binding. See the [mapping guide](zugferd-mapping.md) for individual terms, code translations and details of normalization.

| Terms | Occurrences | Semantic field | Legacy DTO | UBL path | CII path | Constraints |
|---|---|---|---|---|---|---|
| BT-1, 2, 3, 5 | 1 each | Id, IssueDate, InvoiceTypeCode, CurrencyCode | Id, IssueDate, InvoiceTypeCode, DocumentCurrencyCode | ID, IssueDate, InvoiceTypeCode, DocumentCurrencyCode | ExchangedDocument/ID, IssueDateTime, TypeCode, InvoiceCurrencyCode | Calendar components only |
| BT-6–8 | 0..1 each | TaxCurrencyCode, TaxPointDate, InvoicePeriod | Same names | TaxCurrencyCode, TaxPointDate, InvoicePeriod/DescriptionCode | TaxCurrencyCode, ApplicableTradeTax/TaxPointDate or DueDateTypeCode | Conflicting dates or codes block mapping |
| BT-9, 20 | 0..1 each | DueDate, PaymentTerms | DueDate, PaymentTermsNote | DueDate, PaymentTerms/Note | SpecifiedTradePaymentTerms/DueDateDateTime, Description | Positive balance requires due date or terms |
| BT-10 | 0..* | BuyerReferences | BuyerParty.BuyerReference | BuyerReference | ApplicableHeaderTradeAgreement/BuyerReference | XRechnung 3 requires one. Older targets reject schemes and repeats. |
| BT-11–17, 19 | 0..1 per role | ProjectReference, OrderReference, other references, BuyerAccountingReference | Same names | ProjectReference, OrderReference, AccountingCost, document references | SpecifiedProcuringProject, referenced documents, ReceivableSpecifiedTradeAccountingAccount | UBL rejects a distinct project name |
| BT-21–22, 23–24 | 0..* notes, 0..1 process, 1 specification | Notes, BusinessProcessId, target | Note, AdditionalNotes, ProfileId, CustomizationId | Note, ProfileID, CustomizationID | IncludedNote, ExchangedDocumentContext | Target selects specification. Ambiguous note subjects are refused. |
| BG-3 | 0..* | BillingReferences | BillingReferences | BillingReference | InvoiceReferencedDocument | Preserve optional dates |
| BG-4–12 | 1 buyer and seller, 0..1 payee and tax representative | Seller, Buyer, PayeeParty, TaxRepresentativeParty | SellerParty, BuyerParty, PayeeParty, TaxRepresentativeParty | AccountingSupplierParty, AccountingCustomerParty, PayeeParty, TaxRepresentativeParty | SellerTradeParty, BuyerTradeParty, PayeeTradeParty, SellerTaxRepresentativeTradeParty | Preserve identifiers and endpoints separately. Comfort rejects extra buyer registrations. |
| BG-13–15, 26 | 0..1 per context | Delivery, InvoicePeriod | Delivery, InvoicePeriod, line dates | Delivery, InvoicePeriod | ApplicableHeaderTradeDelivery, BillingSpecifiedPeriod | CII supports date boundaries |
| BG-16–19 | 0..* | Payments, StandalonePaymentReference | PaymentMeans, AdditionalPaymentMeans, OmitPaymentInstructions | PaymentMeans | SpecifiedTradeSettlementPaymentMeans, PaymentReference | Conflicting remittance references block CII. Standalone BT-83 stays in 2.6. |
| BG-20–21, 27–28 | 0..* | Adjustments, Lines.Allowances | AllowanceCharges, Allowances | AllowanceCharge | SpecifiedTradeAllowanceCharge | VAT is inherited on lines |
| BG-22–23 | 1 totals, repeated VAT | Totals, TaxTotals | LegalMonetaryTotal, TaxTotals | LegalMonetaryTotal, TaxTotal | SpecifiedTradeSettlementHeaderMonetarySummation, ApplicableTradeTax | Preserve prepayment, rounding and accounting VAT |
| BT-18, 128, BG-24 | 0..1 object per context, 0..* attachments | Documents, Lines.DocumentReference | AdditionalDocumentReferences, DocumentReference | AdditionalDocumentReference, DocumentReference | AdditionalReferencedDocument | Keep type 130 separate from 916 |
| BG-25, 29–32 | 1..* lines | Lines, Item, PriceDetails | InvoiceLines, Quantity, UnitPrice, PriceBaseQuantity | InvoiceLine/Item, Price | IncludedSupplyChainTradeLineItem/SpecifiedTradeProduct, SpecifiedLineTradeAgreement | BT-131 checked exactly. BT-148 without discount blocks UBL. |
| Extended advances | 0..* | AdvancePayments | AdvancePayments | Unsupported | SpecifiedAdvancePayment | Total must match prepaid amount |
| BT-X-619 | 0..1 per line | VatInclusiveUnitPrice | Unsupported | Unsupported | NetPriceProductTradePrice/IncludedTradeTax/GrandTotalAmount | 2.6 Extended only, independent of BT-148 |
