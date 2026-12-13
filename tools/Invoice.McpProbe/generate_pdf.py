"""Generate a PDF with the installed pax-invoice-mcp tool and print its path."""

import argparse
from contextlib import closing
from decimal import Decimal
import json
import os
from pathlib import Path

from probe import StdioClient, payload


def main():
    parser = argparse.ArgumentParser(description=__doc__)
    parser.add_argument("invoice", type=Path, nargs="?", default=Path(__file__).with_name("example-invoice.json"))
    args = parser.parse_args()
    invoice = json.loads(args.invoice.read_text(encoding="utf-8-sig"), parse_float=Decimal)

    root = Path(__file__).resolve().parents[2]
    host = root / "artifacts/invoice-tools" / ("pax-invoice-mcp.exe" if os.name == "nt" else "pax-invoice-mcp")
    if host.is_file():
        command = [str(host)]
    elif (root / "dotnet-tools.json").is_file():
        command = ["dotnet", "tool", "run", "pax-invoice-mcp", "--"]
    else:
        parser.error("Install pax.XRechnung.Mcp using the command in the root README first.")

    output = root / "artifacts/invoices"
    output.mkdir(parents=True, exist_ok=True)
    with closing(StdioClient(command, output)) as client:
        client.send("initialize", {"protocolVersion": "2025-11-25", "capabilities": {},
                                   "clientInfo": {"name": "invoice-pdf-example", "version": "1.0"}})
        client.send("notifications/initialized", {}, notification=True)
        result = client.send("tools/call", {"name": "generate_invoice", "arguments": {"invoice": invoice}})
        data = payload(result)
        if result.get("isError") or not data.get("success"):
            raise SystemExit(json.dumps(data, indent=2, ensure_ascii=False))
        pdf = next(item for item in data["artifacts"] if item["name"] == "invoice.pdf")
        print(pdf["localPath"])


if __name__ == "__main__":
    main()
