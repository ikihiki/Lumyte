using Lumyte.UI.Application.WebView.Cef;
using Xunit;

namespace Lumyte.UI.WebView.Tests;

/// <summary>Real IPC child failures must not escape into a UI owner.</summary>
[Trait("Execution", "Integration")]
public sealed partial class HelperIsolationTests
{
    private static CefHelperSession Create(string? executable) => new(new("https://example.test/"), new(1048576), () => { }, new() { HelperExecutablePath = executable, StartupTimeout = TimeSpan.FromSeconds(2), NavigationTimeout = TimeSpan.FromMilliseconds(400) });

    private static string CopyHelper(string mode)
    {
        string source = Path.Combine(AppContext.BaseDirectory, "Helper");
        Assert.True(!OperatingSystem.IsLinux() || File.Exists(Path.Combine(source, "lumyte-cef-supervisor")), "Publish the engine-free helper with the test.");
        string target = Path.Combine(Path.GetTempPath(), "lumyte-helper-" + Guid.NewGuid().ToString("N"));
        Directory.CreateDirectory(target);
        foreach (string file in Directory.GetFiles(source))
        {
            File.Copy(file, Path.Combine(target, Path.GetFileName(file)));
        }

        string extension = OperatingSystem.IsWindows() ? ".exe" : string.Empty;
        string executable = Path.Combine(target, "fake-" + mode + extension);
        File.Copy(Path.Combine(source, "Lumyte.Documentation.Runner.Helper" + extension), executable);
        return executable;
    }

    private static async Task WaitAsync(Func<bool> ready)
    {
        using var deadline = new CancellationTokenSource(TimeSpan.FromSeconds(5));
        while (!ready())
        {
            await Task.Delay(10, deadline.Token);
        }
    }
}
