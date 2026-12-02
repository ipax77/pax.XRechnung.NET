using System.Security.Cryptography;

namespace pax.XRechnung.Mcp;

// Only this process's published artifacts are readable through MCP. The
// caller never supplies a filesystem path or a filename to the store.
public sealed class ArtifactStore
{
    public const int MaxArtifactBytes = 32 * 1024 * 1024;
    public const int MaxBatchBytes = 64 * 1024 * 1024;
    private readonly string root;
    private readonly Dictionary<string, InvoiceArtifact> artifacts = new(StringComparer.Ordinal);
    private readonly object sync = new();

    public ArtifactStore(string outputDirectory)
    {
        ArgumentException.ThrowIfNullOrWhiteSpace(outputDirectory);
        root = Path.TrimEndingDirectorySeparator(Path.GetFullPath(outputDirectory));
        Directory.CreateDirectory(root);
        EnsureDirectory(root);
    }

    public IReadOnlyList<InvoiceArtifact> List()
    {
        lock (sync)
            return Array.AsReadOnly(artifacts.Values.OrderBy(artifact => artifact.Uri, StringComparer.Ordinal).ToArray());
    }

    public IReadOnlyList<InvoiceArtifact> Publish(IReadOnlyList<ArtifactPayload> payloads, CancellationToken cancellationToken)
    {
        ArgumentNullException.ThrowIfNull(payloads);
        if (payloads.Count == 0)
            throw new ArgumentException("Supply at least one artifact.", nameof(payloads));
        var names = new HashSet<string>(StringComparer.OrdinalIgnoreCase);
        long totalBytes = 0;
        foreach (var payload in payloads)
        {
            if (string.IsNullOrWhiteSpace(payload.Name) || payload.Name is "." or ".." ||
                payload.Name.Any(character => !(char.IsAsciiLetterOrDigit(character) || character is '.' or '-')) ||
                !names.Add(payload.Name))
                throw new ArgumentException("Artifact names must be distinct simple ASCII filenames.", nameof(payloads));
            if (payload.Bytes.Length > MaxArtifactBytes)
                throw new InvalidDataException($"Artifact {payload.Name} exceeds the {MaxArtifactBytes}-byte limit.");
            totalBytes += payload.Bytes.Length;
        }
        if (totalBytes > MaxBatchBytes)
            throw new InvalidDataException($"Artifact batch exceeds the {MaxBatchBytes}-byte limit.");

        cancellationToken.ThrowIfCancellationRequested();
        EnsureDirectory(root);
        var id = Guid.NewGuid().ToString("N");
        var stagePath = ChildPath(".pending-" + id);
        var finalPath = ChildPath(id);
        if (Directory.Exists(stagePath) || Directory.Exists(finalPath))
            throw new IOException("A generated artifact directory already exists. Retry generation.");
        Directory.CreateDirectory(stagePath);
        try
        {
            EnsureDirectory(stagePath);
            foreach (var payload in payloads)
            {
                cancellationToken.ThrowIfCancellationRequested();
                using var stream = new FileStream(Path.Combine(stagePath, payload.Name), FileMode.CreateNew, FileAccess.Write, FileShare.None);
                stream.Write(payload.Bytes);
            }
            cancellationToken.ThrowIfCancellationRequested();
            var published = payloads.Select(payload => new InvoiceArtifact(
                $"invoice://{id}/{payload.Name}", payload.Name, payload.MimeType,
                Path.Combine(finalPath, payload.Name),
                Convert.ToHexStringLower(SHA256.HashData(payload.Bytes)), payload.Bytes.LongLength)).ToArray();

            // Same-parent rename publishes a complete batch; no partial artifacts
            // enter the resource registry. No user-derived path is moved.
            EnsureDirectory(root);
            EnsureDirectory(stagePath);
            cancellationToken.ThrowIfCancellationRequested();
            Directory.Move(stagePath, finalPath);
            lock (sync)
                foreach (var artifact in published)
                    artifacts.Add(artifact.Uri, artifact);
            return Array.AsReadOnly(published);
        }
        finally
        {
            // Remove only the known files in our exact, freshly generated child.
            // Do not recurse into unexpected contents or filesystem links.
            if (Directory.Exists(stagePath) && Path.GetDirectoryName(Path.GetFullPath(stagePath)) == root &&
                !File.GetAttributes(stagePath).HasFlag(FileAttributes.ReparsePoint))
            {
                foreach (var payload in payloads)
                    File.Delete(Path.Combine(stagePath, payload.Name));
                Directory.Delete(stagePath, recursive: false);
            }
        }
    }

    public (InvoiceArtifact Artifact, byte[] Bytes) Read(string uri)
    {
        InvoiceArtifact artifact;
        lock (sync)
        {
            if (!artifacts.TryGetValue(uri, out artifact!))
                throw new FileNotFoundException("Unknown artifact URI. Only artifacts generated in this host session can be read.");
        }

        EnsureDirectory(root);
        EnsureDirectory(Path.GetDirectoryName(artifact.LocalPath)!);
        if (File.GetAttributes(artifact.LocalPath).HasFlag(FileAttributes.ReparsePoint))
            throw new InvalidDataException("The artifact was replaced with a filesystem link; access is refused.");
        using var stream = new FileStream(artifact.LocalPath, FileMode.Open, FileAccess.Read, FileShare.Read);
        if (stream.Length != artifact.SizeBytes || stream.Length > MaxArtifactBytes)
            throw new InvalidDataException("The artifact size has changed since generation; regenerate it.");
        var bytes = new byte[checked((int)artifact.SizeBytes)];
        stream.ReadExactly(bytes);
        if (stream.ReadByte() != -1 || Convert.ToHexStringLower(SHA256.HashData(bytes)) != artifact.Sha256)
            throw new InvalidDataException("The artifact contents have changed since generation; regenerate it.");
        return (artifact, bytes);
    }

    private string ChildPath(string name)
    {
        var path = Path.GetFullPath(Path.Combine(root, name));
        if (Path.GetDirectoryName(path) != root)
            throw new InvalidOperationException("Artifact path escaped the configured output directory.");
        return path;
    }

    private static void EnsureDirectory(string path)
    {
        if (!Directory.Exists(path) || File.GetAttributes(path).HasFlag(FileAttributes.ReparsePoint))
            throw new IOException("Artifact directories must exist and must not be filesystem links.");
    }
}
