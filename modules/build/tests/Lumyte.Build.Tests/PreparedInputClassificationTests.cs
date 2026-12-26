using System.Collections.Immutable;
using Lumyte.Build.Execution;
using Lumyte.Build.Hosting;
using Lumyte.Build.Planning;
using Xunit;

namespace Lumyte.Build.Tests;

/// <summary>Checks ordinary bootstrap outputs and managed package assets under repository-local caches.</summary>
public sealed class PreparedInputClassificationTests
{
    private static string Dotnet => Environment.GetEnvironmentVariable("DOTNET_HOST_PATH") ?? "dotnet";

    /// <summary>Normal bootstrap bin/obj never become source inputs of the isolated compiler.</summary>
    [Fact]
    public async Task IsolatedCompileAfterConventionalBootstrapDoesNotDuplicateAttributesAsync()
    {
        using var fixture = new ModuleTests.ModuleFixture();
        File.WriteAllText(Path.Combine(fixture.Root, ".gitignore"), "bin/\nobj/\nartifacts/\n");
        File.WriteAllText(Path.Combine(fixture.Root, "Class.cs"), "public class Consumer {} ");
        await InitializeAsync(fixture.Root);
        await ProcessRunner.RunAsync(Dotnet, ["build", "a.csproj", "-c", "Release", "-nologo"], fixture.Root, default);
        var source = new GitBuildSource(fixture.Root);
        BuildPlan plan = await new BuildPlanner(fixture.Root, Dotnet, source).CreateAsync(Request(), default);
        await new PlanExecutor(fixture.Root, dotnetPath: Dotnet, source: source)
            .ExecuteAsync(plan, plan.Actions.Select(action => action.Id).ToImmutableArray(), default);
        Assert.True(File.Exists(Path.Combine(fixture.Root, Assert.Single(plan.Actions).OutputDirectories[0], "a.dll")));
    }

    /// <summary>Declared IL-only DLL inputs remain fingerprinted instead of being mistaken for native producers.</summary>
    [Fact]
    public async Task ManagedPackageContentIsCapturedAndChangesItsKeyAsync()
    {
        using var fixture = new ModuleTests.ModuleFixture();
        const string Asset = "artifacts/packages/adapter.dll";
        Directory.CreateDirectory(Path.Combine(fixture.Root, "artifacts/packages"));
        string asset = Path.Combine(fixture.Root, Asset);
        File.Copy(typeof(IBuildPlanner).Assembly.Location, asset);
        string project = Path.Combine(fixture.Root, "a.csproj");
        File.WriteAllText(project, File.ReadAllText(project).Replace("</Project>", "<ItemGroup><None Include='" + Asset + "' CopyToOutputDirectory='PreserveNewest'/></ItemGroup></Project>", StringComparison.Ordinal));
        File.WriteAllText(Path.Combine(fixture.Root, ".gitignore"), "bin/\nobj/\nartifacts/\n");
        File.WriteAllText(Path.Combine(fixture.Root, "Class.cs"), "public class Consumer {} ");
        await InitializeAsync(fixture.Root);
        var planner = new BuildPlanner(fixture.Root, Dotnet, new GitBuildSource(fixture.Root));
        BuildPlan before = await planner.CreateAsync(Request(), default);
        Assert.Contains(before.Inputs, input => input.Path == Asset && input.ContentHash is not null);
        using (FileStream stream = new(asset, FileMode.Append)) { stream.WriteByte(42); }
        BuildPlan after = await planner.CreateAsync(Request(), default);
        Assert.NotEqual(Assert.Single(before.Actions).InputKey, Assert.Single(after.Actions).InputKey);
    }

    /// <summary>An arbitrary binary still needs an explicitly declared native producer.</summary>
    [Fact]
    public async Task OpaqueNativeDllStillRequiresAProducerAsync()
    {
        using var fixture = new ModuleTests.ModuleFixture();
        Directory.CreateDirectory(Path.Combine(fixture.Root, "artifacts/native"));
        File.WriteAllText(Path.Combine(fixture.Root, "artifacts/native/unknown.dll"), "native fixture");
        string project = Path.Combine(fixture.Root, "a.csproj");
        File.WriteAllText(project, File.ReadAllText(project).Replace("</Project>", "<ItemGroup><None Include='artifacts/native/unknown.dll' CopyToOutputDirectory='PreserveNewest'/></ItemGroup></Project>", StringComparison.Ordinal));
        await InitializeAsync(fixture.Root);
        var planner = new BuildPlanner(fixture.Root, Dotnet, new GitBuildSource(fixture.Root));
        await Assert.ThrowsAsync<NotSupportedException>(() => planner.CreateAsync(Request(), default));
    }

    private static PlanningRequest Request() => new("HEAD", "HEAD", true, MissingArtifactPolicy.BuildMissing) { BuildAll = true, Roots = ["a.csproj"], IsolateVariantOutputs = true };

    private static async Task InitializeAsync(string root)
    {
        await ProcessRunner.RunAsync("git", ["init", "-q"], root, default);
        await ProcessRunner.RunAsync("git", ["add", "."], root, default);
        await ProcessRunner.RunAsync("git", ["-c", "user.name=Fixture", "-c", "user.email=f@example.invalid", "commit", "-qm", "baseline"], root, default);
    }
}
