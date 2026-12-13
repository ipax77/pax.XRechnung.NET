# Compatibility results for 0.5.0

Release verification on 2026-12-12 used the local .NET 10 library, pinned offline
rules and the [fixture suites](../src/pax.XRechnung.NET.tests/CompatibilityTests.cs).
Each supported case validates the original, maps, serializes, validates the
result, re-imports and compares business terms. Blocked cases require the
specific diagnostic and field. These counts describe the samples only.
See [BT-131 discrepancies and proposed options](#bt-131-discrepancies-and-proposed-options)
for why a validated invoice can still fail conversion.

## FeRD 2.3.3 Comfort

Every source passed the original validator. **19 of 22** now round-trip, including
the original ten. The comparison covers IDs, schemes, notes, parties, dates,
references, payments, quantities, prices, adjustments, VAT and all totals.
Numeric spellings, XML prefixes, indentation and empty optional values do not
affect the comparison. The [manifest](../src/pax.XRechnung.NET.tests/Resources/zugferd/examples.sha256)
records all relative paths and SHA-256 digests.

| File | Conversion |
|---|---|
| EN16931_1_Teilrechnung.xml | Blocked at BT-131 on line 4 |
| EN16931_2_Teilrechnung.xml | Pass |
| EN16931_AbweichenderZahlungsempf.xml | Pass |
| EN16931_Betriebskostenabrechnung.xml | Pass |
| EN16931_Einfach.xml | Pass |
| EN16931_Einfach_DueDate.xml | Pass |
| EN16931_Einfach_negativePaymentDue.xml | Pass |
| EN16931_Elektron.xml | Pass with distinct project ID and name |
| EN16931_ElektronischeAdresse.xml | Pass with despatch advice |
| EN16931_Gutschrift.xml | Pass |
| EN16931_Haftpflichtversicherung_Versicherungssteuer.xml | Pass |
| EN16931_Innergemeinschaftliche_Lieferungen.xml | Pass with independent prices |
| EN16931_Kraftfahrversicherung_Bruttopreise.xml | Blocked at BT-131 on lines 1 and 2 |
| EN16931_Miete.xml | Pass with despatch advice |
| EN16931_OEPNV.xml | Pass |
| EN16931_Physiotherapeut.xml | Pass after omitting the empty project |
| EN16931_Rabatte.xml | Pass |
| EN16931_Rechnungskorrektur.xml | Pass with despatch advice |
| EN16931_RechnungsUebertragung.xml | Pass with despatch advice |
| EN16931_Reisekostenabrechnung.xml | Pass with independent prices |
| EN16931_Sachversicherung_berechneter_Steuersatz.xml | Blocked at BT-131 on line 1 |
| EN16931_SEPA_Prenotification.xml | Pass with creditor, mandate and debtor account |

### Price declarations

The pinned FeRD rules check nonnegative prices (BR-27 and BR-28) and sum
declared line totals (BR-CO-10). Passing those checks does not prove that the
net price and quantity reproduce each line. The stricter conversion check keeps
the source declarations intact and refuses mismatches. Blank discount means
none was declared. All rows have no line adjustments. A dash in the base column
means the default of one. No discount was calculated from a price difference.

| Example | Line | Gross | Discount | Net | Base | Quantity | Declared net | Checked net |
|---|---|---:|---:|---:|---:|---:|---:|---:|
| 1_Teilrechnung | 1 | 4 | 0.6667 | 3.3333 | – | 3 | 10.00 | 10.00 |
| 1_Teilrechnung | 2 | 5.50 | | 5.50 | – | 1 | 5.50 | 5.50 |
| 1_Teilrechnung | 3 | 5.49 | | 5.49 | – | 20 | 109.80 | 109.80 |
| 1_Teilrechnung | 4 | 2.77 | | 2.77 | – | 20 | 55.46 | 55.40 |
| Innergemeinschaftliche_Lieferungen | 1 | 1000 | | 100 | 1 | 10 | 1000 | 1000 |
| Innergemeinschaftliche_Lieferungen | 2 | 1000 | | 100 | 1 | 10 | 1000 | 1000 |
| Kraftfahrversicherung_Bruttopreise | 1 | 80.0006 | | 67.2244 | – | 1 | 80.00 | 67.22 |
| Kraftfahrversicherung_Bruttopreise | 2 | 140.0000 | | 117.6471 | – | 1 | 140.00 | 117.65 |
| Reisekostenabrechnung | 1 | 158.88 | | 158.88 | – | 1 | 158.88 | 158.88 |
| Reisekostenabrechnung | 2 | 14 | | 11.76 | – | 1 | 11.76 | 11.76 |
| Reisekostenabrechnung | 3 | 25 | | 23.36 | – | 1 | 23.36 | 23.36 |
| Reisekostenabrechnung | 4 | 21.50 | | 20.09 | – | 1 | 20.09 | 20.09 |
| Sachversicherung_berechneter_Steuersatz | 1 | 1163.40 | | 1000 | – | 1 | 1163.40 | 1000 |

## Standard UBL conversions

All 32 UBL imports retain BT-115 in BeInX. **28 of 32** convert through
both Comfort and standard XRechnung CII and back to valid UBL. The twelve
original library successes and the nine validated BeInX previews are retained.
The table reports each direction as a single pass only after the return trip.
The tests normalize the non-VAT registration marker for BT-32 to FC and compare
the identifiers themselves. BeInX has independent editing and preview limits.

| File | Earlier library | Both CII targets and back | BeInX preview |
|---|---|---|---|
| 01.01a-INVOICE_ubl.xml | Pass | Pass | Pass |
| 01.02a-INVOICE_ubl.xml | Pass | Pass | Pass |
| 01.03a-INVOICE_ubl.xml | Pass | Pass | Pass |
| 01.04a-INVOICE_ubl.xml | – | Pass | – |
| 01.05a-INVOICE_ubl.xml | – | Pass | – |
| 01.06a-INVOICE_ubl.xml | Pass | Pass | Pass |
| 01.07a-INVOICE_ubl.xml | Pass | Pass | Pass |
| 01.08a-INVOICE_ubl.xml | – | Pass | – |
| 01.09a-INVOICE_ubl.xml | – | Pass | – |
| 01.10a-INVOICE_ubl.xml | – | Pass | – |
| 01.11a-INVOICE_ubl.xml | – | Pass | – |
| 01.12a-INVOICE_ubl.xml | – | Pass | – |
| 01.13a-INVOICE_ubl.xml | Pass | Pass | Pass |
| 01.14a-INVOICE_ubl.xml | Pass | Pass | Pass |
| 01.15a-INVOICE_ubl.xml | Pass | Pass | Pass |
| 01.17a-INVOICE_ubl.xml | Pass | Pass | – |
| 01.18a-INVOICE_ubl.xml | – | Pass | – |
| 01.19a-INVOICE_ubl.xml | – | Pass | – |
| 01.20a-INVOICE_ubl.xml | – | Pass | – |
| 01.21a-INVOICE_ubl.xml | – | BT-48, two buyer registrations | – |
| 02.01a-INVOICE_ubl.xml | – | Pass | – |
| 02.02a-INVOICE_ubl.xml | – | Pass | – |
| 02.03a-INVOICE_ubl.xml | – | Pass | – |
| 02.04a-INVOICE_ubl.xml | – | Pass | – |
| 02.05a-INVOICE_ubl.xml | Pass | Pass | – |
| 02.06a-INVOICE_ubl.xml | Pass | Pass | Pass |
| 03.01a-INVOICE_ubl.xml | – | BT-131, line 3.3 declares 48.33 vs 48.34 | – |
| 03.02a-INVOICE_ubl.xml | – | Pass | – |
| 03.03a-INVOICE_ubl.xml | – | Pass | – |
| 03.04a-INVOICE_ubl.xml | – | BT-131, lines 2 and 3 declare 9223.92 and 241.47 vs 9223.91 and 241.46 | – |
| 03.05a-INVOICE_ubl.xml | – | BT-131, line 2 declares 6912.37 vs 6912.36 | – |
| 03.06a-INVOICE_ubl.xml | Pass | Pass | – |

## Other profile suites

- Basic Einfach, Rechnungskorrektur and Taxifahrt all validate and round-trip.
- Extended validates all six. Projektabschlussrechnung preserves four advances.
  Fremdwaehrung includes exchange-rate data, InnergemeinschLieferungMehrereBestellungen
  includes line-level order IDs, Kostenrechnung includes an invoicee, and
  Rechnungskorrektur and Warenrechnung include package quantities and additional
  pricing data. These five return field diagnostics and no partial invoice.
- KoSIT CII samples 01.01a, 01.05a, 01.20a and 03.02a validate and round-trip.
  The original 03.04a validates but has the same two line conflicts as its UBL
  counterpart. The three FeRD XRECHNUNG examples Einfach, Elektron and
  Reisekostenabrechnung fail the pinned KoSIT CII-SR-465 seller contact rule.
  The tests also remove routing and endpoints from a valid KoSIT example.

## BT-131 discrepancies and proposed options

### Current behavior in 0.5.0

BT-131 is the invoice line net amount. The [conversion check](../src/pax.XRechnung.NET/Cii/ZugferdXmlWriter.Checks.cs)
requires the declared amount to match the following calculation exactly.

```text
BT-131 = round to cents(quantity × net price / price base quantity)
         + line charges − line allowances
```

For example, [UBL 03.01a](../src/pax.XRechnung.NET.tests/Resources/standard/03.01a-INVOICE_ubl.xml)
declares EUR 48.33 on line 3.3. The stated price of EUR 0.1973 per day
multiplied by 245 days gives EUR 48.3385, which rounds to EUR 48.34.
UBL import succeeds, but the one-cent difference blocks CII export.
The same check runs on CII import, where a mismatch returns diagnostics
without a mapped invoice.

Recalculating the affected lines directly from the source XML using `decimal`
reproduced every reported discrepancy. The check reads decimal values from
the XML model and uses [exact arithmetic](../src/pax.XRechnung.NET/Invoicing/ExactInvoiceAmount.cs)
until rounding to cents. The check runs independently of the DTOs, so the
change from `double` to `decimal` in the DTOs leaves these results unchanged.

### Options for a future release

- **Preserve declared amounts with a warning.** For conversion of existing
  invoices, offer a mode that keeps the declared prices, quantities, line
  amounts and totals unchanged. Report the line ID, declared amount,
  calculated amount and difference on both CII import and export. Keep
  strict checking available and require it for newly generated invoices.
- **Limit warnings to one cent per line.** This narrower option would cover
  the three UBL examples blocked by BT-131 and KoSIT CII `03.04a`.
  The six-cent discrepancy in `1_Teilrechnung` and the larger insurance
  discrepancies would still block conversion and require source review.

Under either option, retain source and target validation and all other
conversion checks. Never infer a discount or silently recalculate totals.
Before counting a case as supported, test that strict mode still rejects it,
that the warning identifies each affected line, and that the validated
round-trip preserves the original business terms.

## Combined release checks

These historical checks predate the miPDFlib migration. See the [current PDF results](../tools/Invoice.GenerationProbe/RESULTS.md).

- `dotnet test pax.XRechnung.NET.sln -c Release` passed 311 library and 24 MCP tests.
- [Browser probe](../tools/Validator.WasmProbe/README.md) passed 25 cases twice
  offline with no requests. The [generation probe](../tools/Invoice.GenerationProbe/README.md)
  passed all 980 independent checks across mixed-vat, line-charge and layout-stress.
  All three PDFs passed veraPDF. Both PdfPig and pypdf extracted identical XML.
  Seven rendered pages were inspected for clipping and overlap.
- The local package SHA-256 was
  `364e2544173506c581a53dc1727102a5061703f6ce398ab71804fa615932e733`.
  BeInX restored that same hash from a local source into a fresh NuGet cache.
  Its 69 tests passed with `BEINX_UBL_SAMPLES` set to the standard directory,
  including blocked finalization and the legacy 0% and 19% fixtures.
  In separate clean Chromium contexts the published service worker completed
  installation before networking was disabled. Both legacy files imported and
  saved offline. A new navigation to the invoice list showed EUR 175.00 and
  EUR 208.25 respectively. Reopening each invoice retained both items, seller,
  buyer and account.
- The package contains the core assembly, rules, licenses and documentation.
  Its dependency list is unchanged. The core and BeInX graphs and published
  browser assets contain no archived ZUGFeRD, PdfPig, QuestPDF or MCP assembly.
  The additional 18 packaged validation resources match their manifests.
  Both clean browser builds contained a single pax.XRechnung.NET WebAssembly
  asset with SHA-256 `1cb71c54f4c8b4c39e565f5d78ea5dcd65aa3c224b997f691b81909086516ce7`.
  This was a local pack and test run. No package was published.
