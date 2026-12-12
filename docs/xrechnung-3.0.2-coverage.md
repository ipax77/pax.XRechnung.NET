# XRechnung 3.0.2 coverage in pax.XRechnung.NET

## Repair status

The review and field index below record the baseline at `e430226`. The current
[mapping guide](../README.md#read-and-edit-a-standard-xrechnung-ubl-invoice)
describes the changes since that review.

| Standard sample check | Baseline | After repair |
|---|---:|---:|
| Original XML passes local validation | 32/32 | 32/32 |
| XML model round trip passes | 8/32 | 32/32 |
| Default DTO round trip passes | 6/32 | 32/32 |
| Default DTO changes the balance | 8/32 | 0/32 |

[Round-trip tests](../src/pax.XRechnung.NET.tests/InvoiceRoundTripTests.cs)
compare ordered elements, attributes and leaf values for all 32 samples through
the XML model, default DTO, persisted DTO and annotated DTO. They ignore XML
formatting, namespace prefixes, comments and equivalent numeric or boolean text.
Additional cases exercise fields absent from the sample set. These checks cover
standard UBL Invoice and do not establish preservation of arbitrary extensions.

[Chapter 12 tests](../src/pax.XRechnung.NET.tests/LocalValidationTests.cs)
cover the positive-balance condition, endpoint and delivery postcode checks,
Skonto and warning-only paths. The local checks supplement the pinned stylesheets.
Run both sets with `dotnet test src/pax.XRechnung.NET.tests --filter "FullyQualifiedName~InvoiceRoundTripTests|FullyQualifiedName~LocalValidationTests"`.

## Original review

Reviewed 12 December 2026 at `e430226` against the [KoSIT specification dated 20 June 2024](302-XRechnung-2024-06-20.pdf). The field inventory covers **standard CIUS XRechnung, UBL 2.1 Invoice** (Part IIa).

**The library can validate and generate ordinary XRechnung invoices. It cannot safely read, edit and reissue arbitrary 3.0.2 invoices.** The most serious example is a fully prepaid invoice that comes back from the default DTO mapper with **EUR 12,829.69 due**. Both documents pass local validation.

- [Round-trip evidence](#round-trip-evidence)
- [Which XML element means what](#which-xml-element-means-what)
- [Validation against Chapter 12](#validation-against-chapter-12)
- [Suggested repair order](#suggested-repair-order)
- [Field index for all 164 terms](#field-index)

## What is covered

| Task | Finding |
|---|---|
| Validate incoming XML | All 32 repository standard samples passed local XSD and Schematron checks on their original XML. Validate that string before deserializing. |
| Generate a new invoice | [InvoiceCalculator](../src/pax.XRechnung.NET/Invoicing/InvoiceCalculator.cs) and [UblInvoiceGenerator](../src/pax.XRechnung.NET/Invoicing/UblInvoiceGenerator.cs) cover type 380, transfer code 30, positive S rates including multiple rates, and fixed line and document adjustments. This API requires a due date, street and seller VAT ID even where the CIUS allows alternatives. |
| Use the XML classes directly | Of 164 terms, 95 have a direct field, 19 have limitations, 7 have a misleading or insufficient substitute and 43 have no mapped field. These are structural findings. A direct field alone cannot guarantee valid values or lossless editing. |
| Use the original DTOs | [InvoiceMapperBase](../src/pax.XRechnung.NET/BaseDtos/InvoiceMapperBase.cs) projects an invoice into a simpler business model. It rebuilds amounts, taxes and some identities. Retain the original XML for preservation. |
| Other profiles | [InvoiceLocalValidator](../src/pax.XRechnung.NET/InvoiceLocalValidator.cs) admits only UBL Invoice with the standard 3.0 identifier. UBL CreditNote, CII XRechnung, CVD and Part IIb Extension require separate reviews. The project's ZUGFeRD EN 16931 CII handling does not establish XRechnung CII coverage. |

The count comes from the Chapter 11 tables (PDF pages 44–73). There are 32 BGs and 164 BTs. The numbering skips BT-4 and includes BT-162 through BT-165. A missing optional term limits the invoices that can be represented. It does **not** make every generated invoice invalid.

### What changed specifically in 3.0.2

[Appendix C.1](302-XRechnung-2024-06-20.pdf#page=117) describes editorial corrections since 3.0.1. The main checks for this codebase are below. The wider gaps in this report also affect features that predate 3.0.2.

| Correction | Code check |
|---|---|
| BG-27 and BG-28 both repeat zero or more times | The XML line has a list for both roles. The calculated path supports multiple fixed adjustments. The original DTO loses them. |
| BT-26 is optional within each BG-3 | Neither the preceding invoice ID nor its optional date is modeled. Implement a collection of references, each with a required ID and optional date. |
| Diagram types for BT-135, BT-139 and BT-140 | The XML model has a date, text reason and string reason code respectively. The reason code list depends on whether the entry is a charge or an allowance. |
| Binary content in §8.2 | The embedded document has string content and MIME and filename attributes. The caller supplies base64 text. The property alone cannot guarantee valid binary content. |
| BT-81 and BT-150 code list guidance | The payment code annotation refers to UNTDID 4461. The calculator checks unit codes against UNECE Recommendations 20 and 21 and the generator reuses the invoice line unit for the price base. Code list currency was not audited. |

## Round-trip evidence

I read every [standard XML sample](../src/pax.XRechnung.NET.tests/Resources/standard) on disk with .NET 10. For each stage I called `XmlInvoiceValidator.ValidateSchematron(string)` without a server URI. A pass means `IsValid` was true, including cases with warnings or information.

| XML submitted to local validation | Passed | Failed | Changed BT-115 vs original |
|---|---:|---:|---:|
| Original XML | 32 | 0 | — |
| Original → XmlInvoice → XML | 8 | 24 | 0 |
| Original → XmlInvoice → InvoiceBaseDto → XmlInvoice → XML | 6 | 26 | 8 |

**All 24 XML-model failures included PEPPOL-EN16931-R008** (empty elements). In 22 files a blank buyer contact email appeared, in 21 a blank buyer trading name appeared and in 11 a blank seller trading name appeared. Counts overlap. [XmlParty](../src/pax.XRechnung.NET/XmlModels/XmlParty.cs) initializes optional objects. [XmlContact](../src/pax.XRechnung.NET/XmlModels/XmlContact.cs) and [XmlPartyName](../src/pax.XRechnung.NET/XmlModels/XmlPartyName.cs) initialize strings. [XmlInvoiceWriter](../src/pax.XRechnung.NET/XmlInvoiceWriter.cs) removes `xsi:nil` elements but keeps empty strings. An absent optional value can therefore become an invalid empty element.

**Passing again does not prove preservation.** Comparing counts of leaf and attribute paths, 31 of 32 XML-model outputs lost at least one original occurrence. For example, 16 lost an order ID, 15 a contract ID, 13 an invoice period, 7 a payment account occurrence and 6 an item classification. These counts use paths relative to the invoice, without sibling indexes. They do not measure text formatting or prove that surviving values are correct.

| Reproduce with | What happens | Why it matters |
|---|---|---|
| [02.03a](../src/pax.XRechnung.NET.tests/Resources/standard/02.03a-INVOICE_ubl.xml) | Gross EUR 12,829.69, prepaid EUR 12,829.69, due EUR 0. DTO output drops BT-113 and sets BT-115 to EUR 12,829.69. | The output still passes. The mapper reads the payable amount but recomputes it from lines and a global tax rate on write. |
| [02.01a](../src/pax.XRechnung.NET.tests/Resources/standard/02.01a-INVOICE_ubl.xml) | XML output still passes after losing the order, invoice period, tax currency and other references. DTO output changes the electronic addresses to names. | An optional business reference can be essential to the recipient. |
| [01.01a](../src/pax.XRechnung.NET.tests/Resources/standard/01.01a-INVOICE_ubl.xml) | XML output loses BT-158 and its list ID, adds a blank buyer trading name and email. | R008 catches the blanks. It cannot detect that an optional classification went missing. |
| [01.04a](../src/pax.XRechnung.NET.tests/Resources/standard/01.04a-INVOICE_ubl.xml) | Line VAT category O acquires a 19 percent rate from [XmlTaxCategory](../src/pax.XRechnung.NET/XmlModels/XmlTaxCategory.cs), triggering BR-O-05. The DTO path changes O to E. | An absent rate, a zero rate, an exemption and outside-scope VAT are distinct. |
| [03.01a](../src/pax.XRechnung.NET.tests/Resources/standard/03.01a-INVOICE_ubl.xml) | The direct debit mandate and payer account disappear. R061 and BR-DE-25-a fire. | The XML model has no PaymentMandate. The DTO mapper also creates a transfer account. |
| [03.02a](../src/pax.XRechnung.NET.tests/Resources/standard/03.02a-INVOICE_ubl.xml) | Card data survives the XML model. The DTO output has a transfer account instead, triggering BR-DE-24-a and -b. | Accepting a payment code does not implement its required group. |

BT-115 changed numerically in `01.17a`, `01.21a`, `02.03a`, `02.05a`, `03.01a`, `03.04a`, `03.05a` and `03.06a`. The two `02` cases still passed. In `02.05a` the amount went from 2,576.41 to 1,775.72. [InvoiceLineMapperBase](../src/pax.XRechnung.NET/BaseDtos/InvoiceLineMapperBase.cs) rounds quantities and prices to two decimals, ignores the price base and adjustments, and applies one tax category and rate. The invoice mapper reads the first VAT subtotal, writes one subtotal and omits prepayments and rounding. Each amount difference needs its own regression test.

### Reproduce the comparison

Run from the repository root in a .NET 10 console project referencing the library. Use a fresh model per file. The temporary audit probe used these operations and compared BT-115 as decimals.

```csharp
using System.Xml.Linq;
using System.Xml.Serialization;
using pax.XRechnung.NET;
using pax.XRechnung.NET.BaseDtos;
using pax.XRechnung.NET.XmlModels;

var serializer = new XmlSerializer(typeof(XmlInvoice));
var mapper = new InvoiceMapper();
XNamespace cbc = XmlInvoiceWriter.CommonBasicComponents;
foreach (var path in Directory.GetFiles("src/pax.XRechnung.NET.tests/Resources/standard", "*.xml").Order())
{
    var raw = File.ReadAllText(path);
    using var reader = new StringReader(raw);
    var invoice = (XmlInvoice)serializer.Deserialize(reader)!;
    var model = XmlInvoiceWriter.Serialize(invoice);
    var dto = XmlInvoiceWriter.Serialize(mapper.ToXml(mapper.FromXml(invoice)));
    foreach (var (stage, xml) in new[] { ("original", raw), ("model", model), ("dto", dto) })
    {
        var result = await XmlInvoiceValidator.ValidateSchematron(xml);
        var due = (decimal)XDocument.Parse(xml).Descendants(cbc + "PayableAmount").Single();
        var codes = string.Join(", ", result.Validations.Select(m => m.Code).Distinct());
        Console.WriteLine($"{Path.GetFileName(path)} {stage} {result.IsValid} {due} {codes} {result.Error}");
    }
}
```

The existing filtered run passed **113 tests** across [LocalValidationTests](../src/pax.XRechnung.NET.tests/LocalValidationTests.cs), [RichInvoiceTests](../src/pax.XRechnung.NET.tests/RichInvoiceTests.cs), [DeSerializationTests](../src/pax.XRechnung.NET.tests/DeSerializationTests.cs) and [BaseDtoTests](../src/pax.XRechnung.NET.tests/BaseDtoTests.cs). The standard fixture validation test checks the original documents. The deserialization checks cover selected samples and a DTO built in the library. Neither establishes preservation across all 32 inputs.

## Which XML element means what

The [PDF, Chapter 7](302-XRechnung-2024-06-20.pdf#page=27) describes the semantic model. The same business term can sit in different places in different XML syntaxes. KoSIT's [3.0.2 UBL syntax supplement, p. iv](https://xeinkauf.de/app/uploads/2024/06/XRechnung302-Syntaxbinding-UBL2.1-2024-06-20.pdf#page=4) covers additions for the Extension and points to CEN/TS 16931-3-2 for the underlying UBL binding. For the standard paths I used the public [OpenPeppol UBL Invoice tree](https://docs.peppol.eu/poacc/billing/3.0/syntax/ubl-invoice/tree/), the project fixtures and the [embedded KoSIT rules](../src/pax.XRechnung.NET/Resources/Schematrons/XRechnung-2026-08-31). The cardinalities come from the supplied XRechnung PDF, including German restrictions. This is an implementation cross-check. It does not independently verify every path against the complete licensed CEN binding.

### Worked example — seller name and address

In [Chapter 11.28](302-XRechnung-2024-06-20.pdf#page=68), BT-27 means the seller's formal name. Start at `ubl:Invoice/cac:AccountingSupplierParty/cac:Party`. The fragment below shows selected children only.

```xml
<cbc:EndpointID schemeID="EM">billing@example.org</cbc:EndpointID> <!-- BT-34 -->
<cac:PartyName>
  <cbc:Name>Example Studio</cbc:Name>                            <!-- BT-28 -->
</cac:PartyName>
<cac:PartyLegalEntity>
  <cbc:RegistrationName>Example Studio GmbH</cbc:RegistrationName> <!-- BT-27 -->
  <cbc:CompanyID>HRB 12345</cbc:CompanyID>                       <!-- BT-30 -->
</cac:PartyLegalEntity>
```

The formal name belongs in `invoice.SellerParty.Party.PartyLegalEntity.RegistrationName`. The optional trading name belongs in `PartyName.Name`. For a buyer the equivalent IDs are BT-44 and BT-45. The email in `Contact/ElectronicMail` (BT-43 or BT-58) serves a different purpose from the endpoint. The two values may happen to be equal.

### Mappings to fix or document

| Terms | What the code does | Expected interpretation |
|---|---|---|
| BT-34, BT-49 | The [seller](../src/pax.XRechnung.NET/BaseDtos/InvoiceSellerPartyMapperBase.cs) and [buyer](../src/pax.XRechnung.NET/BaseDtos/InvoiceBuyerPartyMapperBase.cs) DTO mappers ignore incoming endpoints and write `RegistrationName` as scheme `EM`. All 32 DTO outputs changed endpoint data. | Store both the electronic address and EAS scheme. Preserve them independently of legal names and contacts, as the calculated API already does. |
| BT-27–33, BT-44–48 | [XmlParty](../src/pax.XRechnung.NET/XmlModels/XmlParty.cs) labels a trading name as BT-27 and an industry code as BT-30. [XmlPartyLegalEntity](../src/pax.XRechnung.NET/XmlModels/XmlPartyLegalEntity.cs) labels registration name as BT-30 and company ID as BT-31. | Use the paths above. BT-30/47 support an optional scheme. BT-31/48 use `PartyTaxScheme/CompanyID` with tax scheme VAT. BT-32 uses a separate non-VAT tax scheme, e.g. FC. A single tax scheme loses simultaneous registrations. The buyer DTO reads BT-48 but omits it on write. |
| BT-21, BT-22 | [XmlInvoice](../src/pax.XRechnung.NET/XmlModels/XmlInvoice.cs) has a single string. [XmlInvoiceNote](../src/pax.XRechnung.NET/XmlModels/XmlInvoiceNote.cs) is disconnected and labels both properties BT-21. | Preserve repeated `cbc:Note` values including an optional subject prefix such as `#ADU#`. [01.02a](../src/pax.XRechnung.NET.tests/Resources/standard/01.02a-INVOICE_ubl.xml) is a useful test. BT-20 is a separate payment terms note. BR-DE-18 specifies the Skonto format including a terminating line break. |
| BT-162, BT-163 | [XmlPostalAddress.BlockName](../src/pax.XRechnung.NET/XmlModels/XmlPostalAddress.cs) writes `cbc:BlockName`. | Use `cac:AddressLine/cbc:Line` on each postal address. `cbc:AdditionalStreetName` is the second line. |
| BT-82 | [XmlPaymentMeans.PaymentMeansText](../src/pax.XRechnung.NET/XmlModels/XmlPaymentMeans.cs) writes `cbc:InstructionNote`. | Use `cbc:PaymentMeansCode/@name`. BT-83 is a separate `cbc:PaymentID`. |
| BT-84–91 | One account and one payment instruction. [PaymentMeansMapperBase](../src/pax.XRechnung.NET/BaseDtos/PaymentMeansMapperBase.cs) always builds a transfer account. | Multiple BG-17 accounts require repeated payment structures. For direct debit use `PaymentMandate` for BT-89/91 and `PartyIdentification/ID[@schemeID='SEPA']` on the seller or payee for BT-90. |
| BT-18, BT-128 | The header reference lacks the type discriminator. [XmlInvoiceLine.ObjectIdentifier](../src/pax.XRechnung.NET/XmlModels/XmlInvoiceLine.cs) writes `cbc:UUID`. | For invoiced objects use the document reference ID and sibling `cbc:DocumentTypeCode` of `130`. Header uses `AdditionalDocumentReference`, line uses `DocumentReference`. Keep supporting documents distinct. |
| BT-106–119 | [XmlMonetaryTotal](../src/pax.XRechnung.NET/XmlModels/XmlMonetaryTotals.cs) uses several BG labels for BTs. [XmlVatBreakdown.TaxAmount](../src/pax.XRechnung.NET/XmlModels/XmlVatBreakdown.cs) is labeled BG-116. | The document TaxAmount is BT-110. BG-23 is each TaxSubtotal, containing BT-116 taxable basis and BT-117 tax. A second TaxTotal without subtotals carries BT-111 in BT-6 currency. |
| BT-124, BT-125 | [BinaryObject](../src/pax.XRechnung.NET/XmlModels/BinaryObject.cs) creates an embedded object by default. [DocumentReferenceMapperBase](../src/pax.XRechnung.NET/BaseDtos/DocumentReferenceMapperBase.cs) reconstructs only embedded content. | Support a URI without fabricating a binary attachment. Keep file name, MIME type and base64 content together for embedded files. |
| BT-158 | [XmlItem](../src/pax.XRechnung.NET/XmlModels/XmlItem.cs) labels CatalogueItemIdentification as classification. | Use repeating `cac:CommodityClassification/cbc:ItemClassificationCode` with mandatory `@listID` and optional `@listVersionID`. BT-157 is a different ID with mandatory `@schemeID`. |

A `SpecificationId` annotation is a hint. The serializer follows `XmlElement`, `XmlAttribute` and the parent hierarchy. Shared types such as [XmlAllowanceCharge](../src/pax.XRechnung.NET/XmlModels/XmlAllowanceCharge.cs) and [XmlContact](../src/pax.XRechnung.NET/XmlModels/XmlContact.cs) need context to determine their BTs.

## Validation against Chapter 12

[Validate / ValidateXmlText](../src/pax.XRechnung.NET/XmlInvoiceValidator.cs) check the UBL schema. [ValidateSchematron](../src/pax.XRechnung.NET/XmlInvoiceVlidator.Schematron.cs) without a URI checks the profile, then schema, then the compiled EN 16931 and XRechnung rules. Its model overload first serializes, so it can validate a different document from the one received. The [pinned configuration](../src/pax.XRechnung.NET/Resources/Schematrons/XRechnung-2026-08-31/PROVENANCE.txt) is [KoSIT 2026-08-31](https://github.com/itplr-kosit/validator-configuration-xrechnung/releases/tag/v2026-08-31), EN 16931 1.3.16 and XRechnung Schematron 2.6.0. The profile identifier correctly ends in `xrechnung_3.0` for 3.0.2.

The following is an assertion ID inventory with selected runtime probes. Matching IDs do not prove that the expressions implement every condition. Leading zeros were normalized.

| PDF section | Result in the bundled UBL stylesheets |
|---|---|
| [12.2, pp. 74–77](302-XRechnung-2024-06-20.pdf#page=74) | All 58 listed numbered BR IDs found. |
| [12.3, pp. 78–79](302-XRechnung-2024-06-20.pdf#page=78) | 23 of 24 BR-CO IDs found. BR-CO-25 is absent. See the [upstream discussion](https://github.com/ConnectingEurope/eInvoicing-EN16931/issues/500). |
| [12.4, pp. 80–90](302-XRechnung-2024-06-20.pdf#page=80) | 76 of 96 VAT rules match by normalized ID. The remaining IGIC and IPSI families correspond by subject to BR-AF-01…10 and BR-AG-01…10, where the PDF uses BR-IG and BR-IP. |
| [12.5, pp. 90–91](302-XRechnung-2024-06-20.pdf#page=90) | All 16 listed Peppol IDs found. R120 is a warning in the bundle. |
| [12.6, pp. 92–93](302-XRechnung-2024-06-20.pdf#page=92) | Of 30 German entries, 25 match directly. BR-DE-23, -24 and -25 each split into a/b assertions, -29 refers to R061, and -12 has no separate assertion. BR-DE-11 checks for a nonblank delivery postcode. |

Additional checks on copies of the original samples, changing only the indicated fields per experiment, yielded the following.

| Input change | Local result |
|---|---|
| 01.01a, remove payment terms, leaving a positive amount and no due date | **Passed** despite BR-CO-25 in the supplied PDF. Check BT-9 or BT-20 separately if enforcing this edition. |
| 02.01a, remove delivery postcode, then separately replace the original with `???` | Missing failed BR-DE-11. The placeholder passed. No independent postal format check was observed. |
| 01.01a, remove both endpoints, then separately use a company name as an EM address | Missing failed R010 and R020. The name passed. |
| 01.01a, insert seller BlockName, line UUID and payment InstructionNote | Passed with UBL-CR-153, UBL-CR-515 and UBL-CR-681 warnings respectively. |
| 01.01a, change type to 384 without a preceding reference | Passed with BR-DE-26 warning. BG-3 remains unavailable in the model. |

The bundle also includes rules introduced after the PDF, including BR-TMP-2 for external URLs and BR-DE-TMP-32, an informational delivery date or period check. Local severity overrides downgrade BR-CL-21 and BR-CL-23 to warnings and promote UBL-CR-646 to an error. Read the findings as well as `IsValid`.

## Suggested repair order

1. **Protect amounts and identities.** Start with 02.03a and 02.05a. Require unchanged BT-113/114/115, taxes and endpoints after mapping, or an explicit unsupported-input diagnostic before rewriting. Cover the other six amount differences next.
2. **Preserve absence.** Start with 01.01a and 01.04a. Avoid creating optional names, contact details and rates when missing. Keep required-field failures visible. Check both R008 and BR-O-05.
3. **Fix paths and repetitions.** Cover address line 3, payment text, item classification, object references, notes, tax schemes, payment accounts and both currencies. Assert paths, attributes and occurrence counts as well as validation.
4. **Add unsupported groups in small slices.** Begin with order and contract references, then periods and delivery, preceding invoices, direct debit, payee and tax representative. Keep the calculated API's supported subset explicit.
5. **Keep a separate validation checklist.** Add paired positive and negative cases for Chapter 12, especially BR-CO-25 and warning-only paths. Recheck with the next KoSIT bundle. Review CreditNote, CII and Extension separately before claiming those profiles.

## Field index

[Header](#header-notes-and-process-control) · [Seller](#seller) · [Buyer](#buyer) · [Other parties](#payee-and-seller-tax-representative) · [Delivery](#delivery-and-invoice-period) · [Payment](#payment-instructions) · [Adjustments](#document-allowances-and-charges) · [Totals](#totals-and-vat-breakdown) · [Attachments](#supporting-documents) · [Lines](#invoice-line-and-line-period) · [Line adjustments](#line-allowances-and-charges) · [Prices](#price-and-line-vat) · [Items](#item-information-and-attributes)

Search by **BT number**, English name or XML element. The page links use the PDF viewer's page numbers, 11 higher than the printed numbers in Chapter 11. The BG cardinality applies within its parent. Each term's cardinality applies **when its containing group is present**. For example, BT-89 is required inside a direct debit, while the direct debit group itself is conditional.

- **UBL** paths start at `ubl:Invoice`. Use the namespace constants in [XmlInvoiceWriter](../src/pax.XRechnung.NET/XmlInvoiceWriter.cs). `cac` means aggregate, `cbc` basic and `@` an attribute. Every monetary amount also carries `@currencyID`.
- **Model** shows the [XML model](../src/pax.XRechnung.NET/XmlModels) member relative to the object named before each table. A plain name means a field exists. **Partial** flags a limitation. **Gap** names an incorrect or insufficient substitute. A dash means no mapped field in that layer.
- **DTO** describes the default [InvoiceMapper](../src/pax.XRechnung.NET/BaseDtos/InvoiceMapper.cs) and **Calc** the [InvoiceInput](../src/pax.XRechnung.NET/Invoicing/InvoiceInput.cs) generation path. `=` marks a fixed, derived or reused value. A field in one layer does not imply it is exposed through another. Identifier values use `Content` and optionally `SchemeIdentifier`. Endpoint values use `Content` and `SchemeId`.
- **Seen** counts distinct original fixtures containing the indicated element or attribute, out of 32. The counts distinguish currencies, reference types, tax schemes, SEPA IDs and charge indicators. BT-21 counts notes starting with a three-letter subject between hash signs. **127 terms** appeared in at least one original. Zero means no example in this corpus. Presence alone does not test the mapping.

### Header, notes and process control

Invoice root · [BG-1](302-XRechnung-2024-06-20.pdf#page=47) invoice note (0..∞) · [BG-2](302-XRechnung-2024-06-20.pdf#page=47) process control (1) · [BG-3](302-XRechnung-2024-06-20.pdf#page=47) preceding invoice reference (0..∞).

Model starts at `XmlInvoice`. For BT-18 use type 130 on the reference. For BT-21/22 only one raw note survives. The DTO and calculated paths use the model defaults for BT-23/24.

| Term · PDF | Occurs | UBL | Model | DTO | Calc | Seen |
|---|---|---|---|---|---|---:|
| [BT-1](302-XRechnung-2024-06-20.pdf#page=44) Invoice number | 1 | `cbc:ID` | `Id.Content` | `Id` | `Number` | 32 |
| [BT-2](302-XRechnung-2024-06-20.pdf#page=44) Invoice issue date | 1 | `cbc:IssueDate` | `IssueDate` | `IssueDate` | `IssueDate` | 32 |
| [BT-3](302-XRechnung-2024-06-20.pdf#page=45) Invoice type code | 1 | `cbc:InvoiceTypeCode` | `InvoiceTypeCode` | `InvoiceTypeCode` | `=380` | 32 |
| [BT-5](302-XRechnung-2024-06-20.pdf#page=45) Invoice currency code | 1 | `cbc:DocumentCurrencyCode` | `DocumentCurrencyCode` | `DocumentCurrencyCode` | `CurrencyCode` | 32 |
| [BT-6](302-XRechnung-2024-06-20.pdf#page=45) VAT accounting currency code | 0..1 | `cbc:TaxCurrencyCode` | — | — | — | 4 |
| [BT-7](302-XRechnung-2024-06-20.pdf#page=45) Value added tax point date | 0..1 | `cbc:TaxPointDate` | — | — | — | 4 |
| [BT-8](302-XRechnung-2024-06-20.pdf#page=45) Value added tax point date code | 0..1 | `cac:InvoicePeriod/cbc:DescriptionCode` | — | — | — | 0 |
| [BT-9](302-XRechnung-2024-06-20.pdf#page=46) Payment due date | 0..1 | `cbc:DueDate` | `DueDate` | `DueDate` | `DueDate` | 22 |
| [BT-10](302-XRechnung-2024-06-20.pdf#page=46) Buyer reference | 1 | `cbc:BuyerReference` | `BuyerReference` | `BuyerParty.BuyerReference` | `BuyerReference` | 32 |
| [BT-11](302-XRechnung-2024-06-20.pdf#page=46) Project reference | 0..1 | `cac:ProjectReference/cbc:ID` | — | — | — | 11 |
| [BT-12](302-XRechnung-2024-06-20.pdf#page=46) Contract reference | 0..1 | `cac:ContractDocumentReference/cbc:ID` | — | — | — | 15 |
| [BT-13](302-XRechnung-2024-06-20.pdf#page=46) Purchase order reference | 0..1 | `cac:OrderReference/cbc:ID` | — | — | — | 16 |
| [BT-14](302-XRechnung-2024-06-20.pdf#page=46) Sales order reference | 0..1 | `cac:OrderReference/cbc:SalesOrderID` | — | — | — | 12 |
| [BT-15](302-XRechnung-2024-06-20.pdf#page=46) Receiving advice reference | 0..1 | `cac:ReceiptDocumentReference/cbc:ID` | — | — | — | 0 |
| [BT-16](302-XRechnung-2024-06-20.pdf#page=46) Despatch advice reference | 0..1 | `cac:DespatchDocumentReference/cbc:ID` | — | — | — | 0 |
| [BT-17](302-XRechnung-2024-06-20.pdf#page=46) Tender or lot reference | 0..1 | `cac:OriginatorDocumentReference/cbc:ID` | — | — | — | 5 |
| [BT-18](302-XRechnung-2024-06-20.pdf#page=46) Invoiced object identifier | 0..1 | `cac:AdditionalDocumentReference/cbc:ID` | **Gap** `type130` | — | — | 0 |
| [BT-19](302-XRechnung-2024-06-20.pdf#page=46) Buyer accounting reference | 0..1 | `cbc:AccountingCost` | — | — | — | 0 |
| [BT-20](302-XRechnung-2024-06-20.pdf#page=46) Payment terms | 0..1 | `cac:PaymentTerms/cbc:Note` | `PaymentTerms.Note` | `PaymentTermsNote` | `PaymentTerms` | 27 |
| [BT-21](302-XRechnung-2024-06-20.pdf#page=61) Invoice note subject code | 0..1 | `cbc:Note` | Partial `Note` (prefix) | Partial `Note` | Partial `Note` | 22 |
| [BT-22](302-XRechnung-2024-06-20.pdf#page=61) Invoice note | 1 | `cbc:Note` | Partial `Note` (single) | Partial `Note` | Partial `Note` | 22 |
| [BT-23](302-XRechnung-2024-06-20.pdf#page=68) Business process type | 1 | `cbc:ProfileID` | `ProfileId` | `=default` | `=default` | 32 |
| [BT-24](302-XRechnung-2024-06-20.pdf#page=68) Specification identifier | 1 | `cbc:CustomizationID` | `CustomizationId` | `=default` | `=default` | 32 |
| [BT-25](302-XRechnung-2024-06-20.pdf#page=66) Preceding Invoice reference | 1 | `cac:BillingReference/cac:InvoiceDocumentReference/cbc:ID` | — | — | — | 1 |
| [BT-26](302-XRechnung-2024-06-20.pdf#page=66) Preceding Invoice issue date | 0..1 | `cac:BillingReference/cac:InvoiceDocumentReference/cbc:IssueDate` | — | — | — | 0 |

### Seller

[BG-4](302-XRechnung-2024-06-20.pdf#page=47) seller (1) · [BG-5](302-XRechnung-2024-06-20.pdf#page=69) seller postal address (1) · [BG-6](302-XRechnung-2024-06-20.pdf#page=69) seller contact (1).

Model starts at `SellerParty.Party`, DTO at `SellerParty` and Calc at `Seller`. The default mapper uses `Name` for both trading name and contact. BT-31 and BT-32 share one slot, distinguished by `TaxScheme.Id`. The DTO has only one `TaxId` and a global scheme.

| Term · PDF | Occurs | UBL | Model | DTO | Calc | Seen |
|---|---|---|---|---|---|---:|
| [BT-27](302-XRechnung-2024-06-20.pdf#page=68) Seller name | 1 | `cac:AccountingSupplierParty/cac:Party/cac:PartyLegalEntity/cbc:RegistrationName` | `PartyLegalEntity.RegistrationName` | `RegistrationName` | `Name` | 32 |
| [BT-28](302-XRechnung-2024-06-20.pdf#page=68) Seller trading name | 0..1 | `cac:AccountingSupplierParty/cac:Party/cac:PartyName/cbc:Name` | Partial `PartyName.Name` (default) | `Name` | `=Name` | 21 |
| [BT-29](302-XRechnung-2024-06-20.pdf#page=68) Seller identifier | 0..∞ | `cac:AccountingSupplierParty/cac:Party/cac:PartyIdentification/cbc:ID` | `Identifiers[].Id` | — | — | 8 |
| [BT-30](302-XRechnung-2024-06-20.pdf#page=68) Seller legal registration identifier | 0..1 | `cac:AccountingSupplierParty/cac:Party/cac:PartyLegalEntity/cbc:CompanyID` | Partial `PartyLegalEntity.CompanyId` (scheme) | — | — | 21 |
| [BT-31](302-XRechnung-2024-06-20.pdf#page=69) Seller VAT identifier | 0..1 | `cac:AccountingSupplierParty/cac:Party/cac:PartyTaxScheme/cbc:CompanyID` | Partial `PartyTaxScheme.CompanyId` (VAT) | Partial `TaxId` | `VatId` | 31 |
| [BT-32](302-XRechnung-2024-06-20.pdf#page=69) Seller tax registration identifier | 0..1 | `cac:AccountingSupplierParty/cac:Party/cac:PartyTaxScheme/cbc:CompanyID` | Partial `PartyTaxScheme.CompanyId` (non-VAT) | Partial `TaxId` | — | 12 |
| [BT-33](302-XRechnung-2024-06-20.pdf#page=69) Seller additional legal information | 0..1 | `cac:AccountingSupplierParty/cac:Party/cac:PartyLegalEntity/cbc:CompanyLegalForm` | `PartyLegalEntity.CompanyLegalForm` | `=zero-rate` | — | 20 |
| [BT-34](302-XRechnung-2024-06-20.pdf#page=69) Seller electronic address | 1 | `cac:AccountingSupplierParty/cac:Party/cbc:EndpointID` | `EndpointId` | **Gap** `RegistrationName` | `EndpointValue+EndpointSchemeId` | 32 |
| [BT-35](302-XRechnung-2024-06-20.pdf#page=70) Seller address line 1 | 0..1 | `cac:AccountingSupplierParty/cac:Party/cac:PostalAddress/cbc:StreetName` | `PostalAddress.StreetName` | `StreetName` | `Street` | 31 |
| [BT-36](302-XRechnung-2024-06-20.pdf#page=70) Seller address line 2 | 0..1 | `cac:AccountingSupplierParty/cac:Party/cac:PostalAddress/cbc:AdditionalStreetName` | `PostalAddress.AdditionalStreetName` | — | — | 7 |
| [BT-162](302-XRechnung-2024-06-20.pdf#page=70) Seller address line 3 | 0..1 | `cac:AccountingSupplierParty/cac:Party/cac:PostalAddress/cac:AddressLine/cbc:Line` | **Gap** `BlockName` | — | — | 0 |
| [BT-37](302-XRechnung-2024-06-20.pdf#page=70) Seller city | 1 | `cac:AccountingSupplierParty/cac:Party/cac:PostalAddress/cbc:CityName` | `PostalAddress.City` | `City` | `City` | 32 |
| [BT-38](302-XRechnung-2024-06-20.pdf#page=70) Seller post code | 1 | `cac:AccountingSupplierParty/cac:Party/cac:PostalAddress/cbc:PostalZone` | `PostalAddress.PostCode` | `PostCode` | `Postcode` | 32 |
| [BT-39](302-XRechnung-2024-06-20.pdf#page=70) Seller country subdivision | 0..1 | `cac:AccountingSupplierParty/cac:Party/cac:PostalAddress/cbc:CountrySubentity` | — | — | — | 0 |
| [BT-40](302-XRechnung-2024-06-20.pdf#page=70) Seller country code | 1 | `cac:AccountingSupplierParty/cac:Party/cac:PostalAddress/cac:Country/cbc:IdentificationCode` | `PostalAddress.Country.IdentificationCode` | `CountryCode` | `CountryCode` | 32 |
| [BT-41](302-XRechnung-2024-06-20.pdf#page=69) Seller contact point | 1 | `cac:AccountingSupplierParty/cac:Party/cac:Contact/cbc:Name` | `Contact.Name` | `=Name` | `ContactName` | 32 |
| [BT-42](302-XRechnung-2024-06-20.pdf#page=70) Seller contact telephone number | 1 | `cac:AccountingSupplierParty/cac:Party/cac:Contact/cbc:Telephone` | `Contact.Telephone` | `Telefone` | `Phone` | 32 |
| [BT-43](302-XRechnung-2024-06-20.pdf#page=70) Seller contact email address | 1 | `cac:AccountingSupplierParty/cac:Party/cac:Contact/cbc:ElectronicMail` | `Contact.Email` | `Email` | `Email` | 32 |

### Buyer

[BG-7](302-XRechnung-2024-06-20.pdf#page=47) buyer (1) · [BG-8](302-XRechnung-2024-06-20.pdf#page=50) buyer postal address (1) · [BG-9](302-XRechnung-2024-06-20.pdf#page=50) buyer contact (0..1).

Model starts at `BuyerParty.Party`, DTO at `BuyerParty` and Calc at `Buyer`. Optional trading name and contact email can be emitted empty. Set the buyer VAT scheme to `VAT`. The shared identifier list does not enforce BT-46’s upper bound.

| Term · PDF | Occurs | UBL | Model | DTO | Calc | Seen |
|---|---|---|---|---|---|---:|
| [BT-44](302-XRechnung-2024-06-20.pdf#page=49) Buyer name | 1 | `cac:AccountingCustomerParty/cac:Party/cac:PartyLegalEntity/cbc:RegistrationName` | `PartyLegalEntity.RegistrationName` | `RegistrationName` | `Name` | 32 |
| [BT-45](302-XRechnung-2024-06-20.pdf#page=49) Buyer trading name | 0..1 | `cac:AccountingCustomerParty/cac:Party/cac:PartyName/cbc:Name` | Partial `PartyName.Name` (default) | `Name` | `=Name` | 11 |
| [BT-46](302-XRechnung-2024-06-20.pdf#page=49) Buyer identifier | 0..1 | `cac:AccountingCustomerParty/cac:Party/cac:PartyIdentification/cbc:ID` | `Identifiers[].Id` | — | — | 20 |
| [BT-47](302-XRechnung-2024-06-20.pdf#page=49) Buyer legal registration identifier | 0..1 | `cac:AccountingCustomerParty/cac:Party/cac:PartyLegalEntity/cbc:CompanyID` | Partial `PartyLegalEntity.CompanyId` (scheme) | Partial `CompanyId` | — | 7 |
| [BT-48](302-XRechnung-2024-06-20.pdf#page=50) Buyer VAT identifier | 0..1 | `cac:AccountingCustomerParty/cac:Party/cac:PartyTaxScheme/cbc:CompanyID` | `PartyTaxScheme.CompanyId` | Read only `TaxId` | `VatId` | 10 |
| [BT-49](302-XRechnung-2024-06-20.pdf#page=50) Buyer electronic address | 1 | `cac:AccountingCustomerParty/cac:Party/cbc:EndpointID` | `EndpointId` | **Gap** `RegistrationName` | `EndpointValue+EndpointSchemeId` | 32 |
| [BT-50](302-XRechnung-2024-06-20.pdf#page=51) Buyer address line 1 | 0..1 | `cac:AccountingCustomerParty/cac:Party/cac:PostalAddress/cbc:StreetName` | `PostalAddress.StreetName` | `StreetName` | `Street` | 31 |
| [BT-51](302-XRechnung-2024-06-20.pdf#page=51) Buyer address line 2 | 0..1 | `cac:AccountingCustomerParty/cac:Party/cac:PostalAddress/cbc:AdditionalStreetName` | `PostalAddress.AdditionalStreetName` | — | — | 8 |
| [BT-163](302-XRechnung-2024-06-20.pdf#page=51) Buyer address line 3 | 0..1 | `cac:AccountingCustomerParty/cac:Party/cac:PostalAddress/cac:AddressLine/cbc:Line` | **Gap** `BlockName` | — | — | 7 |
| [BT-52](302-XRechnung-2024-06-20.pdf#page=51) Buyer city | 1 | `cac:AccountingCustomerParty/cac:Party/cac:PostalAddress/cbc:CityName` | `PostalAddress.City` | `City` | `City` | 32 |
| [BT-53](302-XRechnung-2024-06-20.pdf#page=51) Buyer post code | 1 | `cac:AccountingCustomerParty/cac:Party/cac:PostalAddress/cbc:PostalZone` | `PostalAddress.PostCode` | `PostCode` | `Postcode` | 32 |
| [BT-54](302-XRechnung-2024-06-20.pdf#page=51) Buyer country subdivision | 0..1 | `cac:AccountingCustomerParty/cac:Party/cac:PostalAddress/cbc:CountrySubentity` | — | — | — | 0 |
| [BT-55](302-XRechnung-2024-06-20.pdf#page=51) Buyer country code | 1 | `cac:AccountingCustomerParty/cac:Party/cac:PostalAddress/cac:Country/cbc:IdentificationCode` | `PostalAddress.Country.IdentificationCode` | `CountryCode` | `CountryCode` | 32 |
| [BT-56](302-XRechnung-2024-06-20.pdf#page=50) Buyer contact point | 0..1 | `cac:AccountingCustomerParty/cac:Party/cac:Contact/cbc:Name` | `Contact.Name` | `=Name` | `ContactName` | 17 |
| [BT-57](302-XRechnung-2024-06-20.pdf#page=50) Buyer contact telephone number | 0..1 | `cac:AccountingCustomerParty/cac:Party/cac:Contact/cbc:Telephone` | `Contact.Telephone` | `Telefone` | `Phone` | 7 |
| [BT-58](302-XRechnung-2024-06-20.pdf#page=50) Buyer contact email address | 0..1 | `cac:AccountingCustomerParty/cac:Party/cac:Contact/cbc:ElectronicMail` | Partial `Contact.Email` (default) | `Email` | `Email` | 10 |

### Payee and seller tax representative

[BG-10](302-XRechnung-2024-06-20.pdf#page=47) payee (0..1) · [BG-11](302-XRechnung-2024-06-20.pdf#page=47) seller tax representative party (0..1) · [BG-12](302-XRechnung-2024-06-20.pdf#page=71) seller tax representative postal address (1).

Both top-level parties are missing. BG-12 belongs inside BG-11. The payee bank account under payment instructions does not supply a separate payee party.

| Term · PDF | Occurs | UBL | Model | DTO | Calc | Seen |
|---|---|---|---|---|---|---:|
| [BT-59](302-XRechnung-2024-06-20.pdf#page=64) Payee name | 1 | `cac:PayeeParty/cac:PartyName/cbc:Name` | — | — | — | 6 |
| [BT-60](302-XRechnung-2024-06-20.pdf#page=64) Payee identifier | 0..1 | `cac:PayeeParty/cac:PartyIdentification/cbc:ID` | — | — | — | 5 |
| [BT-61](302-XRechnung-2024-06-20.pdf#page=64) Payee legal registration identifier | 0..1 | `cac:PayeeParty/cac:PartyLegalEntity/cbc:CompanyID` | — | — | — | 0 |
| [BT-62](302-XRechnung-2024-06-20.pdf#page=71) Seller tax representative name | 1 | `cac:TaxRepresentativeParty/cac:PartyName/cbc:Name` | — | — | — | 5 |
| [BT-63](302-XRechnung-2024-06-20.pdf#page=71) Seller tax representative VAT identifier | 1 | `cac:TaxRepresentativeParty/cac:PartyTaxScheme/cbc:CompanyID` | — | — | — | 5 |
| [BT-64](302-XRechnung-2024-06-20.pdf#page=71) Tax representative address line 1 | 0..1 | `cac:TaxRepresentativeParty/cac:PostalAddress/cbc:StreetName` | — | — | — | 0 |
| [BT-65](302-XRechnung-2024-06-20.pdf#page=71) Tax representative address line 2 | 0..1 | `cac:TaxRepresentativeParty/cac:PostalAddress/cbc:AdditionalStreetName` | — | — | — | 0 |
| [BT-164](302-XRechnung-2024-06-20.pdf#page=71) Tax representative address line 3 | 0..1 | `cac:TaxRepresentativeParty/cac:PostalAddress/cac:AddressLine/cbc:Line` | — | — | — | 0 |
| [BT-66](302-XRechnung-2024-06-20.pdf#page=72) Tax representative city | 0..1 | `cac:TaxRepresentativeParty/cac:PostalAddress/cbc:CityName` | — | — | — | 0 |
| [BT-67](302-XRechnung-2024-06-20.pdf#page=72) Tax representative post code | 0..1 | `cac:TaxRepresentativeParty/cac:PostalAddress/cbc:PostalZone` | — | — | — | 0 |
| [BT-68](302-XRechnung-2024-06-20.pdf#page=72) Tax representative country subdivision | 0..1 | `cac:TaxRepresentativeParty/cac:PostalAddress/cbc:CountrySubentity` | — | — | — | 0 |
| [BT-69](302-XRechnung-2024-06-20.pdf#page=72) Tax representative country code | 1 | `cac:TaxRepresentativeParty/cac:PostalAddress/cac:Country/cbc:IdentificationCode` | — | — | — | 5 |

### Delivery and invoice period

[BG-13](302-XRechnung-2024-06-20.pdf#page=47) delivery information (0..1) · [BG-14](302-XRechnung-2024-06-20.pdf#page=53) invoicing period (0..1) · [BG-15](302-XRechnung-2024-06-20.pdf#page=53) deliver to address (0..1).

The header period sits directly under Invoice in UBL. The existing line period cannot substitute for it. Delivery address fields belong under DeliveryLocation.

| Term · PDF | Occurs | UBL | Model | DTO | Calc | Seen |
|---|---|---|---|---|---|---:|
| [BT-70](302-XRechnung-2024-06-20.pdf#page=53) Deliver to party name | 0..1 | `cac:Delivery/cac:DeliveryParty/cac:PartyName/cbc:Name` | — | — | — | 11 |
| [BT-71](302-XRechnung-2024-06-20.pdf#page=53) Deliver to location identifier | 0..1 | `cac:Delivery/cac:DeliveryLocation/cbc:ID` | — | — | — | 5 |
| [BT-72](302-XRechnung-2024-06-20.pdf#page=53) Actual delivery date | 0..1 | `cac:Delivery/cbc:ActualDeliveryDate` | — | — | — | 8 |
| [BT-73](302-XRechnung-2024-06-20.pdf#page=62) Invoicing period start date | 0..1 | `cac:InvoicePeriod/cbc:StartDate` | — | — | — | 13 |
| [BT-74](302-XRechnung-2024-06-20.pdf#page=62) Invoicing period end date | 0..1 | `cac:InvoicePeriod/cbc:EndDate` | — | — | — | 13 |
| [BT-75](302-XRechnung-2024-06-20.pdf#page=52) Deliver to address line 1 | 0..1 | `cac:Delivery/cac:DeliveryLocation/cac:Address/cbc:StreetName` | — | — | — | 8 |
| [BT-76](302-XRechnung-2024-06-20.pdf#page=52) Deliver to address line 2 | 0..1 | `cac:Delivery/cac:DeliveryLocation/cac:Address/cbc:AdditionalStreetName` | — | — | — | 5 |
| [BT-165](302-XRechnung-2024-06-20.pdf#page=53) Deliver to address line 3 | 0..1 | `cac:Delivery/cac:DeliveryLocation/cac:Address/cac:AddressLine/cbc:Line` | — | — | — | 0 |
| [BT-77](302-XRechnung-2024-06-20.pdf#page=53) Deliver to city | 1 | `cac:Delivery/cac:DeliveryLocation/cac:Address/cbc:CityName` | — | — | — | 11 |
| [BT-78](302-XRechnung-2024-06-20.pdf#page=53) Deliver to post code | 1 | `cac:Delivery/cac:DeliveryLocation/cac:Address/cbc:PostalZone` | — | — | — | 11 |
| [BT-79](302-XRechnung-2024-06-20.pdf#page=53) Deliver to country subdivision | 0..1 | `cac:Delivery/cac:DeliveryLocation/cac:Address/cbc:CountrySubentity` | — | — | — | 5 |
| [BT-80](302-XRechnung-2024-06-20.pdf#page=53) Deliver to country code | 1 | `cac:Delivery/cac:DeliveryLocation/cac:Address/cac:Country/cbc:IdentificationCode` | — | — | — | 11 |

### Payment instructions

[BG-16](302-XRechnung-2024-06-20.pdf#page=47) payment instructions (1) · [BG-17](302-XRechnung-2024-06-20.pdf#page=66) credit transfer (0..∞) · [BG-18](302-XRechnung-2024-06-20.pdf#page=66) payment card information (0..1) · [BG-19](302-XRechnung-2024-06-20.pdf#page=66) direct debit (0..1).

Model and DTO start at `PaymentMeans`, Calc at `Payment`. BT-90 is shown from the seller party instead. Its alternative payee path is `cac:PayeeParty/cac:PartyIdentification/cbc:ID` with scheme `SEPA`. The card structure also requires `cbc:NetworkID` in UBL.

| Term · PDF | Occurs | UBL | Model | DTO | Calc | Seen |
|---|---|---|---|---|---|---:|
| [BT-81](302-XRechnung-2024-06-20.pdf#page=65) Payment means type code | 1 | `cac:PaymentMeans/cbc:PaymentMeansCode` | Partial `PaymentMeansTypeCode` (single) | `PaymentMeansTypeCode` | `=30` | 32 |
| [BT-82](302-XRechnung-2024-06-20.pdf#page=66) Payment means text | 0..1 | `cac:PaymentMeans/cbc:PaymentMeansCode/@name` | **Gap** `InstructionNote` | — | — | 2 |
| [BT-83](302-XRechnung-2024-06-20.pdf#page=66) Remittance information | 0..1 | `cac:PaymentMeans/cbc:PaymentID` | `PaymentId` | — | `Reference` | 9 |
| [BT-84](302-XRechnung-2024-06-20.pdf#page=52) Payment account identifier | 1 | `cac:PaymentMeans/cac:PayeeFinancialAccount/cbc:ID` | Partial `PayeeFinancialAccount.Id` (single) | `Iban` | `Iban` | 26 |
| [BT-85](302-XRechnung-2024-06-20.pdf#page=52) Payment account name | 0..1 | `cac:PaymentMeans/cac:PayeeFinancialAccount/cbc:Name` | Partial `PayeeFinancialAccount.Name` (single) | `Name` | `AccountName` | 10 |
| [BT-86](302-XRechnung-2024-06-20.pdf#page=52) Payment service provider identifier | 0..1 | `cac:PaymentMeans/cac:PayeeFinancialAccount/cac:FinancialInstitutionBranch/cbc:ID` | Partial `PayeeFinancialAccount.FinancialInstitutionBranch.Id` (single) | `Bic` | `Bic` | 9 |
| [BT-87](302-XRechnung-2024-06-20.pdf#page=65) Payment card primary account number | 1 | `cac:PaymentMeans/cac:CardAccount/cbc:PrimaryAccountNumberID` | `PaymentCardInformation.Number` | — | — | 2 |
| [BT-88](302-XRechnung-2024-06-20.pdf#page=65) Payment card holder name | 0..1 | `cac:PaymentMeans/cac:CardAccount/cbc:HolderName` | `PaymentCardInformation.Name` | — | — | 2 |
| [BT-89](302-XRechnung-2024-06-20.pdf#page=54) Mandate reference identifier | 1 | `cac:PaymentMeans/cac:PaymentMandate/cbc:ID` | — | — | — | 3 |
| [BT-90](302-XRechnung-2024-06-20.pdf#page=54) Bank assigned creditor identifier | 1 | `cac:AccountingSupplierParty/cac:Party/cac:PartyIdentification/cbc:ID` | Partial `Identifiers[].Id` (SEPA) | — | — | 3 |
| [BT-91](302-XRechnung-2024-06-20.pdf#page=54) Debited account identifier | 1 | `cac:PaymentMeans/cac:PaymentMandate/cac:PayerFinancialAccount/cbc:ID` | — | — | — | 3 |

### Document allowances and charges

[BG-20](302-XRechnung-2024-06-20.pdf#page=47) document level allowances (0..∞) · [BG-21](302-XRechnung-2024-06-20.pdf#page=47) document level charges (0..∞).

Model starts at `AllowanceCharges[]`, Calc at `DocumentAdjustments[]`. `ChargeIndicator` is false for BT-92–98 and true for BT-99–105. The calculated path uses `IsCharge`. It accepts fixed amounts with a reason.

| Term · PDF | Occurs | UBL | Model | DTO | Calc | Seen |
|---|---|---|---|---|---|---:|
| [BT-92](302-XRechnung-2024-06-20.pdf#page=55) Document level allowance amount | 1 | `cac:AllowanceCharge/cbc:Amount` | `AllowanceAmount` | — | `Amount` | 5 |
| [BT-93](302-XRechnung-2024-06-20.pdf#page=55) Document level allowance base amount | 0..1 | `cac:AllowanceCharge/cbc:BaseAmount` | `AllowanceBaseAmount` | — | — | 5 |
| [BT-94](302-XRechnung-2024-06-20.pdf#page=55) Document level allowance percentage | 0..1 | `cac:AllowanceCharge/cbc:MultiplierFactorNumeric` | `AllowancePercentage` | — | — | 5 |
| [BT-95](302-XRechnung-2024-06-20.pdf#page=55) Document level allowance VAT category code | 1 | `cac:AllowanceCharge/cac:TaxCategory/cbc:ID` | `TaxCategory.Id` | — | `=S` | 5 |
| [BT-96](302-XRechnung-2024-06-20.pdf#page=55) Document level allowance VAT rate | 0..1 | `cac:AllowanceCharge/cac:TaxCategory/cbc:Percent` | Partial `TaxCategory.Percent` (always) | — | `Vat.Rate` | 5 |
| [BT-97](302-XRechnung-2024-06-20.pdf#page=55) Document level allowance reason | 0..1 | `cac:AllowanceCharge/cbc:AllowanceChargeReason` | `AllowanceReason` | — | `Reason` | 5 |
| [BT-98](302-XRechnung-2024-06-20.pdf#page=55) Document level allowance reason code | 0..1 | `cac:AllowanceCharge/cbc:AllowanceChargeReasonCode` | `AllowanceReasonCode` | — | — | 5 |
| [BT-99](302-XRechnung-2024-06-20.pdf#page=56) Document level charge amount | 1 | `cac:AllowanceCharge/cbc:Amount` | `AllowanceAmount` | — | `Amount` | 6 |
| [BT-100](302-XRechnung-2024-06-20.pdf#page=56) Document level charge base amount | 0..1 | `cac:AllowanceCharge/cbc:BaseAmount` | `AllowanceBaseAmount` | — | — | 5 |
| [BT-101](302-XRechnung-2024-06-20.pdf#page=56) Document level charge percentage | 0..1 | `cac:AllowanceCharge/cbc:MultiplierFactorNumeric` | `AllowancePercentage` | — | — | 5 |
| [BT-102](302-XRechnung-2024-06-20.pdf#page=56) Document level charge VAT category code | 1 | `cac:AllowanceCharge/cac:TaxCategory/cbc:ID` | `TaxCategory.Id` | — | `=S` | 6 |
| [BT-103](302-XRechnung-2024-06-20.pdf#page=56) Document level charge VAT rate | 0..1 | `cac:AllowanceCharge/cac:TaxCategory/cbc:Percent` | Partial `TaxCategory.Percent` (always) | — | `Vat.Rate` | 6 |
| [BT-104](302-XRechnung-2024-06-20.pdf#page=56) Document level charge reason | 0..1 | `cac:AllowanceCharge/cbc:AllowanceChargeReason` | `AllowanceReason` | — | `Reason` | 6 |
| [BT-105](302-XRechnung-2024-06-20.pdf#page=56) Document level charge reason code | 0..1 | `cac:AllowanceCharge/cbc:AllowanceChargeReasonCode` | `AllowanceReasonCode` | — | — | 4 |

### Totals and VAT breakdown

[BG-22](302-XRechnung-2024-06-20.pdf#page=48) document totals (1) · [BG-23](302-XRechnung-2024-06-20.pdf#page=48) vat breakdown (1..∞).

Model starts at `XmlInvoice` for BT-106–115 and `TaxTotal.TaxSubTotal[]` for BT-116–121. Use `TaxAmount/@currencyID` to distinguish BT-110 from BT-111. The zero-rate DTO branch emits a fixed small-business explanation. The calculated path groups S rates separately.

| Term · PDF | Occurs | UBL | Model | DTO | Calc | Seen |
|---|---|---|---|---|---|---:|
| [BT-106](302-XRechnung-2024-06-20.pdf#page=57) Sum of Invoice line net amount | 1 | `cac:LegalMonetaryTotal/cbc:LineExtensionAmount` | `LegalMonetaryTotal.LineExtensionAmount` | `=sum` | `=sum` | 32 |
| [BT-107](302-XRechnung-2024-06-20.pdf#page=57) Sum of allowances on document level | 0..1 | `cac:LegalMonetaryTotal/cbc:AllowanceTotalAmount` | `LegalMonetaryTotal.SumOfAllowancesOnDocumentLevel` | — | `=sum` | 6 |
| [BT-108](302-XRechnung-2024-06-20.pdf#page=57) Sum of charges on document level | 0..1 | `cac:LegalMonetaryTotal/cbc:ChargeTotalAmount` | `LegalMonetaryTotal.ChargeTotalAmount` | — | `=sum` | 7 |
| [BT-109](302-XRechnung-2024-06-20.pdf#page=57) Invoice total amount without VAT | 1 | `cac:LegalMonetaryTotal/cbc:TaxExclusiveAmount` | `LegalMonetaryTotal.TaxExclusiveAmount` | `=sum` | `=sum` | 32 |
| [BT-110](302-XRechnung-2024-06-20.pdf#page=57) Invoice total VAT amount | 0..1 | `cac:TaxTotal/cbc:TaxAmount` | `TaxTotal.TaxAmount` | `=tax` | `=tax` | 32 |
| [BT-111](302-XRechnung-2024-06-20.pdf#page=57) Invoice total VAT amount in accounting currency | 0..1 | `cac:TaxTotal/cbc:TaxAmount` | **Gap** `second-total` | — | — | 4 |
| [BT-112](302-XRechnung-2024-06-20.pdf#page=57) Invoice total amount with VAT | 1 | `cac:LegalMonetaryTotal/cbc:TaxInclusiveAmount` | `LegalMonetaryTotal.TaxInclusiveAmount` | `=sum` | `=sum` | 32 |
| [BT-113](302-XRechnung-2024-06-20.pdf#page=57) Paid amount | 0..1 | `cac:LegalMonetaryTotal/cbc:PrepaidAmount` | `LegalMonetaryTotal.PrepaidAmount` | — | — | 7 |
| [BT-114](302-XRechnung-2024-06-20.pdf#page=57) Rounding amount | 0..1 | `cac:LegalMonetaryTotal/cbc:PayableRoundingAmount` | `LegalMonetaryTotal.PayableRoundingAmount` | — | — | 2 |
| [BT-115](302-XRechnung-2024-06-20.pdf#page=57) Amount due for payment | 1 | `cac:LegalMonetaryTotal/cbc:PayableAmount` | `LegalMonetaryTotal.PayableAmount` | `=recomputed` | `=sum` | 32 |
| [BT-116](302-XRechnung-2024-06-20.pdf#page=72) VAT category taxable amount | 1 | `cac:TaxTotal/cac:TaxSubtotal/cbc:TaxableAmount` | `TaxableAmount` | `=one-basis` | `=per-rate` | 32 |
| [BT-117](302-XRechnung-2024-06-20.pdf#page=72) VAT category tax amount | 1 | `cac:TaxTotal/cac:TaxSubtotal/cbc:TaxAmount` | `TaxAmount` | `=one-tax` | `=per-rate` | 32 |
| [BT-118](302-XRechnung-2024-06-20.pdf#page=72) VAT category code | 1 | `cac:TaxTotal/cac:TaxSubtotal/cac:TaxCategory/cbc:ID` | `TaxCategory.Id` | Partial `GlobalTaxCategory` | `=S` | 32 |
| [BT-119](302-XRechnung-2024-06-20.pdf#page=73) VAT category rate | 1 | `cac:TaxTotal/cac:TaxSubtotal/cac:TaxCategory/cbc:Percent` | `TaxCategory.Percent` | Partial `GlobalTax` | `=per-rate` | 32 |
| [BT-120](302-XRechnung-2024-06-20.pdf#page=73) VAT exemption reason text | 0..1 | `cac:TaxTotal/cac:TaxSubtotal/cac:TaxCategory/cbc:TaxExemptionReason` | `TaxCategory.ExemptionReason` | `=zero-rate` | — | 2 |
| [BT-121](302-XRechnung-2024-06-20.pdf#page=73) VAT exemption reason code | 0..1 | `cac:TaxTotal/cac:TaxSubtotal/cac:TaxCategory/cbc:TaxExemptionReasonCode` | `TaxCategory.ExemptionReasonCode` | — | — | 5 |

### Supporting documents

[BG-24](302-XRechnung-2024-06-20.pdf#page=48) additional supporting documents (0..∞).

Model and DTO start at `AdditionalDocumentReferences[]`. These are supporting documents without the object reference discriminator. BT-125 includes `@mimeCode` and `@filename`.

| Term · PDF | Occurs | UBL | Model | DTO | Calc | Seen |
|---|---|---|---|---|---|---:|
| [BT-122](302-XRechnung-2024-06-20.pdf#page=48) Supporting document reference | 1 | `cac:AdditionalDocumentReference/cbc:ID` | `Id` | `Id` | — | 12 |
| [BT-123](302-XRechnung-2024-06-20.pdf#page=48) Supporting document description | 0..1 | `cac:AdditionalDocumentReference/cbc:DocumentDescription` | `DocumentDescription` | `DocumentDescription` | — | 12 |
| [BT-124](302-XRechnung-2024-06-20.pdf#page=48) External document location | 0..1 | `cac:AdditionalDocumentReference/cac:Attachment/cac:ExternalReference/cbc:URI` | Partial `Attachment.ExternalReference.Uri` (default) | — | — | 0 |
| [BT-125](302-XRechnung-2024-06-20.pdf#page=48) Attached document | 0..1 | `cac:AdditionalDocumentReference/cac:Attachment/cbc:EmbeddedDocumentBinaryObject` | `Attachment.EmbeddedDocumentBinaryObject` | `Content+MimeCode+FileName` | — | 11 |

### Invoice line and line period

[BG-25](302-XRechnung-2024-06-20.pdf#page=48) invoice line (1..∞) · [BG-26](302-XRechnung-2024-06-20.pdf#page=59) invoice line period (0..1).

Model and DTO start at `InvoiceLines[]`, Calc at `Lines[]`. The [DTO period helper](../src/pax.XRechnung.NET/BaseDtos/InvoiceMapperUtils.cs) requires both dates on write and adds times. The CIUS allows one bound. The DTO rounds quantity and unit price.

| Term · PDF | Occurs | UBL | Model | DTO | Calc | Seen |
|---|---|---|---|---|---|---:|
| [BT-126](302-XRechnung-2024-06-20.pdf#page=58) Invoice line identifier | 1 | `cac:InvoiceLine/cbc:ID` | `Id` | `Id` | `Id` | 32 |
| [BT-127](302-XRechnung-2024-06-20.pdf#page=58) Invoice line note | 0..1 | `cac:InvoiceLine/cbc:Note` | `Note` | `Note` | — | 9 |
| [BT-128](302-XRechnung-2024-06-20.pdf#page=58) Invoice line object identifier | 0..1 | `cac:InvoiceLine/cac:DocumentReference/cbc:ID` | **Gap** `UUID` | — | — | 0 |
| [BT-129](302-XRechnung-2024-06-20.pdf#page=58) Invoiced quantity | 1 | `cac:InvoiceLine/cbc:InvoicedQuantity` | `InvoicedQuantity.Value` | Partial `Quantity` | `Quantity` | 32 |
| [BT-130](302-XRechnung-2024-06-20.pdf#page=58) Invoiced quantity unit of measure code | 1 | `cac:InvoiceLine/cbc:InvoicedQuantity/@unitCode` | `InvoicedQuantity.UnitCode` | `QuantityCode` | `UnitCode` | 32 |
| [BT-131](302-XRechnung-2024-06-20.pdf#page=58) Invoice line net amount | 1 | `cac:InvoiceLine/cbc:LineExtensionAmount` | `LineExtensionAmount` | `=product` | `=net` | 32 |
| [BT-132](302-XRechnung-2024-06-20.pdf#page=58) Referenced purchase order line reference | 0..1 | `cac:InvoiceLine/cac:OrderLineReference/cbc:LineID` | `OrderLineReference.LineId` | — | — | 6 |
| [BT-133](302-XRechnung-2024-06-20.pdf#page=58) Invoice line Buyer accounting reference | 0..1 | `cac:InvoiceLine/cbc:AccountingCost` | `BuyerAccountingReference` | — | — | 0 |
| [BT-134](302-XRechnung-2024-06-20.pdf#page=61) Invoice line period start date | 0..1 | `cac:InvoiceLine/cac:InvoicePeriod/cbc:StartDate` | `InvoicePeriod.StartDate` | Partial `StartDate` | — | 11 |
| [BT-135](302-XRechnung-2024-06-20.pdf#page=61) Invoice line period end date | 0..1 | `cac:InvoiceLine/cac:InvoicePeriod/cbc:EndDate` | `InvoicePeriod.EndDate` | Partial `EndDate` | — | 11 |

### Line allowances and charges

[BG-27](302-XRechnung-2024-06-20.pdf#page=59) invoice line allowances (0..∞) · [BG-28](302-XRechnung-2024-06-20.pdf#page=59) invoice line charges (0..∞).

Model starts at `InvoiceLines[].Allowances[]`, Calc at `Lines[].Adjustments[]`. False selects BT-136–140, true selects BT-141–145. The collection name covers both.

| Term · PDF | Occurs | UBL | Model | DTO | Calc | Seen |
|---|---|---|---|---|---|---:|
| [BT-136](302-XRechnung-2024-06-20.pdf#page=59) Invoice line allowance amount | 1 | `cac:InvoiceLine/cac:AllowanceCharge/cbc:Amount` | `AllowanceAmount` | — | `Amount` | 0 |
| [BT-137](302-XRechnung-2024-06-20.pdf#page=59) Invoice line allowance base amount | 0..1 | `cac:InvoiceLine/cac:AllowanceCharge/cbc:BaseAmount` | `AllowanceBaseAmount` | — | — | 0 |
| [BT-138](302-XRechnung-2024-06-20.pdf#page=59) Invoice line allowance percentage | 0..1 | `cac:InvoiceLine/cac:AllowanceCharge/cbc:MultiplierFactorNumeric` | `AllowancePercentage` | — | — | 0 |
| [BT-139](302-XRechnung-2024-06-20.pdf#page=59) Invoice line allowance reason | 0..1 | `cac:InvoiceLine/cac:AllowanceCharge/cbc:AllowanceChargeReason` | `AllowanceReason` | — | `Reason` | 0 |
| [BT-140](302-XRechnung-2024-06-20.pdf#page=59) Invoice line allowance reason code | 0..1 | `cac:InvoiceLine/cac:AllowanceCharge/cbc:AllowanceChargeReasonCode` | `AllowanceReasonCode` | — | — | 0 |
| [BT-141](302-XRechnung-2024-06-20.pdf#page=60) Invoice line charge amount | 1 | `cac:InvoiceLine/cac:AllowanceCharge/cbc:Amount` | `AllowanceAmount` | — | `Amount` | 0 |
| [BT-142](302-XRechnung-2024-06-20.pdf#page=60) Invoice line charge base amount | 0..1 | `cac:InvoiceLine/cac:AllowanceCharge/cbc:BaseAmount` | `AllowanceBaseAmount` | — | — | 0 |
| [BT-143](302-XRechnung-2024-06-20.pdf#page=60) Invoice line charge percentage | 0..1 | `cac:InvoiceLine/cac:AllowanceCharge/cbc:MultiplierFactorNumeric` | `AllowancePercentage` | — | — | 0 |
| [BT-144](302-XRechnung-2024-06-20.pdf#page=60) Invoice line charge reason | 0..1 | `cac:InvoiceLine/cac:AllowanceCharge/cbc:AllowanceChargeReason` | `AllowanceReason` | — | `Reason` | 0 |
| [BT-145](302-XRechnung-2024-06-20.pdf#page=60) Invoice line charge reason code | 0..1 | `cac:InvoiceLine/cac:AllowanceCharge/cbc:AllowanceChargeReasonCode` | `AllowanceReasonCode` | — | — | 0 |

### Price and line VAT

[BG-29](302-XRechnung-2024-06-20.pdf#page=59) price details (1) · [BG-30](302-XRechnung-2024-06-20.pdf#page=59) line vat information (1).

Model and DTO start at `InvoiceLines[]`, Calc at `Lines[]`. Price discounts belong under Price, separately from line allowances. The calculated path assumes a base of one in the invoiced unit. The XML model always writes a non-nullable rate and defaults to 19.

| Term · PDF | Occurs | UBL | Model | DTO | Calc | Seen |
|---|---|---|---|---|---|---:|
| [BT-146](302-XRechnung-2024-06-20.pdf#page=67) Item net price | 1 | `cac:InvoiceLine/cac:Price/cbc:PriceAmount` | `PriceDetails.PriceAmount` | Partial `UnitPrice` | `UnitPrice` | 32 |
| [BT-147](302-XRechnung-2024-06-20.pdf#page=67) Item price discount | 0..1 | `cac:InvoiceLine/cac:Price/cac:AllowanceCharge/cbc:Amount` | — | — | — | 0 |
| [BT-148](302-XRechnung-2024-06-20.pdf#page=67) Item gross price | 0..1 | `cac:InvoiceLine/cac:Price/cac:AllowanceCharge/cbc:BaseAmount` | — | — | — | 0 |
| [BT-149](302-XRechnung-2024-06-20.pdf#page=67) Item price base quantity | 0..1 | `cac:InvoiceLine/cac:Price/cbc:BaseQuantity` | `PriceDetails.PriceBaseQuantity.Value` | — | `=1` | 2 |
| [BT-150](302-XRechnung-2024-06-20.pdf#page=67) Item price base quantity unit of measure code | 0..1 | `cac:InvoiceLine/cac:Price/cbc:BaseQuantity/@unitCode` | Partial `PriceDetails.PriceBaseQuantity.UnitCode` (always) | — | `=UnitCode` | 2 |
| [BT-151](302-XRechnung-2024-06-20.pdf#page=63) Invoiced item VAT category code | 1 | `cac:InvoiceLine/cac:Item/cac:ClassifiedTaxCategory/cbc:ID` | `Item.ClassifiedTaxCategory.Id` | `=global` | `=S` | 32 |
| [BT-152](302-XRechnung-2024-06-20.pdf#page=64) Invoiced item VAT rate | 0..1 | `cac:InvoiceLine/cac:Item/cac:ClassifiedTaxCategory/cbc:Percent` | Partial `Item.ClassifiedTaxCategory.Percent` (always) | `=global` | `Vat.Rate` | 31 |

### Item information and attributes

[BG-31](302-XRechnung-2024-06-20.pdf#page=59) item information (1) · [BG-32](302-XRechnung-2024-06-20.pdf#page=63) item attributes (0..∞).

Model and DTO start at `InvoiceLines[]`, Calc at `Lines[]`. The two item identifier schemes are described in the mapping notes above. BG-32 can repeat within each item.

| Term · PDF | Occurs | UBL | Model | DTO | Calc | Seen |
|---|---|---|---|---|---|---:|
| [BT-153](302-XRechnung-2024-06-20.pdf#page=62) Item name | 1 | `cac:InvoiceLine/cac:Item/cbc:Name` | `Item.Name` | `Name` | `Name` | 32 |
| [BT-154](302-XRechnung-2024-06-20.pdf#page=62) Item description | 0..1 | `cac:InvoiceLine/cac:Item/cbc:Description` | `Item.Description` | `Description` | `Description` | 14 |
| [BT-155](302-XRechnung-2024-06-20.pdf#page=63) Item Sellers identifier | 0..1 | `cac:InvoiceLine/cac:Item/cac:SellersItemIdentification/cbc:ID` | `Item.SellersIdentifier.Id` | — | — | 17 |
| [BT-156](302-XRechnung-2024-06-20.pdf#page=63) Item Buyers identifier | 0..1 | `cac:InvoiceLine/cac:Item/cac:BuyersItemIdentification/cbc:ID` | `Item.BuyersIdentifier.Id` | — | — | 0 |
| [BT-157](302-XRechnung-2024-06-20.pdf#page=63) Item standard identifier | 0..1 | `cac:InvoiceLine/cac:Item/cac:StandardItemIdentification/cbc:ID` | `Item.StandardIdentifier.Id` | — | — | 0 |
| [BT-158](302-XRechnung-2024-06-20.pdf#page=63) Item classification identifier | 0..∞ | `cac:InvoiceLine/cac:Item/cac:CommodityClassification/cbc:ItemClassificationCode` | **Gap** `CatalogueItemIdentification` | — | — | 6 |
| [BT-159](302-XRechnung-2024-06-20.pdf#page=63) Item country of origin | 0..1 | `cac:InvoiceLine/cac:Item/cac:OriginCountry/cbc:IdentificationCode` | `Item.CountryOfOrigin.IdentificationCode` | — | — | 0 |
| [BT-160](302-XRechnung-2024-06-20.pdf#page=62) Item attribute name | 1 | `cac:InvoiceLine/cac:Item/cac:AdditionalItemProperty/cbc:Name` | `Item.Attributes[].Name` | — | — | 0 |
| [BT-161](302-XRechnung-2024-06-20.pdf#page=62) Item attribute value | 1 | `cac:InvoiceLine/cac:Item/cac:AdditionalItemProperty/cbc:Value` | `Item.Attributes[].Value` | — | — | 0 |
