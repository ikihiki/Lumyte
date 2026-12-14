using Xunit;

namespace Lumyte.Build.Tests;

/// <summary>Checks image builders verify existing workloads instead of reinstalling them.</summary>
public sealed class PreinstalledWorkloadTests
{
    /// <summary>Only an exact installed workload set permits publication without installation.</summary>
    /// <param name="installed">Whether wasm-tools is listed.</param>
    /// <param name="actual">The SDK-reported workload set.</param>
    /// <param name="success">Whether publication is allowed.</param>
    /// <returns>The completed workload contract.</returns>
    [Theory]
    [InlineData(true, "10.0.403", true)]
    [InlineData(false, "10.0.403", false)]
    [InlineData(true, "10.0.999", false)]
    [Trait("Execution", "Integration")]
    public async Task PreinstalledWorkloadsFailClosedAsync(bool installed, string actual, bool success)
    {
        using var fixture = new BuildFixture();
        File.WriteAllText(Path.Combine(fixture.Root, "global.json"), "{\"sdk\":{\"version\":\"10.0.403\"}}");
        string project = Path.Combine(fixture.Root, "Browser.Sample.csproj");
        File.WriteAllText(project, "<Project />");
        fixture.Environment["LUMYTE_PREINSTALLED_WASM_VERSION"] = "10.0.403";
        fixture.Environment["LUMYTE_TEST_WORKLOAD_VERSION"] = actual;
        fixture.Environment["LUMYTE_TEST_WASM_INSTALLED"] = installed ? "1" : "0";
        BuildFixture.ProcessResult result = await fixture.RunAsync("Publish", "--project", project, "--dotnet-path", fixture.DotnetTool);
        Assert.Equal(success, result.ExitCode == 0);
        string[][] commands = fixture.Records("dotnet").Select(record => record.GetProperty("arguments").EnumerateArray().Select(value => value.GetString()!).ToArray()).ToArray();
        Assert.DoesNotContain(commands, arguments => arguments.Contains("install", StringComparer.Ordinal));
        Assert.Equal(success, commands.Any(arguments => arguments[0] == "publish"));
        Assert.Contains(commands, arguments => arguments.SequenceEqual(["workload", "--version"]));
        Assert.Contains(commands, arguments => arguments.SequenceEqual(["workload", "list"]));
    }
}
