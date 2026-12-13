# Third-party components

This tool includes the .NET dependencies identified in its `.deps.json` file.
Their licenses remain applicable independently of the repository LICENSE.

- [miPDFlib](https://github.com/Mibuw/miPDFlib) (Apache-2.0). See
  `notices/miPDFlib/LICENSE` and `notices/miPDFlib/NOTICE`.
- [Lato](https://github.com/google/fonts/tree/main/ofl/lato) Regular, SemiBold
  and Bold (SIL Open Font License 1.1). See `notices/Lato/OFL.txt`.
- PdfPig (optional PDF integration) https://github.com/UglyToad/PdfPig (Apache-2.0).
- SaxonCS-HE: https://www.saxonica.com/ — see the bundled Saxon notice.
- ModelContextProtocol: https://github.com/modelcontextprotocol/csharp-sdk (Apache-2.0).
- Microsoft.Extensions and System packages: https://github.com/dotnet (MIT).
- HtmlAgilityPack: https://github.com/zzzprojects/html-agility-pack (MIT).
- AngleSharp: https://github.com/AngleSharp/AngleSharp (MIT).

Validation rule licenses, notices, and provenance are bundled under `notices/`.
Dependency package license files are also retained under `notices/dependencies/`
when packing with `eng/verify-tool.py`; `dependency-licenses.json` records the
NuGet license metadata and exact versions of all resolved packages.
