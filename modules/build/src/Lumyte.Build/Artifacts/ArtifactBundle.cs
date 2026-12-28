using System.Runtime.InteropServices;
using System.Text.Json;

namespace Lumyte.Build.Artifacts;

/// <summary>An existing build artifact and its exact output inventory.</summary>
public sealed record ArtifactEntry(string Key, string[] Directories);
/// <summary>A Git-identified transfer of existing build entries, independent of test categories.</summary>
public sealed record ArtifactBundleManifest(int Schema, string SourceCommit, string HostRID, ArtifactEntry[] Entries)
{
    /// <summary>Digests of optional portable metadata files, separate from artifact payloads.</summary>
    public Dictionary<string, string> Metadata { get; init; } = [];
}

/// <summary>Transfers selected existing entries without creating deployment-specific cache payloads.</summary>
public static class ArtifactBundle
{
    /// <summary>Copies only verified selected entries into one transferable content-addressed store.</summary>
    public static void Export(string root, string cache, string bundle, string commit, IEnumerable<ArtifactEntry> entries, IReadOnlyDictionary<string, string>? metadata = null)
    {
        var manifest = new ArtifactBundleManifest(1, commit, RuntimeInformation.RuntimeIdentifier, entries
            .GroupBy(entry => entry.Key, StringComparer.Ordinal).Select(group =>
            {
                ArtifactEntry first = group.First();
                if (group.Any(entry => !entry.Directories.Order(StringComparer.Ordinal).SequenceEqual(first.Directories.Order(StringComparer.Ordinal))))
                { throw new InvalidDataException("Conflicting shared artifact inventory."); }
                return first;
            }).OrderBy(entry => entry.Key, StringComparer.Ordinal).ToArray())
        { Metadata = metadata?.ToDictionary(pair => pair.Key, pair => ArtifactPaths.Hash(pair.Value), StringComparer.Ordinal) ?? [] };
        Validate(root, manifest, commit);
        cache = Path.GetFullPath(cache); bundle = Path.GetFullPath(bundle);
        string sourcePrefix = Path.TrimEndingDirectorySeparator(cache) + Path.DirectorySeparatorChar;
        string destinationPrefix = Path.TrimEndingDirectorySeparator(bundle) + Path.DirectorySeparatorChar;
        if (cache == bundle || bundle.StartsWith(sourcePrefix, StringComparison.Ordinal) || cache.StartsWith(destinationPrefix, StringComparison.Ordinal))
        { throw new InvalidDataException("Artifact transfer must not overlap its source cache."); }
        var source = new ArtifactStore(root, cache);
        foreach (ArtifactEntry entry in manifest.Entries)
        {
            if (!source.TryRead(entry.Key, entry.Directories, out _)) { throw new InvalidDataException("Missing or corrupt build artifact: " + entry.Key); }
        }
        string stage = bundle + "." + Guid.NewGuid().ToString("N") + ".tmp";
        string backup = bundle + "." + Guid.NewGuid().ToString("N") + ".backup";
        try
        {
            Directory.CreateDirectory(stage);
            foreach (ArtifactEntry entry in manifest.Entries)
            { CopyDirectory(ArtifactPaths.Resolve(cache, "entries/" + entry.Key), ArtifactPaths.Resolve(stage, "entries/" + entry.Key)); }
            foreach ((string name, string sourceFile) in metadata ?? new Dictionary<string, string>())
            {
                if ((File.GetAttributes(sourceFile) & FileAttributes.ReparsePoint) != 0) { throw new InvalidDataException("Linked artifact metadata."); }
                string destination = ArtifactPaths.Resolve(stage, "metadata/" + name);
                Directory.CreateDirectory(Path.GetDirectoryName(destination)!);
                File.Copy(sourceFile, destination);
            }
            File.WriteAllText(Path.Combine(stage, "manifest.json"), JsonSerializer.Serialize(manifest));
            _ = Read(root, stage, commit);
            if (Directory.Exists(bundle)) { Directory.Move(bundle, backup); }
            try { Directory.Move(stage, bundle); }
            catch { if (Directory.Exists(backup)) { Directory.Move(backup, bundle); } throw; }
            if (Directory.Exists(backup)) { Directory.Delete(backup, true); }
        }
        finally { if (Directory.Exists(stage)) { Directory.Delete(stage, true); } }
    }

    /// <summary>Validates a transferred store without installing outputs or loading a compiler.</summary>
    public static ArtifactBundleManifest Read(string root, string bundle, string expectedCommit, bool verifyEntries = true)
    {
        ArtifactBundleManifest manifest;
        try
        {
            manifest = JsonSerializer.Deserialize<ArtifactBundleManifest>(File.ReadAllText(ArtifactPaths.Resolve(bundle, "manifest.json")))
                ?? throw new InvalidDataException("Missing artifact transfer manifest.");
        }
        catch (JsonException error) { throw new InvalidDataException("Malformed artifact transfer manifest.", error); }
        Validate(root, manifest, expectedCommit);
        foreach ((string name, string hash) in manifest.Metadata)
        {
            if (ArtifactPaths.Hash(ArtifactPaths.Resolve(bundle, "metadata/" + name)) != hash)
            { throw new InvalidDataException("Artifact metadata changed: " + name); }
        }
        var store = new ArtifactStore(root, bundle);
        foreach (ArtifactEntry entry in verifyEntries ? manifest.Entries : [])
        {
            if (!store.TryReadTransfer(entry.Key, entry.Directories, out _)) { throw new InvalidDataException("Missing or corrupt transferred artifact: " + entry.Key); }
        }
        return manifest;
    }

    /// <summary>Imports verified entries into the ordinary build cache; consumers restore outputs separately.</summary>
    public static ArtifactBundleManifest Import(string root, string bundle, string cache, string expectedCommit, IReadOnlySet<string>? selectedKeys = null)
    {
        ArtifactBundleManifest manifest = Read(root, bundle, expectedCommit, verifyEntries: false);
        if (selectedKeys is not null && (selectedKeys.Count == 0 || selectedKeys.Any(key => !manifest.Entries.Any(entry => entry.Key == key))))
        { throw new InvalidDataException("Unknown selected artifact entry."); }
        ArtifactEntry[] selected = manifest.Entries.Where(entry => selectedKeys is null || selectedKeys.Contains(entry.Key)).ToArray();
        var source = new ArtifactStore(root, bundle);
        var verified = new Dictionary<string, ArtifactManifest>(StringComparer.Ordinal);
        foreach (ArtifactEntry entry in selected)
        {
            if (!source.TryReadTransfer(entry.Key, entry.Directories, out ArtifactManifest? payload)) { throw new InvalidDataException("Missing or corrupt transferred artifact: " + entry.Key); }
            verified.Add(entry.Key, payload);
        }
        var destination = new ArtifactStore(root, cache);
        foreach (ArtifactEntry entry in selected)
        {
            if (destination.TryRead(entry.Key, entry.Directories, out _)) { continue; }
            string path = ArtifactPaths.Resolve(cache, "entries/" + entry.Key);
            string stage = ArtifactPaths.Resolve(cache, "incoming-" + Guid.NewGuid().ToString("N"));
            try
            {
                string stagedEntry = ArtifactPaths.Resolve(stage, "entries/" + entry.Key);
                CopyDirectory(ArtifactPaths.Resolve(bundle, "entries/" + entry.Key), stagedEntry);
                if (!OperatingSystem.IsWindows())
                {
                    foreach (ArtifactFile file in verified[entry.Key].Files)
                    {
                        string stagedFile = ArtifactPaths.Resolve(stagedEntry, "files/" + file.Path);
                        if (ArtifactPaths.Hash(stagedFile) != file.Hash) { throw new InvalidDataException("Transferred artifact changed during import: " + entry.Key); }
                        if (file.UnixMode is int mode) { File.SetUnixFileMode(stagedFile, (UnixFileMode)mode); }
                    }
                }
                if (!new ArtifactStore(root, stage).TryRead(entry.Key, entry.Directories, out _))
                { throw new InvalidDataException("Transferred artifact changed during import: " + entry.Key); }
                Directory.CreateDirectory(Path.GetDirectoryName(path)!);
                Directory.Move(stagedEntry, path);
            }
            finally { if (Directory.Exists(stage)) { Directory.Delete(stage, true); } }
        }
        return manifest;
    }

    private static void Validate(string root, ArtifactBundleManifest manifest, string expectedCommit)
    {
        CommitArtifactCatalog.ValidateCommit(expectedCommit);
        if (manifest.Schema != 1 || manifest.SourceCommit != expectedCommit || manifest.HostRID != RuntimeInformation.RuntimeIdentifier
            || manifest.Entries is null || manifest.Entries.Length == 0 || manifest.Entries.Any(entry => entry is null)
            || manifest.Entries.Select(entry => entry.Key).Distinct(StringComparer.Ordinal).Count() != manifest.Entries.Length)
        { throw new InvalidDataException("Artifact transfer identity or inventory mismatch."); }
        if (manifest.Metadata is null) { throw new InvalidDataException("Missing artifact metadata inventory."); }
        foreach ((string name, string hash) in manifest.Metadata)
        {
            _ = ArtifactPaths.Resolve(root, "metadata/" + name);
            ArtifactPaths.ValidateHash(hash);
        }
        foreach (ArtifactEntry entry in manifest.Entries)
        {
            ArtifactPaths.ValidateHash(entry.Key);
            if (entry.Directories is null || entry.Directories.Length == 0 || entry.Directories.Any(string.IsNullOrEmpty)
                || entry.Directories.Distinct(StringComparer.Ordinal).Count() != entry.Directories.Length)
            { throw new InvalidDataException("Invalid artifact output inventory."); }
            foreach (string directory in entry.Directories) { _ = ArtifactPaths.Resolve(root, directory); }
        }
    }

    /// <summary>Copies a regular tree and Unix modes, refusing symbolic links.</summary>
    public static void CopyDirectory(string source, string destination)
    {
        if ((File.GetAttributes(source) & FileAttributes.ReparsePoint) != 0) { throw new InvalidDataException("Linked artifact directory."); }
        destination = Path.GetFullPath(destination);
        _ = ArtifactPaths.Resolve(Path.GetPathRoot(destination)!, Path.GetRelativePath(Path.GetPathRoot(destination)!, destination).Replace('\\', '/'));
        if (new FileInfo(destination).LinkTarget is not null) { throw new InvalidDataException("Linked artifact destination."); }
        Directory.CreateDirectory(destination);
        foreach (string entry in Directory.EnumerateFileSystemEntries(source))
        {
            if ((File.GetAttributes(entry) & FileAttributes.ReparsePoint) != 0) { throw new InvalidDataException("Linked artifact payload."); }
            string target = Path.Combine(destination, Path.GetFileName(entry));
            if (new FileInfo(target).LinkTarget is not null) { throw new InvalidDataException("Linked artifact destination."); }
            if (Directory.Exists(entry)) { CopyDirectory(entry, target); }
            else
            {
                File.Copy(entry, target, true);
                if (!OperatingSystem.IsWindows()) { File.SetUnixFileMode(target, File.GetUnixFileMode(entry)); }
            }
        }
    }
}
