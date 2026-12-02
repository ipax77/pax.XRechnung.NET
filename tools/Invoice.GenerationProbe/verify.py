#!/usr/bin/env python3
"""Verify stage-2 snapshots, UBL, CII and final PDF artifacts independently.

Reuses the stage-1 PDF container inspector, including optional veraPDF. No
invoice totals are recalculated here: output values are compared with the
snapshot and independently specified expected results for these three samples.
Text extraction establishes field presence, not visual layout correctness.
"""

from __future__ import annotations

import argparse
import copy
from datetime import date
from decimal import Decimal
import hashlib
import importlib.util
import json
from pathlib import Path
import re
import sys
import xml.etree.ElementTree as ET


INSPECTOR = Path(__file__).resolve().parents[1] / "Invoice.QuestPdfProbe" / "verify.py"
SPEC = importlib.util.spec_from_file_location("questpdf_probe_verifier", INSPECTOR)
if SPEC is None or SPEC.loader is None:
    raise RuntimeError(f"Cannot load the stage-1 PDF inspector: {INSPECTOR}")
base = importlib.util.module_from_spec(SPEC)
SPEC.loader.exec_module(base)

NS = base.NS | {
    "ubl": "urn:oasis:names:specification:ubl:schema:xsd:Invoice-2",
    "cac": "urn:oasis:names:specification:ubl:schema:xsd:CommonAggregateComponents-2",
    "cbc": "urn:oasis:names:specification:ubl:schema:xsd:CommonBasicComponents-2",
}
TOTALS = {
    "LineNetTotal": ("LineExtensionAmount", "LineTotalAmount"),
    "AllowanceTotal": ("AllowanceTotalAmount", "AllowanceTotalAmount"),
    "ChargeTotal": ("ChargeTotalAmount", "ChargeTotalAmount"),
    "TaxExclusiveTotal": ("TaxExclusiveAmount", "TaxBasisTotalAmount"),
    "TaxTotal": (None, "TaxTotalAmount"),
    "TaxInclusiveTotal": ("TaxInclusiveAmount", "GrandTotalAmount"),
    "PayableAmount": ("PayableAmount", "DuePayableAmount"),
}


def load_json(path: Path):
    return json.loads(path.read_text(encoding="utf-8-sig"), parse_float=Decimal)


def invoice_keys(value):
    # The direct probe uses PascalCase; MCP publishes the same model in camelCase.
    # Normalize only model property names without modifying retained artifacts.
    if isinstance(value, dict):
        return {key[0].upper() + key[1:]: invoice_keys(item) for key, item in value.items()}
    if isinstance(value, list):
        return [invoice_keys(item) for item in value]
    return value


def element(parent, path):
    node = parent.find(path, NS)
    if node is None:
        raise ValueError(f"Missing XML field: {path}")
    return node


def text_at(parent, path):
    return element(parent, path).text or ""


def number_at(parent, path):
    return Decimal(text_at(parent, path))


def description_column(pdf_path: Path) -> str:
    # This probe's table uses a 36pt margin, 30pt number column and 6pt cell
    # padding. Inspect the description column independently of the adjacent
    # quantities/prices and repeated page decorations. Keep every content word;
    # do not strip source text to accommodate a failed comparison.
    parts = []

    def visit(text, current_matrix, text_matrix, font, font_size):
        x = text_matrix[4] * current_matrix[0] + text_matrix[5] * current_matrix[2] + current_matrix[4]
        y = text_matrix[4] * current_matrix[1] + text_matrix[5] * current_matrix[3] + current_matrix[5]
        if abs(x - 72) < 0.5 and 36 < y < 806 and base.normalized(text) != "Beschreibung":
            parts.append(text)

    for page in base.PdfReader(pdf_path, strict=True).pages:
        page.extract_text(visitor_text=visit)
    return " ".join(parts)


def verify_sample(directory: Path, verapdf: str | None) -> dict:
    column_text = None
    if (directory / "invoice.pdf").is_file():
        column_text = description_column(directory / "invoice.pdf")
        (directory / "extracted-description-column.txt").write_text(column_text, encoding="utf-8")
    report = base.verify_sample(directory, directory.name == "layout-stress", verapdf,
                                expected_german_text=("München", "Lieferantenstraße", "Musterlösungen"),
                                description_text=column_text)

    def check(label, passed, details=None):
        entry = {"name": label, "passed": bool(passed)}
        if details is not None:
            entry["details"] = details
        report["checks"].append(entry)

    def equal(label, actual, expected):
        check(label, actual == expected, None if actual == expected else {"actual": actual, "expected": expected})

    try:
        snapshot = invoice_keys(load_json(directory / "snapshot.json"))
        source = invoice_keys(load_json(directory / "input.json"))
        details = snapshot["Details"]
        expected_input = copy.deepcopy(source)
        expected_input["Payment"]["Iban"] = "".join(source["Payment"]["Iban"].split()).upper()
        equal("snapshot-preserves-input-except-IBAN-formatting", details, expected_input)
        ubl_bytes = (directory / "invoice.ubl.xml").read_bytes()
        report["ublSha256"] = hashlib.sha256(ubl_bytes).hexdigest()
        ubl = ET.fromstring(ubl_bytes)
        cii = ET.fromstring((directory / "factur-x.xml").read_bytes())
        transaction = element(cii, "rsm:SupplyChainTradeTransaction")
        settlement = element(transaction, "ram:ApplicableHeaderTradeSettlement")
        ubl_totals = element(ubl, "cac:LegalMonetaryTotal")
        cii_totals = element(settlement, "ram:SpecifiedTradeSettlementHeaderMonetarySummation")
        visible_text = base.normalized((directory / "extracted-text.txt").read_text(encoding="utf-8"))

        def visible(label, value):
            if value is not None and str(value).strip():
                check("visible-input-" + label, base.normalized(str(value)) in visible_text, str(value))

        def visible_number(label, value):
            forms = base.number_forms(str(value), True)
            check("visible-snapshot-" + label, any(re.search(r"(?<![\d.,])" + re.escape(v) + r"(?![\d.,])", visible_text)
                                                   for v in forms), str(value))

        expected_values = ("151.62", "6.33", "3.27", "148.56", "24.95", "173.51", "173.51") \
            if directory.name == "line-charge" else ("150.51", "6.33", "3.27", "147.45", "24.73", "172.18", "172.18")
        for (field, (ubl_field, cii_field)), expected in zip(TOTALS.items(), expected_values, strict=True):
            value = Decimal(str(snapshot["Totals"][field]))
            equal("independent-expected-" + field, value, Decimal(expected))
            actual_ubl = number_at(ubl_totals, "cbc:" + ubl_field) if ubl_field else number_at(ubl, "cac:TaxTotal/cbc:TaxAmount")
            equal("UBL-snapshot-" + field, actual_ubl, value)
            equal("CII-snapshot-" + field, number_at(cii_totals, "ram:" + cii_field), value)
            visible_number(field, value)

        expected_vat = [("S", Decimal("7"), Decimal("27.32"), Decimal("1.91")),
                        ("S", Decimal("19"), Decimal("121.24" if directory.name == "line-charge" else "120.13"),
                         Decimal("23.04" if directory.name == "line-charge" else "22.82"))]
        snapshot_vat = sorted((v["CategoryCode"], Decimal(str(v["Rate"])), Decimal(str(v["TaxableAmount"])),
                               Decimal(str(v["TaxAmount"]))) for v in snapshot["VatBreakdown"])
        equal("independent-expected-VAT-breakdown", snapshot_vat, expected_vat)
        ubl_vat = sorted((text_at(v, "cac:TaxCategory/cbc:ID"), number_at(v, "cac:TaxCategory/cbc:Percent"),
                          number_at(v, "cbc:TaxableAmount"), number_at(v, "cbc:TaxAmount"))
                         for v in ubl.findall("cac:TaxTotal/cac:TaxSubtotal", NS))
        cii_vat = sorted((text_at(v, "ram:CategoryCode"), number_at(v, "ram:RateApplicablePercent"),
                          number_at(v, "ram:BasisAmount"), number_at(v, "ram:CalculatedAmount"))
                         for v in settlement.findall("ram:ApplicableTradeTax", NS))
        equal("UBL-snapshot-VAT-breakdown", ubl_vat, snapshot_vat)
        equal("CII-snapshot-VAT-breakdown", cii_vat, snapshot_vat)

        def adjustments(label, expected, ubl_items, cii_items, document_level):
            equal(label + "-UBL-count", len(ubl_items), len(expected))
            equal(label + "-CII-count", len(cii_items), len(expected))
            for index, (adjustment, u, c) in enumerate(zip(expected, ubl_items, cii_items, strict=True), 1):
                prefix = f"{label}-{index}"
                equal(prefix + "-UBL-charge-flag", text_at(u, "cbc:ChargeIndicator"), str(adjustment["IsCharge"]).lower())
                equal(prefix + "-CII-charge-flag", text_at(c, "ram:ChargeIndicator/udt:Indicator"), str(adjustment["IsCharge"]).lower())
                equal(prefix + "-UBL-amount", number_at(u, "cbc:Amount"), adjustment["Amount"])
                equal(prefix + "-CII-amount", number_at(c, "ram:ActualAmount"), adjustment["Amount"])
                equal(prefix + "-UBL-reason", text_at(u, "cbc:AllowanceChargeReason"), adjustment["Reason"])
                equal(prefix + "-CII-reason", text_at(c, "ram:Reason"), adjustment["Reason"])
                visible(prefix + "-reason", ("Zuschlag" if adjustment["IsCharge"] else "Nachlass") + ": " + adjustment["Reason"])
                visible(prefix + "-signed-amount", ("+" if adjustment["IsCharge"] else "-") +
                        f"{adjustment['Amount']:.2f}".replace(".", ",") + " " + details["CurrencyCode"])
                if document_level:
                    vat = adjustment["Vat"]
                    equal(prefix + "-UBL-VAT-category", text_at(u, "cac:TaxCategory/cbc:ID"), vat["CategoryCode"])
                    equal(prefix + "-CII-VAT-category", text_at(c, "ram:CategoryTradeTax/ram:CategoryCode"), vat["CategoryCode"])
                    equal(prefix + "-UBL-VAT-rate", number_at(u, "cac:TaxCategory/cbc:Percent"), vat["Rate"])
                    equal(prefix + "-CII-VAT-rate", number_at(c, "ram:CategoryTradeTax/ram:RateApplicablePercent"), vat["Rate"])

        adjustments("document-adjustments", details["DocumentAdjustments"], ubl.findall("cac:AllowanceCharge", NS),
                    settlement.findall("ram:SpecifiedTradeAllowanceCharge", NS), True)
        ubl_lines = ubl.findall("cac:InvoiceLine", NS)
        cii_lines = transaction.findall("ram:IncludedSupplyChainTradeLineItem", NS)
        equal("UBL-line-count", len(ubl_lines), len(snapshot["Lines"]))
        equal("CII-line-count", len(cii_lines), len(snapshot["Lines"]))
        for index, (line, u, c) in enumerate(zip(snapshot["Lines"], ubl_lines, cii_lines, strict=True), 1):
            prefix = f"line-{index}"
            data = line["Input"]
            equal(prefix + "-snapshot-input", data, details["Lines"][index - 1])
            for field, upath, cpath in (
                ("Id", "cbc:ID", "ram:AssociatedDocumentLineDocument/ram:LineID"),
                ("Name", "cac:Item/cbc:Name", "ram:SpecifiedTradeProduct/ram:Name"),
                ("Description", "cac:Item/cbc:Description", "ram:SpecifiedTradeProduct/ram:Description"),
            ):
                equal(prefix + "-UBL-" + field, u.findtext(upath, namespaces=NS), data[field])
                equal(prefix + "-CII-" + field, c.findtext(cpath, namespaces=NS), data[field])
            for field, upath, cpath in (
                ("Quantity", "cbc:InvoicedQuantity", "ram:SpecifiedLineTradeDelivery/ram:BilledQuantity"),
                ("UnitPrice", "cac:Price/cbc:PriceAmount", "ram:SpecifiedLineTradeAgreement/ram:NetPriceProductTradePrice/ram:ChargeAmount"),
            ):
                equal(prefix + "-UBL-" + field, number_at(u, upath), data[field])
                equal(prefix + "-CII-" + field, number_at(c, cpath), data[field])
            equal(prefix + "-UBL-net", number_at(u, "cbc:LineExtensionAmount"), line["NetAmount"])
            equal(prefix + "-CII-net", number_at(c, "ram:SpecifiedLineTradeSettlement/ram:SpecifiedTradeSettlementLineMonetarySummation/ram:LineTotalAmount"), line["NetAmount"])
            equal(prefix + "-UBL-unit", element(u, "cbc:InvoicedQuantity").get("unitCode"), data["UnitCode"])
            equal(prefix + "-CII-unit", element(c, "ram:SpecifiedLineTradeDelivery/ram:BilledQuantity").get("unitCode"), data["UnitCode"])
            equal(prefix + "-UBL-VAT-category", text_at(u, "cac:Item/cac:ClassifiedTaxCategory/cbc:ID"), data["Vat"]["CategoryCode"])
            equal(prefix + "-CII-VAT-category", text_at(c, "ram:SpecifiedLineTradeSettlement/ram:ApplicableTradeTax/ram:CategoryCode"), data["Vat"]["CategoryCode"])
            equal(prefix + "-UBL-VAT-rate", number_at(u, "cac:Item/cac:ClassifiedTaxCategory/cbc:Percent"), data["Vat"]["Rate"])
            equal(prefix + "-CII-VAT-rate", number_at(c, "ram:SpecifiedLineTradeSettlement/ram:ApplicableTradeTax/ram:RateApplicablePercent"), data["Vat"]["Rate"])
            adjustments(prefix + "-adjustments", data["Adjustments"], u.findall("cac:AllowanceCharge", NS),
                        c.findall("ram:SpecifiedLineTradeSettlement/ram:SpecifiedTradeAllowanceCharge", NS), False)

        for field, upath, cpath in (
            ("Number", "cbc:ID", "rsm:ExchangedDocument/ram:ID"),
            ("CurrencyCode", "cbc:DocumentCurrencyCode", "rsm:SupplyChainTradeTransaction/ram:ApplicableHeaderTradeSettlement/ram:InvoiceCurrencyCode"),
            ("BuyerReference", "cbc:BuyerReference", "rsm:SupplyChainTradeTransaction/ram:ApplicableHeaderTradeAgreement/ram:BuyerReference"),
            ("Note", "cbc:Note", "rsm:ExchangedDocument/ram:IncludedNote/ram:Content"),
            ("PaymentTerms", "cac:PaymentTerms/cbc:Note", "rsm:SupplyChainTradeTransaction/ram:ApplicableHeaderTradeSettlement/ram:SpecifiedTradePaymentTerms/ram:Description"),
        ):
            equal("UBL-input-" + field, ubl.findtext(upath, namespaces=NS), details[field])
            equal("CII-input-" + field, cii.findtext(cpath, namespaces=NS), details[field])
            visible(field, details[field])
        for field, upath, cpath in (
            ("IssueDate", "cbc:IssueDate", "rsm:ExchangedDocument/ram:IssueDateTime/udt:DateTimeString"),
            ("DueDate", "cbc:DueDate", "rsm:SupplyChainTradeTransaction/ram:ApplicableHeaderTradeSettlement/ram:SpecifiedTradePaymentTerms/ram:DueDateDateTime/udt:DateTimeString"),
        ):
            value = date.fromisoformat(details[field])
            equal("UBL-input-" + field, text_at(ubl, upath), value.isoformat())
            equal("CII-input-" + field, text_at(cii, cpath), value.strftime("%Y%m%d"))
            visible(field, value.strftime("%d.%m.%Y"))

        for role, ubl_role in (("Seller", "AccountingSupplierParty"), ("Buyer", "AccountingCustomerParty")):
            party = details[role]
            u = element(ubl, "cac:" + ubl_role + "/cac:Party")
            c = element(transaction, "ram:ApplicableHeaderTradeAgreement/ram:" + role + "TradeParty")
            for field, upath, cpath in (
                ("Name", "cac:PartyLegalEntity/cbc:RegistrationName", "ram:Name"),
                ("Street", "cac:PostalAddress/cbc:StreetName", "ram:PostalTradeAddress/ram:LineOne"),
                ("Postcode", "cac:PostalAddress/cbc:PostalZone", "ram:PostalTradeAddress/ram:PostcodeCode"),
                ("City", "cac:PostalAddress/cbc:CityName", "ram:PostalTradeAddress/ram:CityName"),
                ("CountryCode", "cac:PostalAddress/cac:Country/cbc:IdentificationCode", "ram:PostalTradeAddress/ram:CountryID"),
                ("VatId", "cac:PartyTaxScheme/cbc:CompanyID", "ram:SpecifiedTaxRegistration/ram:ID"),
                ("EndpointValue", "cbc:EndpointID", "ram:URIUniversalCommunication/ram:URIID"),
                ("ContactName", "cac:Contact/cbc:Name", "ram:DefinedTradeContact/ram:PersonName"),
                ("Phone", "cac:Contact/cbc:Telephone", "ram:DefinedTradeContact/ram:TelephoneUniversalCommunication/ram:CompleteNumber"),
                ("Email", "cac:Contact/cbc:ElectronicMail", "ram:DefinedTradeContact/ram:EmailURIUniversalCommunication/ram:URIID"),
            ):
                equal(f"UBL-input-{role}-{field}", u.findtext(upath, namespaces=NS), party[field])
                equal(f"CII-input-{role}-{field}", c.findtext(cpath, namespaces=NS), party[field])
                visible(role + "-" + field, party[field])
            equal("UBL-input-" + role + "-EndpointSchemeId", element(u, "cbc:EndpointID").get("schemeID"), party["EndpointSchemeId"])
            equal("CII-input-" + role + "-EndpointSchemeId", element(c, "ram:URIUniversalCommunication/ram:URIID").get("schemeID"), party["EndpointSchemeId"])

        for field, upath, cpath in (
            ("MeansCode", "cac:PaymentMeans/cbc:PaymentMeansCode", "ram:SpecifiedTradeSettlementPaymentMeans/ram:TypeCode"),
            ("Iban", "cac:PaymentMeans/cac:PayeeFinancialAccount/cbc:ID", "ram:SpecifiedTradeSettlementPaymentMeans/ram:PayeePartyCreditorFinancialAccount/ram:IBANID"),
            ("AccountName", "cac:PaymentMeans/cac:PayeeFinancialAccount/cbc:Name", "ram:SpecifiedTradeSettlementPaymentMeans/ram:PayeePartyCreditorFinancialAccount/ram:AccountName"),
            ("Bic", "cac:PaymentMeans/cac:PayeeFinancialAccount/cac:FinancialInstitutionBranch/cbc:ID", "ram:SpecifiedTradeSettlementPaymentMeans/ram:PayeeSpecifiedCreditorFinancialInstitution/ram:BICID"),
            ("Reference", "cac:PaymentMeans/cbc:PaymentID", "ram:PaymentReference"),
        ):
            equal("UBL-input-Payment-" + field, ubl.findtext(upath, namespaces=NS), details["Payment"][field])
            equal("CII-input-Payment-" + field, settlement.findtext(cpath, namespaces=NS), details["Payment"][field])
            visible("Payment-" + field, details["Payment"][field])
        equal("UBL-all-amount-currencies", {node.get("currencyID") for node in ubl.iter() if node.tag.endswith("Amount")}, {details["CurrencyCode"]})
        equal("CII-tax-total-currency", element(cii_totals, "ram:TaxTotalAmount").get("currencyID"), details["CurrencyCode"])

        if (directory / "generation-report.json").exists():
            generation = load_json(directory / "generation-report.json")
            check("generation-reported-local-UBL-CII-valid", generation["IsValid"] and generation["ubl"]["IsValid"] and generation["cii"]["IsValid"])
        else:
            generation = load_json(directory / "validation-report.json")
            check("generation-reported-local-UBL-CII-valid", generation["success"] and generation["validation"]["ubl"]["isValid"] and generation["validation"]["cii"]["isValid"])
    except Exception as error:
        check("cross-format-verification-completed", False, f"{type(error).__name__}: {error}")

    report["passed"] = all(check["passed"] for check in report["checks"])
    (directory / "verification-report.json").write_text(json.dumps(report, indent=2, ensure_ascii=False, default=str) + "\n", encoding="utf-8")
    return report


def main() -> int:
    parser = argparse.ArgumentParser(description=__doc__)
    parser.add_argument("output", nargs="?", type=Path, default=Path("artifacts/invoice-generation"))
    parser.add_argument("--verapdf", help="veraPDF launcher path; omit to leave independent PDF/A validity unverified")
    args = parser.parse_args()
    results = [verify_sample(args.output / sample, args.verapdf) for sample in ("mixed-vat", "line-charge", "layout-stress")]
    for report in results:
        print(f"{report['sample']}: {'PASS' if report['passed'] else 'FAIL'}; "
              f"{sum(check['passed'] for check in report['checks'])}/{len(report['checks'])} checks; "
              f"PDF/A: {report['pdfaValidation']['status']}")
        for check in report["checks"]:
            if not check["passed"]:
                print(f"  FAIL: {check['name']}: {check.get('details', '')}")
    return 0 if all(report["passed"] for report in results) else 1


if __name__ == "__main__":
    sys.exit(main())
