# Invoice conversion in 0.5.0

This page records the legacy API contract. For the new versioned targets,
2.6 resources and immutable snapshots, see the [semantic API guide](semantic-invoices.md).

## Entry points

`InvoiceReader.Read(xml)` checks the root namespace, local name and profile ID.
Check `Format`, `Validation` and `Diagnostics`. Only `IsSuccess` supplies an
`XmlInvoice`. To validate XML independently of mapping, call
`InvoiceReader.Validate(xml, format)`. Unsupported input has no detected format
and an explanatory error. DTDs and external resolution are disabled.

`InvoiceWriter.Serialize(invoice, format)` requires an explicit target and validates
the generated XML against that target. A failed conversion or target validation
throws `NotSupportedException`. No fallback profile is selected. Preserve the
original file for archiving. Formatting, prefixes and comments can change.

The existing `ZugferdXmlReader`, `ZugferdXmlValidator` and `ZugferdXmlWriter`
continue to target Comfort. `CheckConversion` reports model issues without running
Schematron. The lower-level `Serialize`, `SerializeUtf8` and UBL `XmlInvoiceWriter`
require separate output validation. `SerializeUtf8` emits deterministic UTF-8
without a BOM. Direct UBL serialization ignores CII-only properties. Use the
shared writer to reject unrepresentable CII declarations before UBL export.

## Profiles

| Format | Detect and validate | Read and write | Limits |
|---|---|---|---|
| XRechnungUbl | Standard 3.0.2 UBL Invoice | Yes | UBL CreditNote, CVD and extension profiles excluded |
| XRechnungCii | Standard 3.0.2 D16B | Yes | KoSIT requires routing and electronic addresses. A valid Comfort invoice can lack these. |
| ZugferdBasic | Factur-X 1.07.3 Basic | Yes | Reduced grammar. For example, a project, contact or item description can prevent export. No stripping for Basic. |
| ZugferdEn16931 | Factur-X 1.07.3 EN16931 | Yes | The table below describes the supported terms. |
| ZugferdExtended | Factur-X 1.07.3 Extended | Subset | Shared terms plus individual advances. Extra invoicee, package quantities, exchange-rate details and multiple order data are examples of blocked input. |
| Minimum, Basic WL | Unsupported | No | The editor and calculator require item lines. No reconstruction from header totals. |
| E-Reporting | Unsupported | No | Neither BeInX nor the generation service consumes reporting messages. |
| ZUGFeRD 1.x and 2.0 | Unsupported as distinct profiles | No version conversion | The old BeInX examples already use the supported EN16931 identifier and syntax. A shared identifier alone cannot identify the original release. |

Both XRechnung syntaxes use `urn:cen.eu:en16931:2017#compliant#urn:xeinkauf.de:kosit:xrechnung_3.0`.
Comfort uses `urn:cen.eu:en16931:2017`. Basic appends
`#compliant#urn:factur-x.eu:1p0:basic` and Extended appends
`#conformant#urn:factur-x.eu:1p0:extended` to the Comfort ID.
See the pinned [KoSIT](../src/pax.XRechnung.NET/Resources/Schematrons/XRechnung-2026-08-31/PROVENANCE.txt)
and [FeRD](../src/pax.XRechnung.NET/Resources/Zugferd/2.3.3/PROVENANCE.md) resources.

## Business-term coverage

The cross-format column applies where the destination rules permit the values.
A successful validation alone does not establish that the model can represent
every field. Unmapped CII leaves, attributes and extra occurrences block import.

| Terms | CII read | CII write | UBL and CII preservation |
|---|---|---|---|
| BT-1–3, 5, 9–10, 19–24 | Yes | Yes | IDs, dates, currency, buyer and accounting references, terms and process. Profile ID is target-specific. Repeated notes use the existing #ABC# subject convention. Ambiguous notes are rejected. |
| BT-6–8, 110–111 | Yes | Yes | Match VAT totals by currency. Only invoice VAT has subtotals. Preserve the tax point date or translate the date code. Conflicting header values are rejected. |
| BT-11 | ID and name | ID and name | UBL has only ID. CII uses the ID as a fallback name. Distinct names block shared UBL output. Empty projects are omitted and names without IDs are rejected. |
| BT-12–17, 25–26 | Yes | Yes | Contract, purchase and sales orders, receipt and despatch advice, tender (50), repeated preceding invoices with optional dates. |
| BT-18, BT-128, BG-24 | Yes | Yes | Type 130 with ReferenceTypeCode carries the object scheme. Supporting documents use 916, optional description, URI or embedded content, MIME type and filename. |
| BG-4–12 | Yes | Yes | Party identifiers and schemes, trading and legal names, address lines, subdivision, contact and separate endpoints. VAT maps to VA. Seller fiscal registration uses FC, so UBL non-VAT markers such as ??? and ID normalize to FC. Only one buyer VAT registration is supported in Comfort. Website and logo metadata stay local. |
| BG-13–15, BG-26 | Yes | Yes | Delivery name, location and date, invoice and line periods with date boundaries. |
| BT-81–86 | Yes | Yes | Repeated 30/58 transfers preserve each account, holder, bank and payment text. CII has one remittance reference. Conflicts block output. Single codes 1, 42 and 68 are supported in the tested shapes. |
| BT-87–88 | Yes | Yes | Card codes 48, 54 and 55 preserve masked number and holder. CII has no card network. UBL uses the KoSIT placeholder mapped-from-cii. A distinct network blocks CII. |
| BT-89–91 | Yes | Yes | Direct debit 49/59 uses the mandate, debtor account and creditor reference. SEPA requires one creditor ID on seller or payee. |
| BG-20–23 | Yes | Yes | Document allowances and charges, bases, rates, VAT, exemptions, prepayments, rounding and payable. |
| BG-25–32 | Yes | Yes | Line IDs and notes, product identifiers, description, classifications, attributes, origin, quantity, unit, price base, line adjustments and VAT. |
| BT-146–149 | Yes | Yes | Explicit discounts must reconcile exactly. Gross and net without discount remain independent in CII. UBL cannot carry that gross declaration without an allowance. No discount is inferred. |
| Extended advances | Yes | Yes | Preserve payment amount, date, associated taxes and original invoice. Their sum must agree with prepayment. Shared export to other profiles is refused. |

BT-8 uses UBL codes 3, 35, 432 for invoice, delivery and payment dates.
The corresponding CII codes are 5, 29, 72 in the
[CEN CII binding, BT-8 table](https://cdn.standards.iteh.ai/samples/63741/7d7ab2d99ef44b56ba4afcd87c39c87b/SIST-TS-CEN-TS-16931-3-3-2018.pdf#page=10).

Both built-in DTO families retain the project name and the additional groups
through JSON. `OmitPaymentInstructions` records absence. Older JSON without
that flag keeps the previous payment behavior. Inspect `PaymentInstructions`
for presence because the compatibility getter `PaymentMeans` creates a default.
Custom DTOs without `InvoiceDetails` still require an instruction.

## Monetary and integration boundaries

Conversion checks the declared line net against exact quantity times net price
divided by base, rounded to cents away from zero, then applies line charges and
allowances. It checks VAT by rate and category, sums and the balance after
prepayment and rounding. An absent outside-scope rate can match a zero
breakdown rate. Both original spellings survive. Imported invoices never go
through the calculator. See [fixture results](compatibility-0.5.0.md).

BeInX keeps its existing editor, PDF and finalization limits. The optional
`pax.XRechnung.Pdf` project uses miPDFlib for rendering and attachment and PdfPig for
`InvoicePdfRenderer.ExtractInvoice`. Extraction requires one factur-x.xml and
returns the original bytes. Validate before relying on extracted XML. The MCP
host uses the shared validator with its existing two formats. No PDF engine
or MCP dependency enters the core.

A separate HTML renderer would need template localization, escaping of all
invoice text, a policy for external links and attachments, and independent
layout tests. The current consumers already have a Blazor view or PDF output.
Defer an HTML package until a consumer needs standalone HTML. Its input should
be the validated model and its totals should come directly from the invoice.
