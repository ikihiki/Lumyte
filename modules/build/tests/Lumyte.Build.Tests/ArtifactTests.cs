using Lumyte.Build.Artifacts;
using Xunit;
namespace Lumyte.Build.Tests;

/// <summary>Represents artifact tests for the build engine.</summary>
public sealed class ArtifactTests : IDisposable
{
    readonly string _root = Path.Combine(Path.GetTempPath(), "artifact-tests-" + Guid.NewGuid());
    /// <summary>Performs artifact tests for the build operation.</summary>
    public ArtifactTests()
    {
        Directory.CreateDirectory(_root);
    }

    /// <summary>Verifies restore replaces only declared outputs.</summary>
    [Fact]
    public void RestoreReplacesOnlyDeclaredOutputs()
    {
        Directory.CreateDirectory(Path.Combine(_root, "bin")); File.WriteAllText(Path.Combine(_root, "bin/a"), "one"); File.WriteAllText(Path.Combine(_root, "keep"), "keep");
        var store = new ArtifactStore(_root); string key = new string('a', 64); store.Save(store.Capture(key, ["bin"]));
        File.WriteAllText(Path.Combine(_root, "bin/stale"), "stale"); File.Delete(Path.Combine(_root, "bin/a"));
        Assert.True(store.TryRestore(key, ["bin"], out _)); Assert.Equal("one", File.ReadAllText(Path.Combine(_root, "bin/a"))); Assert.False(File.Exists(Path.Combine(_root, "bin/stale"))); Assert.True(File.Exists(Path.Combine(_root, "keep")));
    }
    /// <summary>One entry restores into normal SDK output paths without exporting another payload.</summary>
    [Fact]
    public void RestoresSameEntryIntoSdkOutputPaths()
    {
        Directory.CreateDirectory(Path.Combine(_root, "artifacts/variant/bin"));
        File.WriteAllText(Path.Combine(_root, "artifacts/variant/bin/a.dll"), "assembly");
        var store = new ArtifactStore(_root);
        string key = new('a', 64);
        store.Save(store.Capture(key, ["artifacts/variant/bin"]));
        Directory.Delete(Path.Combine(_root, "artifacts/variant"), true);
        Assert.True(store.TryRestore(key, ["artifacts/variant/bin"], out ArtifactManifest? manifest,
            new Dictionary<string, string> { ["artifacts/variant/bin"] = "bin/Release/net10.0" }));
        Assert.Equal("assembly", File.ReadAllText(Path.Combine(_root, "bin/Release/net10.0/a.dll")));
        Assert.Equal("bin/Release/net10.0", Assert.Single(manifest!.Directories));
        Assert.Single(Directory.GetDirectories(Path.Combine(_root, "artifacts/build/cache/entries")));
        Assert.Throws<InvalidDataException>(() => store.TryRestore(key, ["artifacts/variant/bin"], out _,
            new Dictionary<string, string> { ["artifacts/variant/bin"] = "../escape" }));
    }

    /// <summary>Execution projections select bin while validating the entire original bin/obj entry.</summary>
    [Fact]
    public void RuntimeProjectionDoesNotInstallIntermediateOutputs()
    {
        Directory.CreateDirectory(Path.Combine(_root, "artifacts/variant/bin"));
        Directory.CreateDirectory(Path.Combine(_root, "artifacts/variant/obj"));
        File.WriteAllText(Path.Combine(_root, "artifacts/variant/bin/app.dll"), "app");
        File.WriteAllText(Path.Combine(_root, "artifacts/variant/obj/app.dll"), "intermediate");
        var store = new ArtifactStore(_root);
        string key = new('d', 64);
        string[] outputs = ["artifacts/variant/bin", "artifacts/variant/obj"];
        store.Save(store.Capture(key, outputs));
        Directory.Delete(Path.Combine(_root, "artifacts/variant"), true);
        Assert.True(store.TryRestore(key, outputs, out ArtifactManifest? manifest, new Dictionary<string, string> { [outputs[0]] = "artifacts/runtime-support/App" }));
        Assert.Equal("app", File.ReadAllText(Path.Combine(_root, "artifacts/runtime-support/App/app.dll")));
        Assert.False(Directory.Exists(Path.Combine(_root, "artifacts/variant")));
        Assert.Equal("artifacts/runtime-support/App", Assert.Single(manifest!.Directories));
        File.WriteAllText(Path.Combine(_root, "artifacts/build/cache/entries", key, "files", outputs[1], "app.dll"), "corrupt");
        Assert.False(store.TryRestore(key, outputs, out _, new Dictionary<string, string> { [outputs[0]] = "artifacts/runtime-support/App" }));
    }

    /// <summary>Performs reject traversal for the build operation.</summary>
    /// <param name="path">The path used by this operation.</param>
    [Theory][InlineData("../escape")][InlineData("/tmp/escape")][InlineData("a/../b")][InlineData(".git/../src")] public void RejectTraversal(string path) => Assert.Throws<InvalidDataException>(() => ArtifactPaths.Resolve(_root, path));
    /// <summary>Verifies reject symlinks.</summary>
    [Fact]
    public void RejectSymlinks()
    {
        Directory.CreateSymbolicLink(Path.Combine(_root, "link"), Path.GetTempPath()); Assert.Throws<InvalidDataException>(() => ArtifactPaths.Resolve(_root, "link/file"));
    }
    /// <summary>Verifies corrupt content is cache miss.</summary>
    [Fact]
    public void CorruptContentIsCacheMiss()
    {
        Directory.CreateDirectory(Path.Combine(_root, "bin")); File.WriteAllText(Path.Combine(_root, "bin/a"), "one"); var store = new ArtifactStore(_root); string key = new string('b', 64); store.Save(store.Capture(key, ["bin"]));
        File.WriteAllText(Path.Combine(_root, "artifacts/build/cache/entries", key, "files/bin/a"), "bad"); Assert.False(store.TryRestore(key, ["bin"], out _));
        Assert.False(Directory.Exists(Path.Combine(_root, "artifacts/build/cache/entries", key)));
        Assert.Single(Directory.GetDirectories(Path.Combine(_root, "artifacts/build/cache/quarantine")));
        Assert.Equal("one", File.ReadAllText(Path.Combine(_root, "bin/a")));
    }
    /// <summary>Performs malformed manifest is quarantined for the build operation.</summary>
    /// <param name="json">The json used by this operation.</param>
    [Theory]
    [InlineData("{")]
    [InlineData("null")]
    [InlineData("{}")]
    public void MalformedManifestIsQuarantined(string json)
    {
        Directory.CreateDirectory(Path.Combine(_root, "bin")); File.WriteAllText(Path.Combine(_root, "bin/a"), "old");
        var store = new ArtifactStore(_root); string key = new string('c', 64); store.Save(store.Capture(key, ["bin"]));
        File.WriteAllText(Path.Combine(_root, "artifacts/build/cache/entries", key, "manifest.json"), json);
        Assert.False(store.TryRestore(key, ["bin"], out ArtifactManifest? manifest)); Assert.Null(manifest);
        Assert.False(Directory.Exists(Path.Combine(_root, "artifacts/build/cache/entries", key)));
        Assert.Single(Directory.GetDirectories(Path.Combine(_root, "artifacts/build/cache/quarantine")));
        Assert.Equal("old", File.ReadAllText(Path.Combine(_root, "bin/a")));
    }
    /// <summary>Performs failed second swap rolls back every directory for the build operation.</summary>
    /// <param name="hadPriorOutput">The had prior output used by this operation.</param>
    [Theory]
    [InlineData(true)]
    [InlineData(false)]
    public void FailedSecondSwapRollsBackEveryDirectory(bool hadPriorOutput)
    {
        foreach (string? dir in new[] { "bin", "obj/Release" })
        {
            Directory.CreateDirectory(Path.Combine(_root, dir)); File.WriteAllText(Path.Combine(_root, dir, "a"), "cached");
        }
        var store = new ArtifactStore(_root); string key = new string('d', 64); store.Save(store.Capture(key, ["bin", "obj/Release"]));
        if (hadPriorOutput)
        {
            File.WriteAllText(Path.Combine(_root, "bin/a"), "prior");
        }
        else
        {
            Directory.Delete(Path.Combine(_root, "bin"), true);
        }

        Directory.Delete(Path.Combine(_root, "obj/Release"), true); File.WriteAllText(Path.Combine(_root, "obj/Release"), "block swap");
        Assert.ThrowsAny<IOException>(() => store.TryRestore(key, ["bin", "obj/Release"], out _));
        if (hadPriorOutput)
        {
            Assert.Equal("prior", File.ReadAllText(Path.Combine(_root, "bin/a")));
        }
        else
        {
            Assert.False(Directory.Exists(Path.Combine(_root, "bin")));
        }

        Assert.Equal("block swap", File.ReadAllText(Path.Combine(_root, "obj/Release")));
        Assert.Empty(Directory.GetDirectories(_root, "*.stage-*", SearchOption.AllDirectories));
        Assert.Empty(Directory.GetDirectories(_root, "*.backup-*", SearchOption.AllDirectories));
    }
    /// <summary>Performs dispose for the build operation.</summary>
    public void Dispose() => Directory.Delete(_root, true);
}
