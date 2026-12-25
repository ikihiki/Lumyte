using System.Collections.Immutable;
using System.Text.Json;
using Lumyte.Build.Execution;
using Lumyte.Build.Hosting;
using Lumyte.Build.Native;
using Lumyte.Build.Planning;
using Xunit;

namespace Lumyte.Build.Tests;

/// <summary>Distinguishes inactive host producers from active unsupported native imports.</summary>
public sealed class HostNativeImportTests
{
    /// <summary>The repository adapter never waives an active platform's producer.</summary>
    [Theory]
    [InlineData(true, false, "build/Targets/CefSupervisor.targets")]
    [InlineData(false, true, "build/Targets/Direct3D12Native.targets")]
    public void HostCoverageContainsOnlyInactiveProducer(bool windows, bool linux, string expected) => Assert.Equal(expected, Assert.Single(HostNativeImports.Get(windows, linux)));

    /// <summary>An imported target is allowed only when the host adapter explicitly declares it inactive.</summary>
    [Theory]
    [InlineData(true)]
    [InlineData(false)]
    public async Task InactiveCoverageDoesNotWaiveActiveImportsAsync(bool inactive)
    {
        using var fixture = new ModuleTests.ModuleFixture();
        const string Import = "build/Targets/Direct3D12Native.targets";
        Directory.CreateDirectory(Path.Combine(fixture.Root, "build/Targets"));
        File.WriteAllText(Path.Combine(fixture.Root, Import), "<Project />");
        string project = Path.Combine(fixture.Root, "a.csproj");
        File.WriteAllText(project, File.ReadAllText(project).Replace("</Project>", "<Import Project='" + Import + "'/></Project>", StringComparison.Ordinal));
        await BuildPlanner.RunAsync("git", fixture.Root, default, "init", "-q");
        await BuildPlanner.RunAsync("git", fixture.Root, default, "add", ".");
        await BuildPlanner.RunAsync("git", fixture.Root, default, "-c", "user.name=Fixture", "-c", "user.email=f@example.invalid", "commit", "-qm", "baseline");
        string dotnet = Environment.GetEnvironmentVariable("DOTNET_HOST_PATH") ?? "dotnet";
        var planner = new BuildPlanner(fixture.Root, dotnet, new GitBuildSource(fixture.Root), new HostAdapter(inactive));
        var request = new PlanningRequest("HEAD", "HEAD", true, MissingArtifactPolicy.BuildMissing) { BuildAll = true, IsolateVariantOutputs = true };
        if (inactive) { Assert.Single((await planner.CreateAsync(request, default)).Actions); }
        else { await Assert.ThrowsAsync<NotSupportedException>(() => planner.CreateAsync(request, default)); }
    }

    /// <summary>Redirected child commands disable persistent MSBuild processes even if the caller requests reuse.</summary>
    [Fact]
    public async Task RedirectedWorkersDisablePersistentBuildServersAsync()
    {
        using var fixture = new ModuleTests.ModuleFixture();
        string dotnet = Environment.GetEnvironmentVariable("DOTNET_HOST_PATH") ?? "dotnet";
        string output = await ProcessRunner.RunAsync(dotnet,
            ["msbuild", "a.csproj", "-nologo", "-getProperty:MSBUILDDISABLENODEREUSE,DOTNET_CLI_USE_MSBUILD_SERVER"],
            fixture.Root, default, new Dictionary<string, string> { ["MSBUILDDISABLENODEREUSE"] = "0", ["DOTNET_CLI_USE_MSBUILD_SERVER"] = "1" });
        using var document = JsonDocument.Parse(output);
        JsonElement properties = document.RootElement.GetProperty("Properties");
        Assert.Equal("1", properties.GetProperty("MSBUILDDISABLENODEREUSE").GetString());
        Assert.Equal("0", properties.GetProperty("DOTNET_CLI_USE_MSBUILD_SERVER").GetString());
    }

    private sealed class HostAdapter(bool inactive) : IProjectBuildAdapter
    {
        public IReadOnlyCollection<string> InactiveHostImports => inactive ? ["build/Targets/Direct3D12Native.targets"] : [];
        public Task<IReadOnlyList<NativeBuildDefinition>> ReadAsync(string evaluationRoot, string project,
            IReadOnlyDictionary<string, string> effectiveProperties, JsonElement evaluation, CancellationToken cancellationToken)
            => Task.FromResult<IReadOnlyList<NativeBuildDefinition>>(ImmutableArray<NativeBuildDefinition>.Empty);
    }
}
