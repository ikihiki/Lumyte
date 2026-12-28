using System.Runtime.InteropServices;
using System.Text.Json;
using Lumyte.Build.Artifacts;
using Xunit;

namespace Lumyte.Build.Tests;

/// <summary>Build and test consumers share the same selected content-addressed payloads.</summary>
public sealed class ArtifactBundleTests : IDisposable
{
    private readonly string _root = Path.Combine(Path.GetTempPath(), "artifact-transfer-" + Guid.NewGuid().ToString("N"));
    private string Cache => Path.Combine(_root, "cache");
    private string Bundle => Path.Combine(_root, "transfer");
    private string Consumer => Path.Combine(_root, "consumer");
    private static string Commit => new('a', 40);

    /// <summary>Shared dependencies transfer once and unrelated entries are not transferred.</summary>
    [Fact]
    public void SelectedEntriesRemainTheOriginalBuildEntries()
    {
        ArtifactEntry first = Save('b'), shared = Save('c');
        _ = Save('d');
        ArtifactBundle.Export(_root, Cache, Bundle, Commit, [first, shared, shared]);
        Assert.Equal(2, Directory.GetDirectories(Path.Combine(Bundle, "entries")).Length);
        Directory.Delete(Path.Combine(_root, "artifacts"), true);
        ArtifactBundleManifest imported = ArtifactBundle.Import(_root, Bundle, Consumer, Commit);
        Assert.Equal(2, imported.Entries.Length);
        Assert.False(Directory.Exists(Path.Combine(_root, "artifacts")));
        var store = new ArtifactStore(_root, Consumer);
        Assert.True(store.TryRestore(first.Key, first.Directories, out _));
        Assert.Equal("build-output", File.ReadAllText(Path.Combine(_root, first.Directories[0], "binary")));
        if (!OperatingSystem.IsWindows())
        { Assert.Equal(UnixFileMode.UserRead | UnixFileMode.UserWrite | UnixFileMode.UserExecute, File.GetUnixFileMode(Path.Combine(_root, first.Directories[0], "binary"))); }
        Assert.Equal(first.Key, Assert.Single(Directory.GetDirectories(Path.Combine(Consumer, "entries")), path => Path.GetFileName(path) == first.Key).Split(Path.DirectorySeparatorChar)[^1]);
        Assert.False(Directory.Exists(Path.Combine(_root, "artifacts/test-publish")));
    }

    /// <summary>Any damaged entry prevents importing all entries, even those that appear earlier.</summary>
    [Fact]
    public void CorruptionIsRejectedBeforeAnyEntryIsImported()
    {
        ArtifactEntry first = Save('b'), second = Save('c');
        ArtifactBundle.Export(_root, Cache, Bundle, Commit, [first, second]);
        File.WriteAllText(Path.Combine(Bundle, "entries", second.Key, "files", second.Directories[0], "binary"), "corrupt");
        Assert.Throws<InvalidDataException>(() => ArtifactBundle.Import(_root, Bundle, Consumer, Commit));
        Assert.False(Directory.Exists(Consumer));
    }

    /// <summary>Wrong Git revision, host, and conflicting shared inventories cannot authorize reuse.</summary>
    [Fact]
    public void TransferIdentityAndInventoryAreExplicit()
    {
        ArtifactEntry entry = Save('b');
        ArtifactBundle.Export(_root, Cache, Bundle, Commit, [entry]);
        Assert.Throws<InvalidDataException>(() => ArtifactBundle.Import(_root, Bundle, Consumer, new string('c', 40)));
        Assert.Throws<InvalidDataException>(() => ArtifactBundle.Export(_root, Cache, Bundle, Commit, [entry, entry with { Directories = ["other"] }]));
        var wrongHost = new ArtifactBundleManifest(1, Commit, RuntimeInformation.RuntimeIdentifier + "-wrong", [entry]);
        File.WriteAllText(Path.Combine(Bundle, "manifest.json"), JsonSerializer.Serialize(wrongHost));
        Assert.Throws<InvalidDataException>(() => ArtifactBundle.Import(_root, Bundle, Consumer, Commit));
        Assert.False(Directory.Exists(Consumer));
    }

    /// <summary>Reading an entry checks integrity without touching current product outputs.</summary>
    [Fact]
    public void ReadDoesNotMaterializeCachedOutputs()
    {
        ArtifactEntry entry = Save('b');
        Directory.Delete(Path.Combine(_root, "artifacts"), true);
        Assert.True(new ArtifactStore(_root, Cache).TryRead(entry.Key, entry.Directories, out ArtifactManifest? manifest));
        Assert.Equal(entry.Key, manifest!.Key);
        Assert.False(Directory.Exists(Path.Combine(_root, "artifacts")));
    }

    /// <summary>Portable project metadata is integrity-checked before importing any cached entry.</summary>
    [Fact]
    public void MetadataMutationCannotAuthorizeArtifactImport()
    {
        ArtifactEntry entry = Save('b');
        string metadata = Path.Combine(_root, "project-plan.json");
        File.WriteAllText(metadata, "original-plan");
        ArtifactBundle.Export(_root, Cache, Bundle, Commit, [entry], new Dictionary<string, string> { ["plan.json"] = metadata });
        File.WriteAllText(Path.Combine(Bundle, "metadata/plan.json"), "altered-plan");
        Assert.Throws<InvalidDataException>(() => ArtifactBundle.Import(_root, Bundle, Consumer, Commit));
        Assert.False(Directory.Exists(Consumer));
    }

    /// <summary>A destination link cannot redirect runtime tooling outside the selected directory.</summary>
    [Fact]
    public void CopyRejectsLinkedDestinationFiles()
    {
        if (OperatingSystem.IsWindows()) { return; }
        string source = Path.Combine(_root, "source"), destination = Path.Combine(_root, "destination");
        Directory.CreateDirectory(source); Directory.CreateDirectory(destination);
        File.WriteAllText(Path.Combine(source, "payload"), "source");
        string outside = Path.Combine(_root, "outside");
        File.WriteAllText(outside, "untouched");
        File.CreateSymbolicLink(Path.Combine(destination, "payload"), outside);
        Assert.Throws<InvalidDataException>(() => ArtifactBundle.CopyDirectory(source, destination));
        Assert.Equal("untouched", File.ReadAllText(outside));
    }

    /// <summary>A common transfer can restore a closed selection even when an unrelated payload is absent.</summary>
    [Fact]
    public void SelectionDoesNotRequireOrImportUnrelatedEntries()
    {
        ArtifactEntry selected = Save('b'), unrelated = Save('c');
        ArtifactBundle.Export(_root, Cache, Bundle, Commit, [selected, unrelated]);
        Directory.Delete(Path.Combine(Bundle, "entries", unrelated.Key), true);
        _ = ArtifactBundle.Import(_root, Bundle, Consumer, Commit, new HashSet<string>(StringComparer.Ordinal) { selected.Key });
        Assert.Equal(selected.Key, Path.GetFileName(Assert.Single(Directory.GetDirectories(Path.Combine(Consumer, "entries")))));
        Assert.Throws<InvalidDataException>(() => ArtifactBundle.Import(_root, Bundle, Path.Combine(_root, "other-consumer"), Commit,
            new HashSet<string>(StringComparer.Ordinal) { unrelated.Key }));
        Assert.False(Directory.Exists(Path.Combine(_root, "other-consumer")));
    }

    /// <summary>ZIP transfer keeps hidden SDK files and reconstructs declared modes only after content validation.</summary>
    [Fact]
    public void ZipTransferRestoresHiddenSdkInputsAndExecutableModes()
    {
        ArtifactEntry entry = Save('b');
        string hidden = entry.Directories[0] + "/.NETCoreApp,Version=v10.0.AssemblyAttributes.cs";
        File.WriteAllText(Path.Combine(_root, hidden), "generated SDK attributes");
        var original = new ArtifactStore(_root, Cache);
        original.Save(original.Capture(entry.Key, entry.Directories));
        ArtifactBundle.Export(_root, Cache, Bundle, Commit, [entry]);
        string zip = Path.Combine(_root, "transport.zip"), downloaded = Path.Combine(_root, "downloaded");
        System.IO.Compression.ZipFile.CreateFromDirectory(Bundle, zip);
        System.IO.Compression.ZipFile.ExtractToDirectory(zip, downloaded);
        if (!OperatingSystem.IsWindows())
        {
            foreach (string file in Directory.GetFiles(downloaded, "*", SearchOption.AllDirectories))
            { File.SetUnixFileMode(file, UnixFileMode.UserRead | UnixFileMode.UserWrite | UnixFileMode.GroupRead | UnixFileMode.OtherRead); }
            string originalBinary = Path.Combine(Cache, "entries", entry.Key, "files", entry.Directories[0], "binary");
            File.SetUnixFileMode(originalBinary, UnixFileMode.UserRead | UnixFileMode.UserWrite);
            Assert.False(original.TryRead(entry.Key, entry.Directories, out _));
        }
        _ = ArtifactBundle.Read(_root, downloaded, Commit);
        _ = ArtifactBundle.Import(_root, downloaded, Consumer, Commit);
        Directory.Delete(Path.Combine(_root, "artifacts"), true);
        Assert.True(new ArtifactStore(_root, Consumer).TryRestore(entry.Key, entry.Directories, out _));
        Assert.Equal("generated SDK attributes", File.ReadAllText(Path.Combine(_root, hidden)));
        if (!OperatingSystem.IsWindows())
        { Assert.True((File.GetUnixFileMode(Path.Combine(_root, entry.Directories[0], "binary")) & UnixFileMode.UserExecute) != 0); }
    }

    /// <summary>Transport permission normalization cannot hide missing SDK metadata or changed bytes.</summary>
    [Fact]
    public void HiddenSdkFileOmissionIsStillRejectedBeforeImport()
    {
        ArtifactEntry entry = Save('b');
        string hidden = entry.Directories[0] + "/.NETCoreApp,Version=v10.0.AssemblyAttributes.cs";
        File.WriteAllText(Path.Combine(_root, hidden), "generated SDK attributes");
        var store = new ArtifactStore(_root, Cache);
        store.Save(store.Capture(entry.Key, entry.Directories));
        ArtifactBundle.Export(_root, Cache, Bundle, Commit, [entry]);
        File.Delete(Path.Combine(Bundle, "entries", entry.Key, "files", hidden));
        Assert.Throws<InvalidDataException>(() => ArtifactBundle.Import(_root, Bundle, Consumer, Commit));
        Assert.False(Directory.Exists(Consumer));
    }

    private ArtifactEntry Save(char identity)
    {
        string directory = "artifacts/variant-" + identity;
        Directory.CreateDirectory(Path.Combine(_root, directory));
        string binary = Path.Combine(_root, directory, "binary");
        File.WriteAllText(binary, "build-output");
        if (!OperatingSystem.IsWindows()) { File.SetUnixFileMode(binary, UnixFileMode.UserRead | UnixFileMode.UserWrite | UnixFileMode.UserExecute); }
        string key = new(identity, 64);
        var store = new ArtifactStore(_root, Cache);
        store.Save(store.Capture(key, [directory]));
        return new(key, [directory]);
    }

    /// <summary>Removes the isolated transfer fixture.</summary>
    public void Dispose() { if (Directory.Exists(_root)) { Directory.Delete(_root, true); } }
}
