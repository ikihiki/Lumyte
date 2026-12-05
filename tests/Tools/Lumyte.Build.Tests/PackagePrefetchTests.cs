using Xunit;

namespace Lumyte.Build.Tests;

/// <summary>Checks dependency prefetch performs no product compilation.</summary>
public sealed class PackagePrefetchTests
{
    /// <summary>NuGet restore precedes locked Cargo fetch without builds.</summary>
    /// <returns>The completed orchestration assertion.</returns>
    [Fact]
    [Trait("Execution", "Integration")]
    public async Task RestoresAndFetchesOnlyAsync()
    {
        using var fixture = new BuildFixture();
        string extra = Path.Combine(fixture.Root, "native", "second");
        Directory.CreateDirectory(extra);
        File.WriteAllText(Path.Combine(extra, "Cargo.toml"), "[package]\nname = \"second\"\nversion = \"0.1.0\"\n");
        BuildFixture.ProcessResult result = await fixture.RunAsync("Setup", "--setup-tool", "packages", "--dotnet-path", fixture.DotnetTool, "--cargo", fixture.Cargo, "--rustc", fixture.Rustc);
        Assert.True(result.ExitCode == 0, result.Output + result.Error);
        Assert.Single(fixture.Records("dotnet"));
        Assert.Equal("restore", fixture.Records("dotnet")[0].GetProperty("arguments")[0].GetString());
        Assert.Equal(2, fixture.Records("cargo").Length);
        Assert.All(fixture.Records("cargo"), record =>
        {
            string[] arguments = record.GetProperty("arguments").EnumerateArray().Select(value => value.GetString()!).ToArray();
            Assert.Equal("fetch", arguments[1]);
            Assert.Contains("--locked", arguments);
            Assert.DoesNotContain("build", arguments);
        });
    }

    /// <summary>A no-restore request cannot silently produce an incomplete dependency image.</summary>
    /// <returns>The completed fail-closed check.</returns>
    [Fact]
    [Trait("Execution", "Integration")]
    public async Task RejectsNoRestoreBeforeToolsAsync()
    {
        using var fixture = new BuildFixture();
        BuildFixture.ProcessResult result = await fixture.RunAsync("Setup", "--setup-tool", "packages", "--no-restore", "--dotnet-path", fixture.DotnetTool);
        Assert.NotEqual(0, result.ExitCode);
        Assert.False(File.Exists(Path.Combine(fixture.Log, "dotnet.jsonl")));
        Assert.False(File.Exists(Path.Combine(fixture.Log, "cargo.jsonl")));
    }
}
