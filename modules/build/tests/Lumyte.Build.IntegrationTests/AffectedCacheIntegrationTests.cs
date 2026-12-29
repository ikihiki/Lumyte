using System.Collections.Immutable;
using Lumyte.Build.Execution;
using Lumyte.Build.Hosting;
using Lumyte.Build.Planning;
using Xunit;

namespace Lumyte.Build.IntegrationTests;

/// <summary>Represents affected cache integration tests for the build engine.</summary>
public sealed class AffectedCacheIntegrationTests
{
    /// <summary>Verifies git plan builds consumers then strictly restores unchanged dependency.</summary>
    [Fact]
    public async Task GitPlanBuildsConsumersThenStrictlyRestoresUnchangedDependencyAsync()
    {
        string root = Path.Combine(Path.GetTempPath(), "lumyte-affected-cache-" + Guid.NewGuid().ToString("N"));
        Directory.CreateDirectory(root);
        string dotnet = Environment.GetEnvironmentVariable("DOTNET_HOST_PATH")
            ?? Path.Combine(Environment.GetEnvironmentVariable("DOTNET_ROOT") ?? Path.GetDirectoryName(Environment.ProcessPath)!, "dotnet");
        try
        {
            File.WriteAllText(Path.Combine(root, ".gitignore"), "**/bin/\n**/obj/\n/artifacts/\n");
            foreach (string name in new[] { "A", "B", "C" })
            {
                string directory = Path.Combine(root, name);
                Directory.CreateDirectory(directory);
                File.WriteAllText(Path.Combine(directory, name + ".csproj"), "<Project Sdk='Microsoft.NET.Sdk'><PropertyGroup><TargetFramework>net10.0</TargetFramework></PropertyGroup>"
                    + (name == "B" ? "<ItemGroup><ProjectReference Include='../A/A.csproj'/></ItemGroup>" : "") + "</Project>");
                File.WriteAllText(Path.Combine(directory, "Class.cs"), name == "B" ? "public class B { public A Create() => new A(); }" : "public class " + name + " { }");
            }
            File.WriteAllText(Path.Combine(root, "Fixture.slnx"), "<Solution><Properties Name='Lumyte.Module'><Property Name='Id' Value='fixture'/><Property Name='SchemaVersion' Value='1'/></Properties><Project Path='A/A.csproj'/><Project Path='B/B.csproj'/><Project Path='C/C.csproj'/></Solution>");
            await GitAsync("init", "-q");
            await CommitAsync("baseline");
            File.AppendAllText(Path.Combine(root, "A/Class.cs"), "\n// changed dependency\n");
            await CommitAsync("change A");
            var planner = new BuildPlanner(root, dotnet, new GitBuildSource(root));
            BuildPlan first = await planner.CreateAsync(new("HEAD~1", "HEAD", false, MissingArtifactPolicy.BuildMissing), default);
            Assert.DoesNotContain(first.Actions, action => action.ProjectPath == "C/C.csproj");
            var worker = new CountingWorker(new MSBuildWorker(root, dotnet));
            var executor = new PlanExecutor(root, dotnetPath: dotnet, worker: worker, source: new GitBuildSource(root));
            await executor.ExecuteAsync(first, BuildIds(first), default);
            Assert.Equal(new[] { "A/A.csproj", "B/B.csproj" }, worker.Executed);
            byte[] expected = File.ReadAllBytes(Path.Combine(root, "A/bin/Release/net10.0/A.dll"));
            File.AppendAllText(Path.Combine(root, "B/Class.cs"), "\n// changed consumer only\n");
            await CommitAsync("change B");
            BuildPlan second = await planner.CreateAsync(new("HEAD~1", "HEAD", false, MissingArtifactPolicy.RequirePrebuilt), default);
            PlannedAction dependency = Assert.Single(second.Actions.Where(action => action.ProjectPath == "A/A.csproj"));
            Assert.False(dependency.Affected);
            Directory.Delete(Path.Combine(root, "A/bin"), true);
            Directory.Delete(Path.Combine(root, "A/obj/Release"), true);
            await executor.ExecuteAsync(second, BuildIds(second), default);
            Assert.Equal(new[] { "A/A.csproj", "B/B.csproj", "B/B.csproj" }, worker.Executed);
            Assert.Equal(expected, File.ReadAllBytes(Path.Combine(root, "A/bin/Release/net10.0/A.dll")));
            Assert.True(File.Exists(Path.Combine(root, "A/obj/Release/net10.0/ref/A.dll")));
            Assert.False(Directory.Exists(Path.Combine(root, "C/bin")));
        }
        finally
        {
            Directory.Delete(root, true);
        }
        async Task GitAsync(params string[] args) => await ProcessRunner.RunAsync("git", args, root, default);
        async Task CommitAsync(string message)
        {
            await GitAsync("add", ".");
            await GitAsync("-c", "user.name=Fixture", "-c", "user.email=fixture@example.invalid", "commit", "-qm", message);
        }
    }

    private static ImmutableArray<string> BuildIds(BuildPlan plan) => plan.Actions.Where(a => a.Kind is ActionKind.Build or ActionKind.Reuse).Select(a => a.Id).ToImmutableArray();

    private sealed class CountingWorker(IBuildActionWorker inner) : IBuildActionWorker
    {
        public List<string> Executed { get; } = [];
        public Task ExecuteAsync(BuildPlan plan, PlannedAction action, CancellationToken cancellationToken)
        {
            Executed.Add(action.ProjectPath);
            return inner.ExecuteAsync(plan, action, cancellationToken);
        }
    }
}
