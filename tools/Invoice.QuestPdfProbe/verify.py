#!/usr/bin/env python3
"""Independently inspect probe PDFs using pypdf; optionally run veraPDF.

This checks the final PDF, never modifies it, and does not infer PDF/A
conformance from its metadata. Text extraction checks field presence, not
typography, clipping, reading order, or semantic table alignment.
"""

from __future__ import annotations

import argparse
from datetime import datetime
from decimal import Decimal
import hashlib
import json
from pathlib import Path
import re
import shutil
import subprocess
import sys
import xml.etree.ElementTree as ET

import pypdf
from pypdf import PdfReader


NS = {
    "rsm": "urn:un:unece:uncefact:data:standard:CrossIndustryInvoice:100",
    "ram": "urn:un:unece:uncefact:data:standard:ReusableAggregateBusinessInformationEntity:100",
    "udt": "urn:un:unece:uncefact:data:standard:UnqualifiedDataType:100",
    "fx": "urn:factur-x:pdfa:CrossIndustryDocument:invoice:1p0#",
    "pdfaid": "http://www.aiim.org/pdfa/ns/id/",
    "pdfaExtension": "http://www.aiim.org/pdfa/ns/extension/",
    "pdfaSchema": "http://www.aiim.org/pdfa/ns/schema#",
    "pdfaProperty": "http://www.aiim.org/pdfa/ns/property#",
    "rdf": "http://www.w3.org/1999/02/22-rdf-syntax-ns#",
}
EXPECTED_FX = {
    "DocumentType": "INVOICE",
    "DocumentFileName": "factur-x.xml",
    "Version": "1.0",
    "ConformanceLevel": "EN 16931",
}


def normalized(value: str) -> str:
    return re.sub(r"\s+", " ", value).strip()


def name_tree_entries(node):
    node = node.get_object()
    names = node.get("/Names", [])
    for i in range(0, len(names), 2):
        yield str(names[i]), names[i + 1]
    for child in node.get("/Kids", []):
        yield from name_tree_entries(child)


def xmp_values(root, namespace: str, name: str) -> list[str]:
    tag = "{" + NS[namespace] + "}" + name
    return [e.text or "" for e in root.iter(tag)] + [
        e.attrib[tag] for e in root.iter() if tag in e.attrib
    ]


def number_forms(value: str, money: bool) -> set[str]:
    number = Decimal(value)
    places = [2] if money else range(0, max(4, -number.as_tuple().exponent) + 1)
    forms = set()
    for precision in places:
        # A rounded integer is not evidence that a fractional quantity appears.
        if number != number.quantize(Decimal(1).scaleb(-precision)):
            continue
        plain = f"{number:.{precision}f}"
        grouped = f"{number:,.{precision}f}"
        forms.update((plain, plain.replace(".", ","), grouped,
                      grouped.translate(str.maketrans(",.", ".,"))))
    return forms


def verify_sample(directory: Path, require_multipage: bool, verapdf: str | None,
                  expected_german_text=("München", "Lieferantenstraße", "Trennblätter"),
                  description_text: str | None = None) -> dict:
    report = {
        "sample": directory.name,
        "pypdfVersion": pypdf.__version__,
        "checks": [],
        "pdfaValidation": {"status": "unverified", "reason": "veraPDF has not run" if verapdf else "veraPDF was not supplied"},
        "limitations": [
            "PDF/A identification metadata is not evidence of PDF/A conformance.",
            "Extracted text proves field presence, not row alignment or visual legibility; inspect rendered pages.",
            "Container checks cover this probe's selected Factur-X metadata and attachment conventions, not certification.",
        ],
    }

    def check(name: str, passed: bool, details=None):
        entry = {"name": name, "passed": bool(passed)}
        if details is not None:
            entry["details"] = details
        report["checks"].append(entry)

    try:
        pdf_path = directory / "invoice.pdf"
        source_bytes = (directory / "factur-x.xml").read_bytes()
        report["pdfSha256"] = hashlib.sha256(pdf_path.read_bytes()).hexdigest()
        report["xmlSha256"] = hashlib.sha256(source_bytes).hexdigest()
        reader = PdfReader(pdf_path, strict=True)
        check("not-encrypted", not reader.is_encrypted)
        report["pageCount"] = len(reader.pages)
        check("page-count", len(reader.pages) > (1 if require_multipage else 0), len(reader.pages))

        catalog = reader.trailer["/Root"]
        entries = list(name_tree_entries(catalog["/Names"]["/EmbeddedFiles"]))
        invoice_entries = [(name, ref) for name, ref in entries if name == "factur-x.xml"]
        check("attachment-name-tree", len(invoice_entries) == 1, [name for name, _ in entries])
        if len(invoice_entries) != 1:
            raise ValueError("Expected exactly one factur-x.xml attachment in the name tree")
        _, file_ref = invoice_entries[0]
        file_spec = file_ref.get_object()
        associated_files = catalog.get("/AF", [])
        check("document-level-associated-file", any(ref == file_ref for ref in associated_files))
        check("file-name-F", file_spec.get("/F") == "factur-x.xml")
        check("file-name-UF", file_spec.get("/UF") == "factur-x.xml")
        check("associated-file-relationship", file_spec.get("/AFRelationship") == "/Alternative",
              str(file_spec.get("/AFRelationship")))
        stream = file_spec["/EF"]["/F"]
        check("embedded-xml-MIME", stream.get("/Subtype") == "/text/xml", str(stream.get("/Subtype")))
        embedded_bytes = stream.get_data()
        check("embedded-xml-exact-bytes", embedded_bytes == source_bytes,
              {"sourceSha256": report["xmlSha256"], "embeddedSha256": hashlib.sha256(embedded_bytes).hexdigest()})
        (directory / "extracted-factur-x.xml").write_bytes(embedded_bytes)
        if "/UF" in file_spec["/EF"]:
            check("unicode-embedded-stream-exact-bytes", file_spec["/EF"]["/UF"].get_data() == source_bytes)

        metadata_bytes = catalog["/Metadata"].get_data()
        (directory / "extracted-xmp.xml").write_bytes(metadata_bytes)
        xmp = ET.fromstring(metadata_bytes)
        for name, expected in EXPECTED_FX.items():
            values = xmp_values(xmp, "fx", name)
            check("xmp-" + name, bool(values) and all(v == expected for v in values), values)
        for name, expected in {"part": "3", "conformance": "B"}.items():
            values = xmp_values(xmp, "pdfaid", name)
            check("pdfa-identification-" + name, bool(values) and all(v == expected for v in values), values)
        schema_items = xmp.findall(".//pdfaExtension:schemas/rdf:Bag/rdf:li", NS)
        fx_schemas = [s for s in schema_items if s.findtext("pdfaSchema:namespaceURI", namespaces=NS) == NS["fx"]]
        check("xmp-extension-schema", len(fx_schemas) == 1)
        if len(fx_schemas) == 1:
            schema = fx_schemas[0]
            check("xmp-extension-prefix", schema.findtext("pdfaSchema:prefix", namespaces=NS) == "fx")
            declarations = {
                prop.findtext("pdfaProperty:name", namespaces=NS): prop
                for prop in schema.findall("pdfaSchema:property/rdf:Seq/rdf:li", NS)
            }
            for name in EXPECTED_FX:
                prop = declarations.get(name)
                check("xmp-extension-property-" + name, prop is not None
                      and prop.findtext("pdfaProperty:valueType", namespaces=NS) == "Text"
                      and prop.findtext("pdfaProperty:category", namespaces=NS) == "external"
                      and bool(prop.findtext("pdfaProperty:description", namespaces=NS)))

        pages = [page.extract_text() or "" for page in reader.pages]
        text = normalized("\n".join(pages))
        (directory / "extracted-text.txt").write_text("\n\f\n".join(pages), encoding="utf-8")
        xml = ET.fromstring(source_bytes)
        document = xml.find("rsm:ExchangedDocument", NS)
        transaction = xml.find("rsm:SupplyChainTradeTransaction", NS)
        if document is None or transaction is None:
            raise ValueError("Expected an EN16931 CII invoice")

        def visible(label: str, value: str | None):
            if value and normalized(value):
                check("visible-" + label, normalized(value) in text, normalized(value))

        def visible_description(label: str, value: str | None):
            if value and normalized(value):
                # Paragraphs can occupy different pages. Repeated headers,
                # footers and the other table cells then appear between them
                # in the extracted text. Every complete paragraph must still
                # occur, in its original order, without dropping any words.
                paragraphs = [normalized(p) for p in re.split(r"\n\s*\n", value) if normalized(p)]
                description_content = normalized(description_text) if description_text is not None else text
                position = 0
                found = True
                for paragraph in paragraphs:
                    start = description_content.find(paragraph, position)
                    if start < 0:
                        found = False
                        break
                    position = start + len(paragraph)
                check("visible-" + label, found, {"completeParagraphsInOrder": len(paragraphs)})

        def visible_number(label: str, value: str | None, money=False):
            if value is not None:
                forms = number_forms(value, money)
                found = any(re.search(r"(?<![\d.,])" + re.escape(v) + r"(?![\d.,])", text) for v in forms)
                check("visible-" + label, found, value)

        visible("invoice-number", document.findtext("ram:ID", namespaces=NS))
        issue_date = document.findtext("ram:IssueDateTime/udt:DateTimeString", namespaces=NS)
        if issue_date:
            date = datetime.strptime(issue_date, "%Y%m%d")
            check("visible-issue-date", any(v in text for v in (date.strftime("%d.%m.%Y"), date.strftime("%Y-%m-%d"))))
        for i, note in enumerate(document.findall("ram:IncludedNote/ram:Content", NS), 1):
            visible(f"note-{i}", note.text)
        agreement = transaction.find("ram:ApplicableHeaderTradeAgreement", NS)
        if agreement is not None:
            for role in ("Seller", "Buyer"):
                party = agreement.find(f"ram:{role}TradeParty", NS)
                if party is None:
                    continue
                for field in ("Name",):
                    visible(role.lower() + "-" + field, party.findtext("ram:" + field, namespaces=NS))
                for field in ("LineOne", "PostcodeCode", "CityName", "CountryID"):
                    visible(role.lower() + "-address-" + field,
                            party.findtext("ram:PostalTradeAddress/ram:" + field, namespaces=NS))
                for i, tax_id in enumerate(party.findall("ram:SpecifiedTaxRegistration/ram:ID", NS), 1):
                    visible(f"{role.lower()}-tax-id-{i}", tax_id.text)
        for i, line in enumerate(transaction.findall("ram:IncludedSupplyChainTradeLineItem", NS), 1):
            visible(f"line-{i}-Name", line.findtext("ram:SpecifiedTradeProduct/ram:Name", namespaces=NS))
            visible_description(f"line-{i}-Description", line.findtext("ram:SpecifiedTradeProduct/ram:Description", namespaces=NS))
            visible_number(f"line-{i}-quantity", line.findtext("ram:SpecifiedLineTradeDelivery/ram:BilledQuantity", namespaces=NS))
            visible_number(f"line-{i}-price", line.findtext("ram:SpecifiedLineTradeAgreement/ram:NetPriceProductTradePrice/ram:ChargeAmount", namespaces=NS))
            visible_number(f"line-{i}-total", line.findtext("ram:SpecifiedLineTradeSettlement/ram:SpecifiedTradeSettlementLineMonetarySummation/ram:LineTotalAmount", namespaces=NS), True)
            visible_number(f"line-{i}-VAT-rate", line.findtext("ram:SpecifiedLineTradeSettlement/ram:ApplicableTradeTax/ram:RateApplicablePercent", namespaces=NS))
        settlement = transaction.find("ram:ApplicableHeaderTradeSettlement", NS)
        if settlement is not None:
            visible("currency", settlement.findtext("ram:InvoiceCurrencyCode", namespaces=NS))
            visible("payment-terms", settlement.findtext("ram:SpecifiedTradePaymentTerms/ram:Description", namespaces=NS))
            for i, tax in enumerate(settlement.findall("ram:ApplicableTradeTax", NS), 1):
                for field in ("BasisAmount", "CalculatedAmount", "RateApplicablePercent"):
                    visible_number(f"VAT-{i}-{field}", tax.findtext("ram:" + field, namespaces=NS), field != "RateApplicablePercent")
            for total in settlement.findall("ram:SpecifiedTradeSettlementHeaderMonetarySummation/*", NS):
                visible_number("total-" + total.tag.split("}")[-1], total.text, True)
        check("german-text", all(value in text for value in expected_german_text))
        check("no-replacement-glyph", "\ufffd" not in text)

        if verapdf:
            executable = shutil.which(verapdf) or verapdf
            # Native Windows batch execution requires backslashes, not the
            # forward slashes accepted by Python's file APIs.
            command = [str(Path(executable).resolve()), "--format", "xml", "--flavour", "3b", str(pdf_path.resolve())]
            report["pdfaValidation"] = {"status": "error", "reason": "veraPDF did not produce a readable validation report"}
            result = subprocess.run(command, capture_output=True, timeout=180, check=False)
            (directory / "verapdf-report.xml").write_bytes(result.stdout)
            (directory / "verapdf-stderr.txt").write_bytes(result.stderr)
            validation = ET.fromstring(result.stdout)
            outcomes = [node for node in validation.iter() if node.tag.split("}")[-1] == "validationReport"]
            passed = result.returncode == 0 and len(outcomes) == 1 and all(
                node.get("isCompliant") == "true"
                and node.get("jobEndStatus") == "normal"
                and node.get("profileName") == "PDF/A-3b validation profile"
                and any(detail.tag.split("}")[-1] == "details"
                        and detail.get("failedRules") == "0"
                        and detail.get("failedChecks") == "0" for detail in node)
                for node in outcomes
            )
            report["pdfaValidation"] = {"status": "passed" if passed else "failed", "exitCode": result.returncode,
                                         "report": "verapdf-report.xml", "flavour": "3b"}
            check("verapdf-PDF-A-3b", passed)
    except Exception as error:
        check("verification-completed", False, f"{type(error).__name__}: {error}")
    report["passed"] = bool(report["checks"]) and all(c["passed"] for c in report["checks"])
    directory.mkdir(parents=True, exist_ok=True)
    (directory / "verification-report.json").write_text(json.dumps(report, indent=2, ensure_ascii=False) + "\n", encoding="utf-8")
    return report


def main() -> int:
    parser = argparse.ArgumentParser(description=__doc__)
    parser.add_argument("output", nargs="?", type=Path, default=Path("artifacts/invoice-questpdf"))
    parser.add_argument("--verapdf", help="Path to the veraPDF CLI; omitted checks remain unverified")
    args = parser.parse_args()
    results = [verify_sample(args.output / sample, sample == "layout-stress", args.verapdf)
               for sample in ("official", "layout-stress")]
    for report in results:
        failed = [check["name"] for check in report["checks"] if not check["passed"]]
        print(f"{report['sample']}: {'PASS' if report['passed'] else 'FAIL'}; "
              f"PDF/A: {report['pdfaValidation']['status']}; "
              f"report: {args.output / report['sample'] / 'verification-report.json'}")
        for name in failed:
            print(f"  FAIL: {name}")
    return 0 if all(report["passed"] for report in results) else 1


if __name__ == "__main__":
    sys.exit(main())
