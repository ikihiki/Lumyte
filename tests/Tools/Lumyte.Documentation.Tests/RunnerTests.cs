using System.Diagnostics;
using System.Text.RegularExpressions;
using System.Xml.Linq;
using Lumyte.Documentation.Examples;
using Xunit;

namespace Lumyte.Documentation.Tests;

/// <summary>Exercises the real single-project command line, not a second launcher catalog.</summary>
[Trait("Execution", "Integration")]
public sealed class RunnerTests
{
    /// <summary>The list contains both native and browser document identities without duplicates.</summary>
    /// <returns>The asynchronous test execution.</returns>
    [Fact]
    public async Task ListMatchesGeneratedCatalogAsync()
    {
        (int code, string output, string error) = await RunAsync("--list");
        Assert.Equal(0, code);
        Assert.Empty(error);
        string[] ids = output.Split(['\r', '\n'], StringSplitOptions.RemoveEmptyEntries);
        Assert.Equal(SampleProgramCatalog.Keys, ids);
        Assert.Equal(62, ids.Length);
        Assert.Equal(ids.Length, ids.Distinct(StringComparer.Ordinal).Count());
        Assert.Contains("features/ui/data-grid.md#workflow", ids);
        Assert.Contains("features/maps/browser.md#workflow", ids);
        Assert.Contains("features/signals/README.md#counter", ids);
    }

    /// <summary>Malformed and unknown selections fail rather than executing an arbitrary example.</summary>
    /// <param name="arguments">The invalid command-line arguments.</param>
    /// <returns>The asynchronous test execution.</returns>
    [Theory]
    [InlineData]
    [InlineData("--id")]
    [InlineData("--id", "unknown")]
    [InlineData("--sample", "features/mathematics/README.md#public-api")]
    public async Task InvalidSelectionFailsAsync(params string[] arguments)
    {
        (int code, _, string error) = await RunAsync(arguments);
        Assert.Equal(1, code);
        Assert.Contains("Usage:", error, StringComparison.Ordinal);
    }

    /// <summary>The documented body executes via its stable identity in a normal managed process.</summary>
    /// <returns>The asynchronous test execution.</returns>
    [Fact]
    public async Task NativeDocumentRunsByIdAsync()
    {
        (int code, _, string error) = await RunAsync("--id", "features/mathematics/README.md#public-api");
        Assert.Empty(error);
        Assert.Equal(0, code);
    }

    /// <summary>Browser-only examples cannot report a false successful headless verification.</summary>
    /// <returns>The asynchronous test execution.</returns>
    [Fact]
    public async Task BrowserOnlyVerificationFailsAsync()
    {
        (int code, _, string error) = await RunAsync("--id", "features/maps/browser.md#workflow", "--verify");
        Assert.Equal(1, code);
        Assert.Contains("must run in Browser", error, StringComparison.Ordinal);
    }

    /// <summary>Build scenarios and the checked-in sample index must use actual generated IDs.</summary>
    [Fact]
    public void BuildAndGuideIdsAreRegistered()
    {
        DirectoryInfo? root = new(AppContext.BaseDirectory);
        while (root is not null && !File.Exists(Path.Combine(root.FullName, "Lumyte.slnx")))
        {
            root = root.Parent;
        }

        Assert.NotNull(root);
        var solution = XDocument.Load(Path.Combine(root.FullName, "Lumyte.slnx"));
        string? sampleProject = Assert.Single(
            solution.Descendants("Project").Select(project => (string?)project.Attribute("Path")),
            path => path is not null && path.StartsWith("samples/", StringComparison.Ordinal));
        Assert.Equal("samples/Lumyte.Documentation.Runner/Lumyte.Documentation.Runner.csproj", sampleProject);
        foreach (string file in new[] { "build/Build.Samples.cs", "build/Build.UI.cs", "build/Build.Validation.cs", "docs/samples.md" })
        {
            MatchCollection ids = Regex.Matches(File.ReadAllText(Path.Combine(root.FullName, file)), @"features/[A-Za-z0-9/.-]+\.md#[a-z0-9-]+");
            Assert.NotEmpty(ids);
            foreach (Match id in ids)
            {
                Assert.Contains(id.Value, SampleProgramCatalog.Keys);
            }
        }
    }

    private static async Task<(int Code, string Output, string Error)> RunAsync(params string[] arguments)
    {
        var start = new ProcessStartInfo(Environment.GetEnvironmentVariable("DOTNET_HOST_PATH") ?? "dotnet")
        {
            RedirectStandardOutput = true,
            RedirectStandardError = true,
            UseShellExecute = false,
        };
        start.ArgumentList.Add(typeof(SampleProgramCatalog).Assembly.Location);
        foreach (string argument in arguments)
        {
            start.ArgumentList.Add(argument);
        }

        using Process process = Process.Start(start)!;
        Task<string> output = process.StandardOutput.ReadToEndAsync();
        Task<string> error = process.StandardError.ReadToEndAsync();
        using var deadline = new CancellationTokenSource(TimeSpan.FromSeconds(60));
        try
        {
            await process.WaitForExitAsync(deadline.Token);
        }
        catch
        {
            process.Kill(entireProcessTree: true);
            await process.WaitForExitAsync();
            throw;
        }

        return (process.ExitCode, await output, await error);
    }
}
