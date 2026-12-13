# Browser acceptance probe

## Semantic invoice run on 2026-12-12

The Release-trimmed probe passed all 27 cases twice in Chromium with
networking disabled and zero requests during validation. The two added cases
read, export and re-read XRechnung 3.0.2 UBL and ZUGFeRD 2.6 EN16931 CII,
then compare the resulting snapshots. The first run took 17,388 ms and
the second took 1,767 ms on the test machine.

## Combined 0.5.0 run on 2026-12-12

The Release-trimmed probe passed all 25 cases in a fresh Chromium context,
including XRechnung UBL to CII and back, the KoSIT CII fixture and missing
routing reference, Basic, Extended with advances and Comfort without a
payment instruction. Networking was disabled before the first validation.
Both runs made zero requests and produced identical findings. The cold run
took 31,253 ms and the second 3,469 ms on this machine. A clean publish had
53,581,346 raw framework bytes and 13,659,002 Brotli bytes. The probe uses
Blazor WebAssembly 10.0.16.

Run from the repository root with Node and Playwright installed. Use a fresh
output folder to avoid counting older fingerprinted files. The script starts
a loopback-only server and closes it after the checks. The first argument
may be the absolute path to the Playwright package directory from a .NET
Playwright installation.

```powershell
dotnet publish tools/Validator.WasmProbe -c Release -o artifacts/wasm-probe
node tools/Validator.WasmProbe/offline.cjs playwright artifacts/wasm-probe/wwwroot
```

The 0.5.0 probe also reads the official CII example, serializes it, then validates and reads the generated CII again. The `ciiRoundTrip` case checks both VAT groups, the EUR 529.87 balance and the absence of payment instructions.

## Official ZUGFeRD acceptance, 2026-10-10

The probe additionally uses the unchanged FeRD `EN16931_Einfach.xml` example
and `ZugferdXmlValidator.Validate` with the official ZUGFeRD 2.3.3 / Factur-X
1.07.3 resources. See the library's
[resource provenance](../../src/pax.XRechnung.NET/Resources/Zugferd/2.3.3/PROVENANCE.md).

Ten CII cases cover valid/repeated invoices, bad payable totals (`BR-CO-16`),
invalid currency (embedded code-list lookup), missing seller name (`BR-06`),
schema-invalid XML, warning-only XML, unsupported profiles, malformed XML, and DTDs.

Release-trimmed .NET 10.0.400, Chromium: all twenty UBL/CII cases passed in an
isolated browser context with networking disabled **before the first validation**.
Cold and repeated offline runs produced identical findings and **zero requests**.
The UBL first call took 4,557 ms; the CII first call took 1,745 ms after the UBL
engine had warmed. CII repeat took 68 ms; subsequent full-validation cases took
60-62 ms. On the second run, CII valid/repeat took 57/56 ms. These are probe
measurements on this machine, not latency guarantees for BeInX.

Published framework assets total 53,454,457 raw bytes (excluding .br/.gz files)
and 13,765,842 Brotli bytes, including culture resources. The earlier UBL-only
probe recorded 13,408,722 Brotli bytes; the measured increase is 357,120 bytes.
Compilation still runs on the calling browser thread.

This small .NET 10 Blazor WebAssembly app calls the actual library API with valid,
repeated, incorrect-total, missing-reference, invalid-currency, warning-only,
schema-invalid, malformed, unsupported, and DTD-containing inputs. It embeds a
public fixture; invoices and rules are not fetched at runtime.

From the repository root, publish and serve the resulting static files:

```powershell
dotnet publish tools/Validator.WasmProbe -c Release -o artifacts/wasm-probe
python -m http.server 5190 --directory artifacts/wasm-probe/wwwroot
```

Open http://localhost:5190 and click **Run validation**. The JSON must contain
`passed: true`; every case reports its elapsed time and structured findings.
After the app loads, disable networking in browser developer tools and run it
again. All cases must still pass with the same findings. Disabling networking
after load verifies local validation, not installation or offline page reload.

The app loads all globalization data, matching BeInX. Publish uses trimming and
the default interpreter; AOT is not enabled. It is kept outside the main solution
so normal library builds do not require the WASM workload.

## Recorded results, 2026-10-10

- .NET SDK 10.0.400, browser runtime 10.0.11, Release trimming, Chromium.
- All ten cases passed through the public API, online and offline. Warm-run
  findings were identical; local HTTP status fields were empty.
- Cold first validation: 10,663 ms; repeated validation: 120 ms; subsequent
  business-rule cases: 95–110 ms. Warm offline calls: 99–102 ms.
- Final rerun after compiling the shared schema cache under its initialization
  lock: all ten cases still passed online and offline with identical findings;
  cold validation 10,473 ms, repeat 104 ms, warm offline validation 90 ms.
- Framework assets: 48,606,989 bytes raw / 13,408,722 bytes Brotli. Matching
  minimal Blazor template with full globalization: 8,216,145 bytes raw /
  2,493,999 bytes Brotli. Approximate incremental compressed size: 10.9 MB.
- The isolated initial engine probe produced the same codes, severities, text,
  and paths on desktop .NET and WASM. The production tests additionally cover
  33 standard fixtures, DTOs, all three severity overrides, and concurrent calls.
- Using the exact 2025-03-24 rules read from the running WSL KoSIT installation,
  five cases matched Java 1.5.0 in acceptance, codes, severity, and normalized
  paths: valid, repeated valid, incorrect payable total (`BR-CO-16`), missing
  buyer reference (`BR-DE-15`), and invalid currency (`BR-CL-04`, `BR-CO-15`).
  Those historical rules were used only in the isolated comparison workspace.
- The 2026 rules additionally report informational `BR-DE-TMP-32` on the
  original fixture. This does not invalidate the invoice.

The timings and asset sizes are measurements of this probe, not a performance
guarantee for BeInX. Cold compilation executes synchronously on the browser
thread. No BeInX source, Docker configuration, or running service was changed.
