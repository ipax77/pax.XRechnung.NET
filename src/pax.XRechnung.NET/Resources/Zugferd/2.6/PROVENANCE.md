# ZUGFeRD 2.6 / Factur-X 1.10.0

On 12 December 2026 the input was the user-supplied, extracted English package
`ZUGFeRD_2.6.0_EN` from the [FeRD release](https://www.ferd-net.de/publikationen-produkte/publikationen/detailseite/zugferd-26-english).
The input was a directory. No archive hash is claimed. The release page is dated 2 December,
the technical files identify 8 December and their effective date is 4 January 2027.

[manifest.sha256](manifest.sha256) identifies the 18 runtime files by original relative path
and SHA-256. Each supported profile supplies four XSDs, the compiled XSLT and its code database.
Use the release-specific code database with its own stylesheet. Numeric code-list identifiers
vary between profiles. The 2.3.3 validators remain independent. Only these pinned resources
are resolved at runtime.

The [fixture manifest](../../../../pax.XRechnung.NET.tests/Resources/zugferd/2.6/manifest.sha256)
records the original paths of 57 XML examples. Their basenames are unique. Test resources
retain the original bytes and right-of-use notices and are excluded from the runtime package.
The manifest tests hash embedded files and exercise every example against its own profile.
For updates, compare hashes against the original extracted distribution, re-check each XSD
import and XSLT dependency, and run the entire suite before revising expected diagnostics.

See [NOTICE-FeRD.txt](NOTICE-FeRD.txt) and [the Apache 2.0 license](LICENSE-FeRD-Apache-2.0.txt).
The license text is the same one supplied with the library's 2.3.3 resources.
