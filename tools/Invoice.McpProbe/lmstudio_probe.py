#!/usr/bin/env python3
"""Run a local LM Studio model against the actual invoice stdio MCP tools.

This client bridges LM Studio function calls to MCP; it does not register a
server in LM Studio's chat UI. Uses only Python's standard library.
"""

import argparse
import base64
from decimal import Decimal
import hashlib
import json
from pathlib import Path
import time
import urllib.error
import urllib.request

from probe import StdioClient, encode_json, payload


def write_json(path, value):
    path.write_text(encode_json(value) + "\n", encoding="utf-8")


def differences(expected, actual, path="invoice"):
    if isinstance(expected, dict) and isinstance(actual, dict):
        return [finding for key in sorted(expected.keys() | actual.keys())
                for finding in differences(expected.get(key), actual.get(key), path + "." + key)]
    if isinstance(expected, list) and isinstance(actual, list) and len(expected) == len(actual):
        return [finding for index, (left, right) in enumerate(zip(expected, actual))
                for finding in differences(left, right, f"{path}[{index}]")]
    return [] if expected == actual else [{"path": path, "expected": expected, "actual": actual}]


def main():
    parser = argparse.ArgumentParser(description=__doc__)
    parser.add_argument("--model", default="google/gemma-4-e4b")
    parser.add_argument("--port", type=int, default=1234)
    parser.add_argument("--host", type=Path, default=Path("src/pax.XRechnung.Mcp/bin/Debug/net10.0/pax.XRechnung.Mcp.dll"))
    parser.add_argument("--prompt", type=Path, default=Path(__file__).with_name("lmstudio-sample-prompt.txt"))
    parser.add_argument("--structured", action="store_true", help="Supply the complete JSON fixture instead of prose mapping")
    parser.add_argument("--expected", type=Path, default=Path(__file__).with_name("example-invoice.json"), help="Expected business inputs for semantic verification")
    parser.add_argument("--output", type=Path, required=True)
    args = parser.parse_args()
    if args.output.exists() and any(args.output.iterdir()):
        parser.error("Output directory must be absent or empty")
    args.output.mkdir(parents=True, exist_ok=True)
    prompt = args.prompt.read_text(encoding="utf-8-sig")
    expected = json.loads(args.expected.read_text(encoding="utf-8-sig"), parse_float=Decimal)
    expected["payment"]["iban"] = "".join(expected["payment"]["iban"].split()).upper()
    if args.structured:
        fixture = args.expected.read_text(encoding="utf-8-sig")
        prompt = "Call generate_invoice using the following exact JSON object as the invoice argument. Preserve every field, Unicode character, decimal number, and adjustment. Do not invent fields or compute totals. After success, report the payable amount and actual returned artifact paths. Distinguish XML validation from the unverified PDF/A status.\n\n" + fixture
    (args.output / "prompt.txt").write_text(prompt, encoding="utf-8")
    client = StdioClient(args.host, args.output)
    report = {"model": args.model, "inputMode": "structured" if args.structured else "prose", "endpoint": f"http://127.0.0.1:{args.port}/v1/chat/completions",
              "toolCalls": [], "generations": [], "success": False, "client": "LM Studio API to stdio MCP bridge"}
    messages = [
        {"role": "system", "content": "You are testing local invoice generation. Use the supplied tools to perform the user's request. Map every supplied business field accurately. Never invent business facts, calculated totals, artifact paths, or validation results. Tool errors are actionable: correct mapping mistakes using the user's facts and retry. After a successful generation, report its result without generating the invoice again."},
        {"role": "user", "content": prompt}
    ]
    try:
        initialized = client.send("initialize", {"protocolVersion": "2025-11-25", "capabilities": {},
                                                  "clientInfo": {"name": "lmstudio-invoice-probe", "version": "1.0"}})
        report["server"] = initialized["serverInfo"]
        client.send("notifications/initialized", {}, notification=True)
        discovered = client.send("tools/list", {})["tools"]
        write_json(args.output / "discovered-tools.json", discovered)
        functions = [{"type": "function", "function": {"name": tool["name"],
                      "description": tool["description"], "parameters": tool["inputSchema"]}} for tool in discovered]
        generated = None
        for turn in range(1, 5):
            request_data = {"model": args.model, "messages": messages, "tools": functions,
                            "tool_choice": "auto", "temperature": 0, "max_tokens": 4096, "stream": False}
            write_json(args.output / f"request-{turn}.json", request_data)
            print(f"Requesting model turn {turn}...", flush=True)
            request = urllib.request.Request(report["endpoint"], data=json.dumps(request_data, ensure_ascii=True).encode("utf-8"),
                                             headers={"Content-Type": "application/json; charset=utf-8"})
            started = time.monotonic()
            try:
                with urllib.request.urlopen(request, timeout=300) as response:
                    result = json.loads(response.read())
            except urllib.error.HTTPError as error:
                (args.output / f"http-error-{turn}.txt").write_bytes(error.read())
                raise
            write_json(args.output / f"response-{turn}.json", result)
            choice = result["choices"][0]
            message = choice["message"]
            calls = message.get("tool_calls") or []
            print(f"Model turn {turn}: {time.monotonic() - started:.1f}s; {len(calls)} tool call(s); finish={choice['finish_reason']}", flush=True)
            history = {"role": "assistant", "content": message.get("content")}
            if calls:
                history["tool_calls"] = calls
            messages.append(history)
            if not calls:
                (args.output / "model-summary.txt").write_text(message.get("content") or "", encoding="utf-8")
                if generated is None:
                    raise RuntimeError("The model ended without a successful generate_invoice tool call; inspect its response.")
                report["success"] = True
                break
            feedback = []
            for index, call in enumerate(calls, 1):
                name = call["function"]["name"]
                if name not in {tool["name"] for tool in discovered}:
                    raise RuntimeError(f"Model requested an unknown tool: {name}")
                arguments = json.loads(call["function"]["arguments"], parse_float=Decimal)
                tool_result = client.send("tools/call", {"name": name, "arguments": arguments})
                data = payload(tool_result)
                write_json(args.output / f"tool-result-{turn}-{index}.json", data)
                report["toolCalls"].append({"name": name, "isError": tool_result.get("isError", False)})
                print(f"Executed {name}: isError={tool_result.get('isError', False)}", flush=True)
                messages.append({"role": "tool", "tool_call_id": call["id"], "content": encode_json(data)})
                if name == "generate_invoice" and not tool_result.get("isError"):
                    sample = args.output / f"generation-{turn}-{index}"
                    sample.mkdir()
                    write_json(sample / "input.json", arguments["invoice"])
                    write_json(sample / "generate-response.json", data)
                    artifact_names = [artifact["name"] for artifact in data["artifacts"]]
                    expected_names = {"invoice.pdf", "invoice.ubl.xml", "factur-x.xml", "snapshot.json", "validation-report.json"}
                    assert len(artifact_names) == 5 and set(artifact_names) == expected_names
                    for artifact in data["artifacts"]:
                        content = client.send("resources/read", {"uri": artifact["uri"]})["contents"][0]
                        raw = base64.b64decode(content["blob"], validate=True) if "blob" in content else content["text"].encode("utf-8")
                        assert len(raw) == artifact["sizeBytes"]
                        assert hashlib.sha256(raw).hexdigest() == artifact["sha256"]
                        assert raw == Path(artifact["localPath"]).read_bytes()
                        (sample / artifact["name"]).write_bytes(raw)
                        if artifact["name"].endswith(".xml"):
                            validation = client.send("tools/call", {"name": "validate_invoice", "arguments": {"xml": raw.decode("utf-8")}})
                            assert not validation.get("isError") and payload(validation)["isValid"]
                    report["generationDirectory"] = str(sample.resolve())
                    report["totals"] = data["totals"]
                    report["vatBreakdown"] = data["vatBreakdown"]
                    report["artifactsRetrievedAndXmlValidated"] = True
                    snapshot = json.loads((sample / "snapshot.json").read_text(encoding="utf-8"), parse_float=Decimal)
                    mismatches = differences(expected, snapshot["details"])
                    report["generations"].append({"directory": str(sample.resolve()), "matchesExpectedInput": not mismatches,
                                                   "differences": mismatches})
                    if mismatches:
                        generated = None
                        print(f"Sample verification: {len(mismatches)} business-field mismatch(es); requesting correction.", flush=True)
                        feedback.append({"role": "user", "content": "The XML is valid, but independent sample verification found these differences from the invoice you were asked to generate: " + encode_json(mismatches) + ". Correct these fields using the expected values, preserve all other original business inputs, and call generate_invoice again. Report only the corrected generation."})
                    else:
                        generated = data
                        report["businessInputsMatchFixture"] = True
            messages.extend(feedback)
        if not report["success"]:
            raise RuntimeError("Model tool loop did not finish within four turns")
    finally:
        client.close()
        report["hostStoppedOnEof"] = True
        write_json(args.output / "run-report.json", report)
    print(f"PASS: model used the invoice tool; payable={report['totals']['payableAmount']}; artifacts={report['generationDirectory']}")


if __name__ == "__main__":
    main()
