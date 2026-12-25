using System.Diagnostics;
using Xunit;

namespace Lumyte.Build.IntegrationTests;

/// <summary>Checks that the executable site entry delegates Browser compilation to the shared coordinator.</summary>
public sealed class SitePublishEntryIntegrationTests
{
    /// <summary>Forwards a real executable invocation to Fallout and propagates its failure without generating a site.</summary>
    [SitePublishHookFact]
    public async Task BrowserPublicationUsesCachedCoordinatorAsync()
    {
        if (OperatingSystem.IsWindows()) { throw new PlatformNotSupportedException("This process fixture requires POSIX."); }
        using var fixture = new GenerationHookFixture();
        string tool = fixture.RequireFile("LUMYTE_TEST_SITE_TOOL", fixture.Repository + "/tools/docs/Lumyte.Documentation.Site/bin/Release/net10.0/Lumyte.Documentation.Site.dll");
        string bin = Path.Combine(fixture.Root, "fake-bin");
        Directory.CreateDirectory(bin);
        string arguments = Path.Combine(fixture.Root, "arguments");
        string command = Path.Combine(bin, "dotnet");
        await File.WriteAllTextAsync(command, "#!/bin/sh\nprintf '%s\\n' \"$@\" > '" + arguments + "'\nexit 37\n");
        File.SetUnixFileMode(command, UnixFileMode.UserRead | UnixFileMode.UserWrite | UnixFileMode.UserExecute);
        string dotnet = Path.Combine(Environment.GetEnvironmentVariable("DOTNET_ROOT")!, "dotnet");
        var start = new ProcessStartInfo(dotnet) { WorkingDirectory = fixture.Root, UseShellExecute = false, RedirectStandardOutput = true, RedirectStandardError = true };
        foreach (string argument in new[] { tool, "--root", fixture.Root, "--commit", "fixture", "--publish-browser" }) { start.ArgumentList.Add(argument); }
        start.Environment["DOTNET_HOST_PATH"] = command;
        using Process process = Process.Start(start)!;
        Task<string> stdout = process.StandardOutput.ReadToEndAsync();
        Task<string> stderr = process.StandardError.ReadToEndAsync();
        using var timeout = new CancellationTokenSource(TimeSpan.FromMinutes(1));
        try { await process.WaitForExitAsync(timeout.Token); }
        catch { if (!process.HasExited) { process.Kill(true); await process.WaitForExitAsync(); } throw; }
        Assert.True(process.ExitCode == 37, await stdout + await stderr);
        Assert.Equal(new[] { "run", "--project", Path.Combine(fixture.Root, "build"), "-c", "Release", "--", "--target", "Publish", "--output", Path.Combine(fixture.Root, "artifacts/documentation-browser") }, await File.ReadAllLinesAsync(arguments));
        Assert.False(Directory.Exists(Path.Combine(fixture.Root, "artifacts/documentation-site")));
    }
}

/// <summary>Requires the real prepared site executable and a POSIX process fixture.</summary>
public sealed class SitePublishHookFactAttribute : FactAttribute
{
    /// <summary>Enables the executable boundary only with explicit tool integration opt-in.</summary>
    public SitePublishHookFactAttribute()
    {
        if (OperatingSystem.IsWindows() || Environment.GetEnvironmentVariable("LUMYTE_RUN_GENERATION_HOOK_TESTS") != "1")
        { Skip = "Requires POSIX, prepared tools, and LUMYTE_RUN_GENERATION_HOOK_TESTS=1."; }
    }
}
