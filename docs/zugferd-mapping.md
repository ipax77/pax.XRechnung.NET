# EN16931 CII conversion in 0.5.0

The main package reads and writes ZUGFeRD 2.3.3 / Factur-X 1.07.3
EN16931 (Comfort). The guideline is `urn:cen.eu:en16931:2017`. The library
uses the [pinned FeRD resources](../src/pax.XRechnung.NET/Resources/Zugferd/2.3.3/PROVENANCE.md)
offline. Other profiles and XRechnung CII are outside this mapping.

## Choosing an API

- Use `ZugferdXmlValidator.Validate(xml)` to check a document even if the application cannot edit all its fields.
- Use `ZugferdXmlReader.Read(xml)` for import. It validates the original once, then maps the validated document. Inspect `Validation` for rule IDs, messages and locations and `Diagnostics` for unsupported terms or inconsistent declarations. Only a successful result contains an invoice.
- Use `ZugferdXmlWriter.CheckConversion(model)` before export. An empty list means the conversion checks passed. Run the validator on the exact output from `Serialize` before delivery. `SerializeUtf8` provides the equivalent bytes without a BOM.
- Use `XmlInvoice` directly for CII data that the DTO editor cannot represent. In particular, the official example has payment terms but no payment instruction. The DTO mapper requires a payment instruction. Access `PaymentInstructions` to check presence because the `PaymentMeans` getter creates a default instruction.

## Mapping

| Business terms | Mapping and constraints |
|---|---|
| BT-1–3, 5, 9, 10, 20–24 | Preserve invoice ID, type, issue and due dates, currency, buyer reference, terms and process. The CII guideline is independent of UBL customization. Repeated notes use the existing `#ABC#text` subject convention. Ambiguous notes are rejected. |
| BT-11–14, 19, BG-24 | Project, order, contract, accounting reference and supporting document IDs. An ID-only project uses its ID for the required CII project name. A distinct incoming name cannot round-trip. Supporting documents use type 916, optional description, URI or embedded content with MIME type and filename. |
| BG-4–12 | Legal and trading names, party and company IDs, three address lines, country subdivision, contact and separate endpoint schemes. VAT maps to VA and local fiscal registrations to FC. Payee and tax representative details are supported. Website and logo-link metadata are local to the application. |
| BG-13–15, BG-26 | Delivery party, destination, delivery date and date-only invoice and line periods. An empty delivery container is emitted when necessary. |
| BG-16–19 | Zero or one payment instruction. Codes 30 and 58 use IBAN, account holder, BIC, payment text and remittance reference. Card, debit and multiple instructions are unsupported. |
| BG-20–23 | Document allowances and charges, taxable bases and VAT groups in one currency, exemption code and reason, declared totals, prepayments and payable rounding. |
| BG-25–32 | Original line IDs, notes, product identifiers, description, classifications, attributes, origin, exact billed quantities and units, price base, net price, discount, gross price, line adjustments and VAT. Gross price without a discount uses `XmlPrice.GrossPrice` and is specific to CII. |

The writer checks line nets and sums, adjustment totals, VAT by category and
rate, gross and the balance after payments and rounding. It preserves declared
amounts. New calculated invoices use `InvoiceCalculator` followed by
`UblInvoiceGenerator.Map`. No CII conversion passes imported totals through the calculator.

Conversion preserves supported business values. Keep the original file for
archival use. Prefixes, formatting, comments and arbitrary extensions are outside
the preservation guarantee. A valid CII may lack information needed for
XRechnung UBL. Validate each intended output independently.

## Verification

Run `dotnet test pax.XRechnung.NET.sln -c Release` and the
[offline WebAssembly probe](../tools/Validator.WasmProbe/README.md).
[Conversion tests](../src/pax.XRechnung.NET.tests/ZugferdConversionTests.cs)
compare the official example's complete set of values, exercise JSON and DTO
round trips and reject unsupported or inconsistent declarations.
