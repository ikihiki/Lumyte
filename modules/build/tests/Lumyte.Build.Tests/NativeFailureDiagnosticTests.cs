using Lumyte.Build.Native;
using Xunit;

namespace Lumyte.Build.Tests;

/// <summary>Failure diagnosis must never disclose tool output or declared secrets.</summary>
public sealed class NativeFailureDiagnosticTests
{
    /// <summary>Reports a bounded advisory label while suppressing stdout and stderr plaintext.</summary>
    [Theory]
    [InlineData("HTTPError: secret", "network-or-http")]
    [InlineData("ModuleNotFoundError: secret", "python-module-missing")]
    [InlineData("cannot open shared object file secret", "dynamic-library-load")]
    [InlineData("SHA-256 mismatch secret", "source-integrity")]
    [InlineData("Host C SDK unavailable secret", "host-c-sdk")]
    [InlineData("FileNotFoundError: secret", "file-or-tool-missing")]
    [InlineData("CalledProcessError: secret", "child-process")]
    [InlineData("arbitrary secret", "unclassified")]
    public async Task FixedCategoryNeverIncludesToolOutputAsync(string diagnostic, string category)
    {
        if (OperatingSystem.IsWindows()) { return; }
        string root = Path.Combine(Path.GetTempPath(), "native-failure-" + Guid.NewGuid().ToString("N"));
        Directory.CreateDirectory(root);
        try
        {
            string tool = Path.Combine(root, "tool.sh");
            File.WriteAllText(tool, "#!/bin/sh\nprintf '%s' \"" + diagnostic + "\" >&2\nprintf private-output\nexit 1\n");
            InvalidOperationException error = await Assert.ThrowsAsync<InvalidOperationException>(() =>
                NativeProcess.RunAsync("/bin/sh", [tool], root));
            Assert.Contains("Diagnostic category: " + category, error.Message);
            Assert.DoesNotContain("secret", error.ToString());
            Assert.DoesNotContain("private-output", error.ToString());
        }
        finally { Directory.Delete(root, true); }
    }
}
