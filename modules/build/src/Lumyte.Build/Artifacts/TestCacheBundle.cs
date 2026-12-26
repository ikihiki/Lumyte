using System.Runtime.InteropServices;
using System.Text.Json;
using Lumyte.Build.Planning;

namespace Lumyte.Build.Artifacts;

/// <summary>One selected transport entry and its exact output inventory.</summary>
public sealed record TestCacheEntry(string Key, string[] Directories);
/// <summary>A runnable test deployment, independent of producer sources and compilers.</summary>
public sealed record TestCacheManifest(int Schema, string HostRID, string SourceCommit, string InputFingerprint,
    string Category, TestCacheEntry[] Entries, string[] TestAssemblies);

/// <summary>One common entry store with selectable test deployments for the same producer and host.</summary>
public sealed record TestCacheIndex(int Schema, TestCacheManifest[] Selections);

/// <summary>Transports only verified cache entries, never action receipts or source outputs.</summary>
public static class TestCacheBundle
{
    /// <summary>Writes a selected bundle from existing deployment cache entries.</summary>
    public static void Export(string root, string cache, string bundle, TestCacheManifest manifest)
    {
        Validate(root, manifest, null);
        if (Path.GetFullPath(cache) == Path.GetFullPath(bundle)) { throw new InvalidDataException("Bundle must not replace its source cache"); }
        Directory.CreateDirectory(bundle);
        // Restore to a scratch root first so existing cache validation is authoritative.
        ValidateEntries(cache, manifest);
        TestCacheManifest[] previous = File.Exists(Path.Combine(bundle, "manifest.json")) ? ReadIndex(root, bundle).Selections : [];
        TestCacheManifest[] selections = previous.Where(selection => selection.HostRID == manifest.HostRID
            && selection.SourceCommit == manifest.SourceCommit && selection.Category != manifest.Category).Append(manifest).ToArray();
        var index = new TestCacheIndex(2, selections.OrderBy(selection => selection.Category, StringComparer.Ordinal).ToArray());
        ValidateIndex(root, index);
        // Payloads live once under their content key, never below a category directory.
        foreach (TestCacheEntry entry in manifest.Entries)
        {
            string destination = ArtifactPaths.Resolve(bundle, "entries/" + entry.Key);
            if (Directory.Exists(destination)) { Directory.Delete(destination, true); }
            CopyDirectory(ArtifactPaths.Resolve(cache, "entries/" + entry.Key), destination);
        }
        string temporary = Path.Combine(bundle, "manifest.json.tmp");
        File.WriteAllText(temporary, JsonSerializer.Serialize(index));
        File.Move(temporary, Path.Combine(bundle, "manifest.json"), true);
        var live = selections.SelectMany(selection => selection.Entries).Select(entry => entry.Key).ToHashSet(StringComparer.Ordinal);
        foreach (string directory in Directory.GetDirectories(ArtifactPaths.Resolve(bundle, "entries")))
        { if (!live.Contains(Path.GetFileName(directory))) { Directory.Delete(directory, true); } }
    }

    /// <summary>Reads the common store index and validates every deployment boundary, without restoring payloads.</summary>
    public static TestCacheIndex ReadIndex(string root, string bundle)
    {
        TestCacheIndex index;
        try
        {
            index = JsonSerializer.Deserialize<TestCacheIndex>(File.ReadAllText(ArtifactPaths.Resolve(bundle, "manifest.json")))
                ?? throw new InvalidDataException("Missing bundle index");
        }
        catch (JsonException exception) { throw new InvalidDataException("Malformed bundle index", exception); }
        ValidateIndex(root, index);
        return index;
    }

    private static void ValidateIndex(string root, TestCacheIndex index)
    {
        if (index.Schema != 2 || index.Selections is null || index.Selections.Length == 0
            || index.Selections.Any(selection => selection is null)) { throw new InvalidDataException("Invalid common bundle index"); }
        TestCacheManifest first = index.Selections[0];
        foreach (TestCacheManifest selection in index.Selections)
        {
            Validate(root, selection, first.SourceCommit);
            if (selection.HostRID != first.HostRID) { throw new InvalidDataException("Bundle host mismatch"); }
        }
        if (index.Selections.Select(selection => selection.Category).Distinct(StringComparer.Ordinal).Count() != index.Selections.Length)
        { throw new InvalidDataException("Duplicate deployment selection"); }
        foreach (IGrouping<string, TestCacheEntry> group in index.Selections.SelectMany(selection => selection.Entries).GroupBy(entry => entry.Key, StringComparer.Ordinal))
        {
            string[] directories = group.First().Directories.Order(StringComparer.Ordinal).ToArray();
            if (group.Any(entry => !entry.Directories.Order(StringComparer.Ordinal).SequenceEqual(directories)))
            { throw new InvalidDataException("Conflicting shared entry inventory"); }
        }
    }

    /// <summary>Validates every entry before installing any consumer output; never evaluates a build plan.</summary>
    public static TestCacheManifest Restore(string root, string bundle, string? expectedCommit = null, string? expectedCategory = null)
    {
        TestCacheIndex index = ReadIndex(root, bundle);
        TestCacheManifest[] selected = index.Selections.Where(selection => expectedCategory is null || selection.Category == expectedCategory).ToArray();
        if (selected.Length != 1) { throw new InvalidDataException("Select exactly one available test category from the common bundle"); }
        TestCacheManifest manifest = selected[0];
        Validate(root, manifest, expectedCommit);
        ValidateEntries(bundle, manifest);
        var store = new ArtifactStore(root, bundle);
        foreach (TestCacheEntry entry in manifest.Entries)
        {
            if (!store.TryRestore(entry.Key, entry.Directories, out _)) { throw new InvalidDataException("Bundle entry became unavailable: " + entry.Key); }
        }
        return manifest;
    }

    private static void ValidateEntries(string cache, TestCacheManifest manifest)
    {
        string scratch = Path.Combine(Path.GetTempPath(), "lumyte-test-cache-" + Guid.NewGuid().ToString("N"));
        try
        {
            var store = new ArtifactStore(scratch, cache);
            foreach (TestCacheEntry entry in manifest.Entries)
            {
                if (!store.TryRestore(entry.Key, entry.Directories, out _)) { throw new InvalidDataException("Missing or corrupt test cache entry: " + entry.Key); }
            }
            string metadata = "artifacts/test-cache-metadata/" + manifest.Category;
            string projects = ArtifactPaths.Resolve(scratch, metadata + "/projects.txt");
            if (!File.Exists(projects)) { throw new InvalidDataException("Missing runner project inventory"); }
            string[] names = File.ReadAllLines(projects).Select(name => name.Trim().TrimStart('\uFEFF')).Where(name => name.Length != 0).ToArray();
            string[] roles = names.Select(name =>
            {
                if (name is "." or ".." || name.IndexOfAny(['/', '\\', ':']) >= 0) { throw new InvalidDataException("Invalid runner project name"); }
                return "artifacts/test-publish/" + manifest.Category + "/" + name + "/" + name + ".dll";
            }).Order(StringComparer.Ordinal).ToArray();
            if (roles.Length != roles.Distinct(StringComparer.Ordinal).Count()
                || !roles.SequenceEqual(manifest.TestAssemblies.Order(StringComparer.Ordinal)))
            { throw new InvalidDataException("Runner project inventory does not match test roles"); }
            foreach (string assembly in manifest.TestAssemblies)
            {
                if (!File.Exists(ArtifactPaths.Resolve(scratch, assembly))) { throw new InvalidDataException("Missing declared test assembly"); }
            }
        }
        finally { if (Directory.Exists(scratch)) { Directory.Delete(scratch, true); } }
    }

    private static void Validate(string root, TestCacheManifest manifest, string? expectedCommit)
    {
        if (manifest.Schema != 1 || manifest.HostRID != RuntimeInformation.RuntimeIdentifier
            || manifest.Category is not ("Cpu" or "Integration" or "Gpu")
            || manifest.Entries is null || manifest.Entries.Length == 0 || manifest.TestAssemblies is null
            || manifest.TestAssemblies.Length == 0 || string.IsNullOrWhiteSpace(manifest.SourceCommit)
            || (expectedCommit is not null && manifest.SourceCommit != expectedCommit))
        { throw new InvalidDataException("Test bundle schema, host, category or commit mismatch"); }
        if (string.IsNullOrEmpty(manifest.InputFingerprint)) { throw new InvalidDataException("Missing entries fingerprint"); }
        ArtifactPaths.ValidateHash(manifest.InputFingerprint);
        string prefix = "artifacts/test-publish/" + manifest.Category;
        string metadata = "artifacts/test-cache-metadata/" + manifest.Category;
        ArtifactPaths.Resolve(root, prefix + "/projects.txt");
        ArtifactPaths.Resolve(root, prefix + "/_runner");
        ArtifactPaths.Resolve(root, prefix + "/_runtime");
        var outputs = new HashSet<string>(OperatingSystem.IsWindows() ? StringComparer.OrdinalIgnoreCase : StringComparer.Ordinal);
        foreach (TestCacheEntry entry in manifest.Entries)
        {
            if (entry is null || string.IsNullOrEmpty(entry.Key)) { throw new InvalidDataException("Missing entry key"); }
            ArtifactPaths.ValidateHash(entry.Key);
            if (entry.Directories is null || entry.Directories.Length == 0) { throw new InvalidDataException("Empty entry"); }
            foreach (string dir in entry.Directories)
            {
                if (string.IsNullOrEmpty(dir)) { throw new InvalidDataException("Missing output directory"); }
                ArtifactPaths.Resolve(root, dir);
                if (!(dir.StartsWith(prefix + "/", StringComparison.Ordinal) || dir == metadata)
                    || !outputs.Add(dir)) { throw new InvalidDataException("Unconfined or duplicate deployment output"); }
            }
        }
        if (manifest.InputFingerprint != EntriesFingerprint(manifest.Entries)) { throw new InvalidDataException("Entries fingerprint mismatch"); }
        if (!outputs.Contains(metadata)) { throw new InvalidDataException("Missing metadata entry"); }
        if (outputs.Any(a => outputs.Any(b => a != b && a.StartsWith(b + "/", StringComparison.OrdinalIgnoreCase))))
        { throw new InvalidDataException("Overlapping deployment outputs"); }
        foreach (string assembly in manifest.TestAssemblies)
        {
            if (string.IsNullOrEmpty(assembly)) { throw new InvalidDataException("Missing test role"); }
            ArtifactPaths.Resolve(root, assembly);
            if (!assembly.StartsWith(prefix + "/", StringComparison.Ordinal) || !assembly.EndsWith(".dll", StringComparison.Ordinal)
                || !outputs.Any(dir => assembly.StartsWith(dir + "/", StringComparison.Ordinal)))
            { throw new InvalidDataException("Invalid test role path"); }
        }
    }

    /// <summary>Hashes the canonical selected entry keys and their exact output inventories.</summary>
    public static string EntriesFingerprint(IEnumerable<TestCacheEntry> entries) => Fingerprint.Hash(
        JsonSerializer.Serialize(entries.OrderBy(entry => entry.Key, StringComparer.Ordinal)
            .Select(entry => new TestCacheEntry(entry.Key, entry.Directories.Order(StringComparer.Ordinal).ToArray())).ToArray()));

    /// <summary>Copies a regular directory tree while preserving Unix executable bits.</summary>
    public static void CopyDirectory(string source, string destination)
    {
        Directory.CreateDirectory(destination);
        foreach (string entry in Directory.EnumerateFileSystemEntries(source))
        {
            if ((File.GetAttributes(entry) & FileAttributes.ReparsePoint) != 0) { throw new InvalidDataException("Symlink in bundle payload"); }
            string target = Path.Combine(destination, Path.GetFileName(entry));
            if (Directory.Exists(entry)) { CopyDirectory(entry, target); }
            else
            {
                File.Copy(entry, target, true);
                if (!OperatingSystem.IsWindows()) { File.SetUnixFileMode(target, File.GetUnixFileMode(entry)); }
            }
        }
    }
}
