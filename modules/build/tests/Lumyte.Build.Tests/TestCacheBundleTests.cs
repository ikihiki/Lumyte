using System.Runtime.InteropServices;
using Lumyte.Build.Artifacts;
using Xunit;

namespace Lumyte.Build.Tests;

/// <summary>Checks compiler-free deployment transport.</summary>
public sealed class TestCacheBundleTests
{
    /// <summary>Checks the bundle boundary.</summary>
    [Fact]
    public void RestoresWithoutSourceAndPreservesMode()
    {
        using Fixture fixture = new();
        string consumer = Path.Combine(fixture.Root, "consumer");
        TestCacheBundle.Restore(consumer, fixture.Bundle, "commit");
        string restored = Path.Combine(consumer, "artifacts/test-publish/Cpu/Test/Test.dll");
        Assert.Equal("prepared", File.ReadAllText(restored));
        if (!OperatingSystem.IsWindows()) { Assert.Equal(File.GetUnixFileMode(fixture.Payload), File.GetUnixFileMode(restored)); }
        Assert.False(Directory.Exists(Path.Combine(consumer, "src")));
        Assert.False(Directory.Exists(Path.Combine(fixture.Bundle, "receipts")));
    }

    /// <summary>Checks the bundle boundary.</summary>
    [Fact]
    public void CorruptLaterEntryDoesNotTouchConsumerOutputs()
    {
        using Fixture fixture = new();
        string entry = Path.Combine(fixture.Bundle, "entries", new string('b', 64), "files/artifacts/test-cache-metadata/Cpu/projects.txt");
        File.WriteAllText(entry, "corrupt");
        string consumer = Path.Combine(fixture.Root, "consumer");
        Assert.Throws<InvalidDataException>(() => TestCacheBundle.Restore(consumer, fixture.Bundle));
        Assert.False(Directory.Exists(Path.Combine(consumer, "artifacts")));
    }

    /// <summary>Checks the bundle boundary.</summary>
    [Fact]
    public void CommitMismatchDoesNotCreateOutputs()
    {
        using Fixture fixture = new();
        string consumer = Path.Combine(fixture.Root, "consumer");
        Assert.Throws<InvalidDataException>(() => TestCacheBundle.Restore(consumer, fixture.Bundle, "other"));
        Assert.False(Directory.Exists(consumer));
    }

    /// <summary>Rejects the wrong job category without writing outputs.</summary>
    [Fact]
    public void CategoryMismatchDoesNotCreateOutputs()
    {
        using Fixture fixture = new();
        string consumer = Path.Combine(fixture.Root, "consumer");
        Assert.Throws<InvalidDataException>(() => TestCacheBundle.Restore(consumer, fixture.Bundle, expectedCategory: "Gpu"));
        Assert.False(Directory.Exists(consumer));
    }

    /// <summary>Rejects malicious paths and host mismatches before writing outputs.</summary>
    [Theory]
    [InlineData("path")]
    [InlineData("rid")]
    [InlineData("missing")]
    [InlineData("fingerprint")]
    [InlineData("null-entry")]
    [InlineData("null-path")]
    [InlineData("null-role")]
    [InlineData("malformed")]
    public void InvalidBundleDoesNotCreateOutputs(string mutation)
    {
        using Fixture fixture = new();
        string json = Path.Combine(fixture.Bundle, "manifest.json");
        TestCacheIndex index = TestCacheBundle.ReadIndex(fixture.Root, fixture.Bundle);
        TestCacheManifest manifest = index.Selections[0];
        if (mutation == "path") { manifest = manifest with { Entries = [new(new string('a', 64), ["artifacts/test-publish/Cpu/../../src"])] }; }
        if (mutation == "fingerprint") { manifest = manifest with { InputFingerprint = new string('d', 64) }; }
        if (mutation == "null-entry") { manifest = manifest with { Entries = [null!] }; }
        if (mutation == "null-path") { manifest = manifest with { Entries = [new(new string('a', 64), [null!])] }; }
        if (mutation == "null-role") { manifest = manifest with { TestAssemblies = [null!] }; }
        if (mutation == "rid") { manifest = manifest with { HostRID = "wrong-rid" }; }
        if (mutation == "missing") { Directory.Delete(Path.Combine(fixture.Bundle, "entries", new string('b', 64)), true); }
        File.WriteAllText(json, mutation == "malformed" ? "{broken" : System.Text.Json.JsonSerializer.Serialize(index with { Selections = [manifest] }));
        string consumer = Path.Combine(fixture.Root, "consumer");
        Assert.Throws<InvalidDataException>(() => TestCacheBundle.Restore(consumer, fixture.Bundle));
        Assert.False(Directory.Exists(consumer));
    }

    /// <summary>One store serves different selections and restores only the requested payloads.</summary>
    [Fact]
    public void SharedBundleSelectsOnlyRequiredEntries()
    {
        using Fixture fixture = new();
        fixture.AddIntegration();
        TestCacheIndex index = TestCacheBundle.ReadIndex(fixture.Root, fixture.Bundle);
        Assert.Equal(2, index.Selections.Length);
        Assert.Equal(4, Directory.GetDirectories(Path.Combine(fixture.Bundle, "entries")).Length);
        string other = Path.Combine(fixture.Bundle, "entries", new string('c', 64));
        Directory.Delete(other, true); // Unselected payload is not needed by the CPU consumer.
        string consumer = Path.Combine(fixture.Root, "selected-consumer");
        TestCacheBundle.Restore(consumer, fixture.Bundle, "commit", "Cpu");
        Assert.True(File.Exists(Path.Combine(consumer, "artifacts/test-publish/Cpu/Test/Test.dll")));
        Assert.False(Directory.Exists(Path.Combine(consumer, "artifacts/test-publish/Integration")));
        Assert.Throws<InvalidDataException>(() => TestCacheBundle.Restore(Path.Combine(fixture.Root, "missing-consumer"), fixture.Bundle, "commit", "Integration"));
    }

    /// <summary>Updating one selection does not discard another selection in the same store.</summary>
    [Fact]
    public void SharedBundleMergesSelectionsWithoutDuplicateEntryCopies()
    {
        using Fixture fixture = new();
        fixture.AddIntegration();
        fixture.AddIntegration();
        Assert.Equal(2, TestCacheBundle.ReadIndex(fixture.Root, fixture.Bundle).Selections.Length);
        Assert.Equal(4, Directory.GetDirectories(Path.Combine(fixture.Bundle, "entries")).Length);
        Assert.Throws<InvalidDataException>(() => TestCacheBundle.Restore(Path.Combine(fixture.Root, "ambiguous-consumer"), fixture.Bundle));
    }

    private sealed class Fixture : IDisposable
    {
        public string Root { get; } = Path.Combine(Path.GetTempPath(), "test-bundle-" + Guid.NewGuid().ToString("N"));
        public string Bundle => Path.Combine(Root, "bundle");
        public string Payload => Path.Combine(Root, "artifacts/test-publish/Cpu/Test/Test.dll");
        public Fixture()
        {
            Directory.CreateDirectory(Path.GetDirectoryName(Payload)!);
            File.WriteAllText(Payload, "prepared");
            if (!OperatingSystem.IsWindows()) { File.SetUnixFileMode(Payload, UnixFileMode.UserRead | UnixFileMode.UserExecute); }
            string metadata = Path.Combine(Root, "artifacts/test-cache-metadata/Cpu");
            Directory.CreateDirectory(metadata);
            File.WriteAllText(Path.Combine(metadata, "projects.txt"), "Test");
            string cache = Path.Combine(Root, "cache");
            ArtifactStore store = new(Root, cache);
            TestCacheEntry[] entries = [new(new string('a', 64), ["artifacts/test-publish/Cpu/Test"]), new(new string('b', 64), ["artifacts/test-cache-metadata/Cpu"])];
            foreach (TestCacheEntry entry in entries) { store.Save(store.Capture(entry.Key, entry.Directories)); }
            TestCacheBundle.Export(Root, cache, Bundle, new(1, RuntimeInformation.RuntimeIdentifier, "commit", TestCacheBundle.EntriesFingerprint(entries), "Cpu", entries, ["artifacts/test-publish/Cpu/Test/Test.dll"]));
        }
        public void AddIntegration()
        {
            string deployment = "artifacts/test-publish/Integration/Other";
            string metadata = "artifacts/test-cache-metadata/Integration";
            Directory.CreateDirectory(Path.Combine(Root, deployment));
            Directory.CreateDirectory(Path.Combine(Root, metadata));
            File.WriteAllText(Path.Combine(Root, deployment, "Other.dll"), "integration-only");
            File.WriteAllText(Path.Combine(Root, metadata, "projects.txt"), "Other");
            TestCacheEntry[] entries = [new(new string('c', 64), [deployment]), new(new string('d', 64), [metadata])];
            var store = new ArtifactStore(Root, Path.Combine(Root, "cache"));
            foreach (TestCacheEntry entry in entries) { store.Save(store.Capture(entry.Key, entry.Directories)); }
            TestCacheBundle.Export(Root, Path.Combine(Root, "cache"), Bundle,
                new(1, RuntimeInformation.RuntimeIdentifier, "commit", TestCacheBundle.EntriesFingerprint(entries), "Integration", entries, [deployment + "/Other.dll"]));
        }
        public void Dispose() => Directory.Delete(Root, true);
    }
}
