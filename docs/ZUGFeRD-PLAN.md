# Native ZUGFeRD support in pax.XRechnung.NET 0.5.0

This document records the original migration scope. The [combined plan](../PLAN.md)
and [0.5.0 results](compatibility-0.5.0.md) supersede it.

## Goal and boundaries

Ship bidirectional ZUGFeRD 2.3.3 / Factur-X 1.07.3 EN16931 (Comfort) CII in the existing NuGet package. Remove BeInX's dependency on ZUGFeRD-csharp 18.0.1. The library already has independent validation and calculated CII generation. Use the archived 18.0.1 tag only to understand older documents. Keep the existing .NET 10, offline, WebAssembly and UBL contracts.

Other profiles, XRechnung CII, legacy ZUGFeRD syntax, complete optional term coverage, new PDF processing and broader BeInX editing are outside this release.

## Implementation sequence

1. Capture synthetic BeInX invoices before removing the old writer. Cover standard VAT, exemption, multiple lines, fractional quantities, addresses, identifiers and payments. Record the baseline of 32 standard UBL imports and nine valid CII previews.
2. Share `XmlInvoice` between UBL and CII. Implement `ZugferdXmlWriter.CheckConversion`, `Serialize` and `SerializeUtf8` in the core package. Delegate the existing calculated generator through `UblInvoiceGenerator.Map`. Keep PDF and MCP contracts stable.
3. Validate the original XML once using the pinned offline validator. Return the mapped invoice, validation report and field diagnostics from `ZugferdXmlReader.Read`. Preserve absent payment instructions. Keep the CII guideline separate from UBL customization.
4. Preserve identifiers, notes and subjects, parties and addresses, endpoints, VA/FC registrations, credit transfers, dates, delivery, product IDs, prices and units. Use decimal amounts for mixed VAT, exemptions, price bases, discounts, line and document adjustments, prepayments and rounding. Check declared line nets, tax bases, VAT, gross and payable balances. Never recalculate an imported declaration to make it fit.
5. Replace the BeInX descriptor mapper with an adapter using its existing DTO mapper and conversion restrictions. Retain the legacy third-line address convention for old files, original XML diagnostics, optional previews, export validation settings and the exact CII supplied to PDF/A-3. Block unsupported conversions before finalization.
6. Update documentation and package metadata. Pack locally, restore BeInX from that feed and verify both dependency graphs and published browser assets.

## Acceptance

- Validate the official EN16931 example after a semantic round trip, including both VAT groups and absent payment instructions.
- Cover complex monetary cases, invalid declarations, unsupported fields, malformed XML, DTD rejection, fractional prices, date-only periods, DTO persistence and deterministic UTF-8.
- Run the library, MCP and BeInX tests. Verify the nine baseline previews and unchanged balances across all 32 UBL imports. Check browser operation offline, PDF embedding and rejected finalization.
- No commercial dependency, legacy assembly, runtime network lookup or build-time dependency on the archived clone.
