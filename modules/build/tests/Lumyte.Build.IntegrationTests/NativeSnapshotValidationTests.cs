using System.Text.Json;
using Lumyte.Build.Execution;
using Xunit;

namespace Lumyte.Build.IntegrationTests;

/// <summary>Checks that declaration transport cannot silently select another project or variant.</summary>
public sealed class NativeSnapshotValidationTests
{
    /// <summary>Invalid snapshot identity is rejected before compiler or tool provisioning.</summary>
    [NativeRunnerFact]
    public async Task MismatchedSnapshotIsRejectedBeforeNativeWorkAsync()
    {
        string root = Path.Combine(Path.GetTempPath(), "native-snapshot-identity-" + Guid.NewGuid().ToString("N"));
        Directory.CreateDirectory(Path.Combine(root, ".fallout"));
        string project = Path.Combine(root, "consumer.proj");
        File.WriteAllText(project, "<Project />");
        try
        {
            foreach (string mismatch in new[] { "schema", "project", "configuration", "runtime" })
            {
                string file = Path.Combine(root, "declarations.json");
                File.WriteAllText(file, JsonSerializer.Serialize(new
                {
                    SchemaVersion = mismatch == "schema" ? 2 : 1,
                    Project = mismatch == "project" ? Path.Combine(root, "other.proj") : project,
                    Configuration = mismatch == "configuration" ? "Debug" : "Release",
                    RuntimeIdentifier = mismatch == "runtime" ? "different-runtime" : System.Runtime.InteropServices.RuntimeInformation.RuntimeIdentifier,
                    HasLinkConsumer = false,
                    Items = Array.Empty<object>(),
                }));
                InvalidOperationException error = await Assert.ThrowsAsync<InvalidOperationException>(() => ProcessRunner.RunAsync(
                    NativeDeclarationFixture.Dotnet,
                    [Environment.GetEnvironmentVariable("LUMYTE_TEST_NATIVE_RUNNER")!, "--root", root, "--repository-root", root,
                     "--target", "Native", "--native-project", project, "--native-declarations-file", file,
                     "--configuration", "Release", "--runtime", System.Runtime.InteropServices.RuntimeInformation.RuntimeIdentifier, "--no-build"],
                    root, default));
                Assert.Contains("Native declaration snapshot", error.Message, StringComparison.Ordinal);
                Assert.DoesNotContain("Execute Build:", error.Message, StringComparison.Ordinal);
                Assert.False(Directory.Exists(Path.Combine(root, "artifacts/build/tools")));
            }
        }
        finally { Directory.Delete(root, true); }
    }
}
