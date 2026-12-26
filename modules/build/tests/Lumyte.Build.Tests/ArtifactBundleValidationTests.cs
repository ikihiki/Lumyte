using System.Text.Json;
using Lumyte.Build.Artifacts;
using Xunit;

namespace Lumyte.Build.Tests;

/// <summary>Malformed generic transfers never install consumer entries or outputs.</summary>
public sealed class ArtifactBundleValidationTests
{
    /// <summary>Rejects invalid boundaries, identities, absent payloads, and malformed metadata before import.</summary>
    [Theory]
    [InlineData("path")]
    [InlineData("rid")]
    [InlineData("missing")]
    [InlineData("null-entry")]
    [InlineData("null-path")]
    [InlineData("bad-key")]
    [InlineData("null-metadata")]
    [InlineData("metadata-path")]
    [InlineData("duplicate-key")]
    [InlineData("malformed")]
    public void InvalidTransferDoesNotCreateConsumerCache(string mutation)
    {
        string root = Path.Combine(Path.GetTempPath(), "artifact-boundary-" + Guid.NewGuid().ToString("N"));
        Directory.CreateDirectory(Path.Combine(root, "artifacts/output"));
        try
        {
            File.WriteAllText(Path.Combine(root, "artifacts/output/app.dll"), "compiled");
            string cache = Path.Combine(root, "cache"), bundle = Path.Combine(root, "bundle"), consumer = Path.Combine(root, "consumer");
            string key = new('b', 64), commit = new('a', 40);
            var store = new ArtifactStore(root, cache);
            store.Save(store.Capture(key, ["artifacts/output"]));
            ArtifactBundle.Export(root, cache, bundle, commit, [new ArtifactEntry(key, ["artifacts/output"])]);
            ArtifactBundleManifest manifest = ArtifactBundle.Read(root, bundle, commit);
            manifest = mutation switch
            {
                "path" => manifest with { Entries = [new(key, ["artifacts/../../src"])] },
                "rid" => manifest with { HostRID = "wrong-host" },
                "null-entry" => manifest with { Entries = [null!] },
                "null-path" => manifest with { Entries = [new(key, [null!])] },
                "bad-key" => manifest with { Entries = [new("invalid", ["artifacts/output"])] },
                "null-metadata" => manifest with { Metadata = null! },
                "metadata-path" => manifest with { Metadata = new Dictionary<string, string> { ["../escape"] = new string('d', 64) } },
                "duplicate-key" => manifest with { Entries = [manifest.Entries[0], manifest.Entries[0]] },
                _ => manifest,
            };
            if (mutation == "missing") { Directory.Delete(Path.Combine(bundle, "entries", key), true); }
            File.WriteAllText(Path.Combine(bundle, "manifest.json"), mutation == "malformed" ? "{broken" : JsonSerializer.Serialize(manifest));
            Assert.Throws<InvalidDataException>(() => ArtifactBundle.Import(root, bundle, consumer, commit));
            Assert.False(Directory.Exists(consumer));
            Assert.Equal("compiled", File.ReadAllText(Path.Combine(root, "artifacts/output/app.dll")));
        }
        finally { Directory.Delete(root, true); }
    }
}
