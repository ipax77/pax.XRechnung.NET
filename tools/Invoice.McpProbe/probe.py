#!/usr/bin/env python3
"""Exercise the local stdio host using newline-delimited MCP JSON-RPC.

Uses only Python's standard library. The test project separately exercises the
official C# MCP client. Supply artifacts from Invoice.GenerationProbe as the
independent direct-service reference, and a fresh output directory.
"""

from __future__ import annotations

import argparse
import base64
import copy
from decimal import Decimal
import hashlib
import json
from pathlib import Path
import queue
import subprocess
import threading
import time


def camel_keys(value):
    if isinstance(value, dict):
        return {key[0].lower() + key[1:]: camel_keys(item) for key, item in value.items()}
    if isinstance(value, list):
        return [camel_keys(item) for item in value]
    return value


def encode_json(value):
    # Keep decimal precision and scale from the direct-service fixture. Passing
    # invoice money through Python floats can change the serialized XML values.
    if isinstance(value, Decimal):
        return str(value)
    if isinstance(value, dict):
        return "{" + ",".join(json.dumps(key) + ":" + encode_json(item) for key, item in value.items()) + "}"
    if isinstance(value, list):
        return "[" + ",".join(encode_json(item) for item in value) + "]"
    return json.dumps(value, ensure_ascii=False, allow_nan=False)


class StdioClient:
    def __init__(self, command: list[str], output: Path):
        self.stderr = (output / "host-stderr.txt").open("w", encoding="utf-8")
        self.process = subprocess.Popen(
            [*command, "--output-directory", str((output / "host-files").resolve()),
             "--questpdf-license", "Community"],
            stdin=subprocess.PIPE, stdout=subprocess.PIPE, stderr=self.stderr,
            text=True, encoding="utf-8", bufsize=1,
        )
        self.messages = queue.Queue()
        self.next_id = 0
        self.transcript = []

        def pump():
            try:
                for line in self.process.stdout:
                    self.messages.put(json.loads(line))
            except Exception as error:
                self.messages.put(error)
            finally:
                self.messages.put(EOFError("Host stdout closed"))

        threading.Thread(target=pump, daemon=True).start()

    def send(self, method, params, notification=False):
        message = {"jsonrpc": "2.0", "method": method, "params": params}
        if not notification:
            self.next_id += 1
            message["id"] = self.next_id
        self.process.stdin.write(encode_json(message) + "\n")
        self.process.stdin.flush()
        if notification:
            return None
        deadline = time.monotonic() + 90
        while time.monotonic() < deadline:
            response = self.messages.get(timeout=max(0.01, deadline - time.monotonic()))
            if isinstance(response, Exception):
                raise response
            if response.get("id") == message["id"]:
                if "error" in response:
                    raise RuntimeError(f"{method}: {response['error']}")
                result = response["result"]
                self.transcript.append({"method": method, "tool": params.get("name"),
                                        "isError": result.get("isError", False)})
                return result
            if "method" in response and "id" in response:
                raise RuntimeError(f"Unexpected server request: {response['method']}")
        raise TimeoutError(method)

    def close(self):
        self.process.stdin.close()
        try:
            self.process.wait(timeout=15)
        except subprocess.TimeoutExpired:
            self.process.kill()
            self.process.wait()
            raise RuntimeError("Host did not stop after stdin EOF")
        finally:
            self.stderr.close()
        if self.process.returncode != 0:
            raise RuntimeError(f"Host exit code {self.process.returncode}")


def payload(result):
    if "structuredContent" in result:
        return result["structuredContent"]
    return json.loads(next(item["text"] for item in result["content"] if item["type"] == "text"))


def main():
    parser = argparse.ArgumentParser(description=__doc__)
    launch = parser.add_mutually_exclusive_group()
    launch.add_argument("--host", type=Path, default=Path("src/pax.XRechnung.Mcp/bin/Debug/net10.0/pax.XRechnung.Mcp.dll"))
    launch.add_argument("--command-json", type=json.loads,
                        help='Executable and prefix arguments as a JSON array; overrides --host')
    parser.add_argument("--expected-version", help="Require this MCP server package version")
    parser.add_argument("--reference", type=Path, required=True)
    parser.add_argument("--output", type=Path, default=Path("artifacts/invoice-mcp"))
    args = parser.parse_args()
    if args.output.exists() and any(args.output.iterdir()):
        parser.error("Output directory must be absent or empty")
    args.output.mkdir(parents=True, exist_ok=True)
    command = args.command_json
    if command is not None and (not isinstance(command, list) or not command or
                                any(not isinstance(item, str) or not item for item in command)):
        parser.error("--command-json must be a nonempty array of nonempty strings")
    if command is None:
        host = args.host.resolve()
        command = ["dotnet", str(host)] if host.suffix.lower() == ".dll" else [str(host)]
    client = StdioClient(command, args.output)
    report = {"samples": [], "checks": []}
    try:
        initialized = client.send("initialize", {"protocolVersion": "2025-11-25", "capabilities": {},
                                                   "clientInfo": {"name": "invoice-stdio-probe", "version": "1.0"}})
        report["server"] = initialized["serverInfo"]
        if args.expected_version:
            assert report["server"]["version"] == args.expected_version, report["server"]
        report["protocolVersion"] = initialized["protocolVersion"]
        client.send("notifications/initialized", {}, notification=True)
        tools = client.send("tools/list", {})["tools"]
        assert {tool["name"] for tool in tools} == {"generate_invoice", "validate_invoice"}
        (args.output / "discovered-tools.json").write_text(json.dumps(tools, indent=2), encoding="utf-8")
        report["checks"].append("discovered the two requested tools")

        for sample in ("mixed-vat", "line-charge", "layout-stress"):
            reference = args.reference / sample
            invoice = camel_keys(json.loads((reference / "input.json").read_text(encoding="utf-8-sig"), parse_float=Decimal))
            if sample == "mixed-vat":
                incomplete = copy.deepcopy(invoice)
                incomplete["number"] = ""
                failed = client.send("tools/call", {"name": "generate_invoice", "arguments": {"invoice": incomplete}})
                assert failed.get("isError") is True
                failure = payload(failed)
                assert any(finding["code"] == "INV-REQUIRED" and finding["path"] == "Number"
                           for finding in failure["inputDiagnostics"])
                assert not failure.get("artifacts")
                (args.output / "failed-invoice-response.json").write_text(json.dumps(failure, indent=2), encoding="utf-8")
                report["checks"].append("handled missing-number diagnostic and retried with complete input")

            generated = client.send("tools/call", {"name": "generate_invoice", "arguments": {"invoice": invoice}})
            assert not generated.get("isError"), payload(generated)
            data = payload(generated)
            directory = args.output / sample
            directory.mkdir()
            (directory / "generate-response.json").write_text(json.dumps(data, indent=2), encoding="utf-8")
            (directory / "input.json").write_bytes((reference / "input.json").read_bytes())
            expected_snapshot = camel_keys(json.loads((reference / "snapshot.json").read_text(encoding="utf-8-sig")))
            assert data["totals"] == expected_snapshot["totals"]
            assert data["vatBreakdown"] == expected_snapshot["vatBreakdown"]
            assert {item["name"] for item in data["artifacts"]} == {
                "invoice.ubl.xml", "factur-x.xml", "invoice.pdf", "snapshot.json", "validation-report.json"}
            assert len(data["artifacts"]) == 5
            retrieved = []
            for artifact in data["artifacts"]:
                assert Path(artifact["name"]).name == artifact["name"]
                result = client.send("resources/read", {"uri": artifact["uri"]})
                contents = result["contents"]
                assert len(contents) == 1 and contents[0]["uri"] == artifact["uri"]
                content = contents[0]
                raw = base64.b64decode(content["blob"], validate=True) if "blob" in content else content["text"].encode("utf-8")
                assert hashlib.sha256(raw).hexdigest() == artifact["sha256"]
                assert len(raw) == artifact["sizeBytes"]
                assert raw == Path(artifact["localPath"]).read_bytes()
                (directory / artifact["name"]).write_bytes(raw)
                if artifact["name"] in ("invoice.ubl.xml", "factur-x.xml"):
                    assert raw == (reference / artifact["name"]).read_bytes()
                    validated = client.send("tools/call", {"name": "validate_invoice", "arguments": {"xml": raw.decode("utf-8")}})
                    assert not validated.get("isError") and payload(validated)["isValid"]
                retrieved.append({"name": artifact["name"], "sha256": artifact["sha256"], "sizeBytes": len(raw)})
            report["samples"].append({"sample": sample, "totalsEqualDirectService": True,
                                       "xmlBytesEqualDirectService": True, "retrieved": retrieved})

        malformed = client.send("tools/call", {"name": "validate_invoice", "arguments": {"xml": "<Invoice>"}})
        assert malformed.get("isError") and not payload(malformed)["isValid"]
        report["checks"].append("malformed XML produces a structured tool error")
        resources = client.send("resources/list", {})["resources"]
        assert len(resources) == sum(len(sample["retrieved"]) for sample in report["samples"])
        report["checks"].append("all generated artifacts discoverable and retrieved through MCP resources")
        report["success"] = True
    finally:
        client.close()
        report["hostStoppedOnEof"] = True
        report["transcript"] = client.transcript
        (args.output / "probe-report.json").write_text(json.dumps(report, indent=2), encoding="utf-8")
    print(f"PASS: {len(report['samples'])} invoices generated, validated and retrieved over stdio; clean EOF shutdown.")


if __name__ == "__main__":
    main()
