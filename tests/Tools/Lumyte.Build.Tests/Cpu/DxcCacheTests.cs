using Xunit;

namespace Lumyte.Build.Tests;

/// <summary>Deterministic installed-DXC integrity and provenance contracts.</summary>
public sealed partial class DxcCacheTests
{
    /// <summary>Only a complete, matching, unmodified installation can hit.</summary>
    /// <param name="mutation">The invalidation under test.</param>
    [Theory]
    [InlineData("none")]
    [InlineData("missing-manifest")]
    [InlineData("corrupt-manifest")]
    [InlineData("missing-library")]
    [InlineData("corrupt-library")]
    [InlineData("empty-library")]
    [InlineData("missing-license")]
    [InlineData("changed-commit")]
    [InlineData("changed-compiler")]
    [InlineData("changed-flags")]
    [InlineData("changed-abi")]
    [InlineData("changed-helper")]
    public void InstalledCacheRequiresMatchingProvenanceAndHashes(string mutation)
    {
        string root = Path.Combine(Path.GetTempPath(), "lumyte-dxc-" + Guid.NewGuid().ToString("N"));
        Directory.CreateDirectory(Path.Combine(root, "lib"));
        try
        {
            string[] files = ["lib/libdxcompiler.so", "lib/libdxil.so", "LICENSE.TXT"];
            foreach (string file in files)
            {
                File.WriteAllText(Path.Combine(root, file), "fixture: " + file);
            }

            var inputs = new Dictionary<string, string>
            {
                ["commit"] = "pinned",
                ["compiler"] = "compiler hash",
                ["flags"] = "release",
                ["abi"] = "package closure",
                ["helper"] = "helper hash",
            };
            DxcCache.Publish(root, inputs);
            Assert.True(DxcCache.Verify(root, DxcCache.Fingerprint(inputs)));
            switch (mutation)
            {
                case "missing-manifest": File.Delete(Path.Combine(root, "provenance.json")); break;
                case "corrupt-manifest": File.WriteAllText(Path.Combine(root, "provenance.json"), "{broken"); break;
                case "missing-library": File.Delete(Path.Combine(root, files[0])); break;
                case "corrupt-library": File.WriteAllText(Path.Combine(root, files[1]), "wrong bytes"); break;
                case "empty-library": File.WriteAllText(Path.Combine(root, files[1]), string.Empty); break;
                case "missing-license": File.Delete(Path.Combine(root, files[2])); break;
                default:
                    if (mutation.StartsWith("changed-", StringComparison.Ordinal))
                    {
                        inputs[mutation[8..]] += " changed";
                    }

                    break;
            }

            Assert.Equal(mutation == "none", DxcCache.Verify(root, DxcCache.Fingerprint(inputs)));

            // Reinstall after every miss must recover, rather than accepting stale state.
            if (mutation != "none")
            {
                foreach (string file in files)
                {
                    File.WriteAllText(Path.Combine(root, file), "rebuilt: " + file);
                }

                DxcCache.Publish(root, inputs);
                Assert.True(DxcCache.Verify(root, DxcCache.Fingerprint(inputs)));
            }
        }
        finally
        {
            Directory.Delete(root, recursive: true);
        }
    }

    /// <summary>Input order does not affect an exact cache identity.</summary>
    [Fact]
    public void InputFingerprintIsCanonical()
    {
        var first = new Dictionary<string, string> { ["a"] = "1", ["b"] = "2" };
        var second = new Dictionary<string, string> { ["b"] = "2", ["a"] = "1" };
        Assert.Equal(DxcCache.Fingerprint(first), DxcCache.Fingerprint(second));
    }
}
