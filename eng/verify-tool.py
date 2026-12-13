#!/usr/bin/env python3
"""Pack and verify the invoice tool locally; never publishes or installs globally."""
import argparse
import hashlib
import json
import os
from pathlib import Path
import shutil
import subprocess
import sys
import tempfile
import uuid
import xml.etree.ElementTree as ET
import zipfile

ROOT = Path(__file__).resolve().parents[1]
PROJECT = ROOT / "src/pax.XRechnung.Mcp/pax.XRechnung.Mcp.csproj"
CORE_PROJECT = ROOT / "src/pax.XRechnung.NET/pax.XRechnung.NET.csproj"
PACKAGE = "pax.XRechnung.Mcp"
COMMAND = "pax-invoice-mcp"
DOTNET = shutil.which("dotnet")


def require(condition, message):
    if not condition:
        raise RuntimeError(message)


def run(command, log, *, cwd=ROOT, env=None):
    print("Running " + log.name, flush=True)
    with log.open("w", encoding="utf-8") as output:
        result = subprocess.run([str(x) for x in command], cwd=cwd, env=env,
                                stdout=output, stderr=subprocess.STDOUT, timeout=1200)
    if result.returncode:
        raise RuntimeError(f"Command failed ({result.returncode}): {command}\n{log.read_text(encoding='utf-8', errors='replace')[-12000:]}")


def dependency_notices(destination):
    assets = json.loads((PROJECT.parent / "obj/project.assets.json").read_text(encoding="utf-8-sig"))
    records = []
    for key, library in sorted(assets["libraries"].items()):
        if library["type"] != "package":
            continue
        package_root = next((Path(folder) / library["path"] for folder in assets["packageFolders"]
                             if (Path(folder) / library["path"]).is_dir()), None)
        require(package_root is not None, f"Missing restored package {key}")
        nuspec = ET.parse(next(package_root.glob("*.nuspec"))).getroot()
        metadata = nuspec.find("{*}metadata")
        license_node = metadata.find("{*}license")
        record = {"package": key, "sha512": library.get("sha512"),
                  "licenseType": license_node.get("type") if license_node is not None else None,
                  "license": license_node.text if license_node is not None else None,
                  "licenseUrl": metadata.findtext("{*}licenseUrl"), "files": []}
        for entry in library["files"]:
            name = Path(entry).name.lower()
            if name.startswith(("license", "notice", "copying", "copyright")) or (
                    record["licenseType"] == "file" and entry == record["license"]):
                source = package_root / entry
                target = destination / key / (hashlib.sha256(entry.encode()).hexdigest()[:8] + "-" + Path(entry).name)
                require(target.resolve().is_relative_to(destination.resolve()), "Invalid notice path")
                if source.is_file():
                    target.parent.mkdir(parents=True, exist_ok=True)
                    shutil.copyfile(source, target)
                    record["files"].append(target.relative_to(destination).as_posix())
        records.append(record)
    destination.mkdir(parents=True, exist_ok=True)
    (destination / "dependency-licenses.json").write_text(json.dumps(records, indent=2) + "\n", encoding="utf-8")


def inspect_package(path, version, commit):
    with zipfile.ZipFile(path) as archive:
        names = set(archive.namelist())
        metadata = ET.fromstring(archive.read(f"{PACKAGE}.nuspec")).find("{*}metadata")
        require(metadata.findtext("{*}id") == PACKAGE, "Wrong package ID")
        require(metadata.findtext("{*}version") == version, "Wrong package version")
        license_node = metadata.find("{*}license")
        require(license_node.get("type") == "expression" and license_node.text == "MIT", "Wrong license")
        require(metadata.find("{*}repository").get("commit") == commit, "Missing source commit")
        require(metadata.find("{*}packageTypes/{*}packageType").get("name") == "DotnetTool", "Not a tool package")
        prefix = "tools/net10.0/any/"
        required = {"notices/miPDFlib/LICENSE", "notices/miPDFlib/NOTICE", "README.md", "LICENSE", "THIRD-PARTY-NOTICES.md", "notices/dependencies/dependency-licenses.json",
                    prefix + "DotnetToolSettings.xml", prefix + "pax.XRechnung.Mcp.runtimeconfig.json"}
        required.update(prefix + name + ".dll" for name in
                        (PACKAGE, "pax.XRechnung.NET", "pax.XRechnung.CII", "pax.XRechnung.Pdf", "MiPdf", "SaxonCS-HE"))
        require(required <= names, f"Missing package entries: {required - names}")
        core_version = ET.parse(CORE_PROJECT).findtext("PropertyGroup/Version")
        dependencies = json.loads(archive.read(prefix + PACKAGE + ".deps.json"))
        require(f"pax.XRechnung.NET/{core_version}" in dependencies["libraries"],
                f"Expected bundled pax.XRechnung.NET {core_version} in the tool dependency manifest")
        settings = ET.fromstring(archive.read(prefix + "DotnetToolSettings.xml"))
        require(settings.find("Commands/Command").get("Name") == COMMAND, "Wrong tool command")
        runtime = json.loads(archive.read(prefix + "pax.XRechnung.Mcp.runtimeconfig.json"))["runtimeOptions"]
        require(runtime["framework"]["name"] == "Microsoft.NETCore.App" and
                runtime["framework"]["version"].startswith("10."), "Expected framework-dependent .NET 10")
        require("miPDFlib/1.9.0" in dependencies["libraries"], "Missing miPDFlib dependency")
        require(not any("questpdf" in n.lower() for n in names | dependencies["libraries"].keys()),
                "Unexpected QuestPDF dependency or asset")
        require(archive.read("notices/Lato/OFL.txt") == (ROOT / "src/pax.XRechnung.Pdf/Fonts/OFL.txt").read_bytes(),
                "Missing or incorrect Lato license")
        require(any(n.lower().startswith("notices/dependencies/mipdflib/") and n.endswith("-NOTICE")
                    and archive.read(n) == archive.read("notices/miPDFlib/NOTICE") for n in names),
                "Bundled miPDFlib notice differs from the restored package")
        require(archive.read("LICENSE") == (ROOT / "LICENSE").read_bytes(), "License file changed")
        require(any(n.startswith("notices/XRechnung-") for n in names) and
                any(n.startswith("notices/Zugferd-") for n in names), "Missing validation notices")
        require(not any("/obj/" in n or n.endswith(".cs") for n in names), "Unexpected source/build entries")


def main():
    parser = argparse.ArgumentParser(description=__doc__)
    parser.add_argument("--output", type=Path, help="New directory beneath artifacts/; default is unique")
    args = parser.parse_args()
    output = (args.output or ROOT / "artifacts" / ("tool-" + uuid.uuid4().hex[:12])).resolve()
    require(output.is_relative_to((ROOT / "artifacts").resolve()), "Output must be beneath artifacts/")
    require(not output.exists(), "Choose a new output directory to retain earlier evidence")
    output.mkdir(parents=True)
    print(f"Evidence: {output}", flush=True)
    version = ET.parse(PROJECT).findtext("PropertyGroup/Version")
    commit = subprocess.check_output(["git", "rev-parse", "HEAD"], cwd=ROOT, text=True).strip()
    dirty = bool(subprocess.check_output(["git", "status", "--porcelain"], cwd=ROOT, text=True).strip())
    env = dict(os.environ, DOTNET_CLI_TELEMETRY_OPTOUT="1", DOTNET_NOLOGO="1",
               DOTNET_SKIP_FIRST_TIME_EXPERIENCE="1", PYTHONUTF8="1")
    run([DOTNET, "test", ROOT / "pax.XRechnung.NET.sln", "-c", "Release", "--verbosity", "minimal"], output / "tests.log", env=env)
    notices = output / "notices"
    dependency_notices(notices)
    feed = output / "feed"
    run([DOTNET, "pack", PROJECT, "-c", "Release", "--no-restore", "-o", feed,
         f"-p:RepositoryCommit={commit}", f"-p:ToolNoticesDirectory={notices.as_posix()}"], output / "pack.log", env=env)
    package = feed / f"{PACKAGE}.{version}.nupkg"
    inspect_package(package, version, commit)
    reference = output / "reference"
    run([DOTNET, "run", "--project", ROOT / "tools/Invoice.GenerationProbe", "-c", "Release", "--", reference],
        output / "reference.log", env=env)
    config = output / "NuGet.Config"
    config_root = ET.Element("configuration")
    sources = ET.SubElement(config_root, "packageSources")
    ET.SubElement(sources, "clear")
    ET.SubElement(sources, "add", key="local-only", value=str(feed))
    ET.ElementTree(config_root).write(config, encoding="utf-8", xml_declaration=True)
    probe = ROOT / "tools/Invoice.McpProbe/probe.py"
    with tempfile.TemporaryDirectory(prefix="invoice-tool-cwd-") as outside:
        tool_env = dict(env, NUGET_PACKAGES=str(output / "install-cache"), DOTNET_CLI_HOME=str(output / "install-home"))
        installed = output / "installed"
        run([DOTNET, "tool", "install", PACKAGE, "--version", version, "--tool-path", installed,
             "--configfile", config], output / "install.log", cwd=outside, env=tool_env)
        command = [str(installed / (COMMAND + (".exe" if os.name == "nt" else "")))]
        for argument, expected_code, expected_text in (("--help", 0, COMMAND), ("--version", 0, version),
                                                       ("--invalid-option", 2, "Invalid or incomplete option")):
            result = subprocess.run([*command, argument], cwd=outside, env=tool_env,
                                    capture_output=True, text=True, timeout=30)
            require(result.returncode == expected_code and result.stdout == "" and expected_text in result.stderr,
                    f"CLI check {argument} failed: {result}")
        run([sys.executable, probe, "--command-json", json.dumps(command), "--reference", reference,
             "--expected-version", version, "--output", output / "installed-probe"],
            output / "installed-probe.log", cwd=outside, env=tool_env)
        # Windows dnx.cmd forwards to the SDK's dnx alias. Invoke that alias directly
        # to avoid cmd.exe quoting of user-controlled paths and retain stdin/stdout.
        dnx = [DOTNET, "dnx"] if os.name == "nt" else [shutil.which("dnx") or "dnx"]
        dnx_env = dict(env, NUGET_PACKAGES=str(output / "dnx-cache"), DOTNET_CLI_HOME=str(output / "dnx-home"))
        launcher = [*dnx, f"{PACKAGE}@{version}", "--configfile", str(config), "--verbosity", "quiet"]
        help_result = subprocess.run([*dnx, "--help"], capture_output=True, text=True, env=dnx_env, timeout=30)
        require(help_result.returncode == 0, help_result.stderr)
        if "--yes" in help_result.stdout:
            launcher.append("--yes")
        launcher.append("--")
        for temperature in ("cold", "warm"):
            run([sys.executable, probe, "--command-json", json.dumps(launcher), "--reference", reference,
                 "--expected-version", version, "--output", output / f"dnx-{temperature}"],
                output / f"dnx-{temperature}.log", cwd=outside, env=dnx_env)
    report = {"passed": True, "package": str(package), "version": version, "commit": commit,
              "workingTreeDirty": dirty, "sha256": hashlib.sha256(package.read_bytes()).hexdigest(),
              "checks": ["Release solution tests", "package contents and notices", "CLI arguments and stderr",
                         "installed MCP probe", "dnx cold cache MCP probe", "dnx warm cache MCP probe"]}
    (output / "verification.json").write_text(json.dumps(report, indent=2) + "\n", encoding="utf-8")
    print(json.dumps(report, indent=2), flush=True)


if __name__ == "__main__":
    main()
