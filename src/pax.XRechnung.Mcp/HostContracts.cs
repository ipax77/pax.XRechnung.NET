using System.Text.Json.Nodes;

namespace pax.XRechnung.Mcp;

public sealed record InvoiceArtifact(string Uri, string Name, string MimeType,
    string LocalPath, string Sha256, long SizeBytes);

public sealed record InvoiceToolResponse(bool IsError, JsonObject Data,
    IReadOnlyList<InvoiceArtifact> Artifacts);

public sealed record ArtifactPayload(string Name, string MimeType, byte[] Bytes);
