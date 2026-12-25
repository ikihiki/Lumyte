using System.Collections.Immutable;
using Lumyte.Build.Execution;
using Lumyte.Build.Planning;
using Xunit;

namespace Lumyte.Build.IntegrationTests;

/// <summary>Exercises persistent, independent managed artifacts with the real SDK worker.</summary>
public sealed class FullBuildCacheIntegrationTests
{
    /// <summary>Changing one project does not recompile its independent sibling after an executor restart.</summary>
    [Fact]
    public async Task IndependentDllSurvivesAnotherRootChangeAsync()
    {
        string root = Path.Combine(Path.GetTempPath(), "full-build-cache-" + Guid.NewGuid().ToString("N"));
        Directory.CreateDirectory(root);
        try
        {
            foreach (string name in new[] { "A", "B" })
            {
                Directory.CreateDirectory(Path.Combine(root, name));
                File.WriteAllText(Path.Combine(root, name, name + ".csproj"), "<Project Sdk='Microsoft.NET.Sdk'><PropertyGroup><TargetFramework>net10.0</TargetFramework></PropertyGroup></Project>");
                File.WriteAllText(Path.Combine(root, name, "Class.cs"), "public class " + name + " {}");
            }
            string dotnet = Environment.GetEnvironmentVariable("DOTNET_ROOT") is { Length: > 0 } sdk ? Path.Combine(sdk, "dotnet") : "dotnet";
            BuildPlan Plan()
            {
                ImmutableArray<InputFile> inputs = Fingerprint.Capture(root, ["A/A.csproj", "A/Class.cs", "B/B.csproj", "B/Class.cs"]);
                var actions = new[] { "A", "B" }.Select(name => new PlannedAction(name, ActionKind.Build, name + "/" + name + ".csproj", "Release",
                    Fingerprint.Compute(inputs.Where(input => input.Path.StartsWith(name + "/", StringComparison.Ordinal))), [], [])
                { OutputDirectories = [name + "/bin/Release", name + "/obj/Release"] }).ToImmutableArray();
                return new(1, "base", "head", Fingerprint.Compute(inputs), actions) { Inputs = inputs };
            }
            var first = new CountingWorker(new MSBuildWorker(root, dotnet));
            await new PlanExecutor(root, dotnetPath: dotnet, worker: first).ExecuteAsync(Plan(), ["A", "B"], default);
            Assert.Equal(new[] { "A", "B" }, first.Executed);
            foreach (string name in new[] { "A", "B" })
            {
                Directory.Delete(Path.Combine(root, name, "bin"), true);
                Directory.Delete(Path.Combine(root, name, "obj"), true);
            }
            File.WriteAllText(Path.Combine(root, "A/Class.cs"), "public class A { public int Value => 2; }");
            var second = new CountingWorker(new MSBuildWorker(root, dotnet));
            await new PlanExecutor(root, dotnetPath: dotnet, worker: second).ExecuteAsync(Plan(), ["A", "B"], default);
            Assert.Equal("A", Assert.Single(second.Executed));
            Assert.True(File.Exists(Path.Combine(root, "B/bin/Release/net10.0/B.dll")));
            Directory.Delete(Path.Combine(root, "B/bin"), true);
            BuildPlan missing = Plan();
            missing = missing with
            {
                MissingArtifacts = MissingArtifactPolicy.RequirePrebuilt,
                Actions = missing.Actions.Select(action => action.Id == "B" ? action with { Affected = false, InputKey = Fingerprint.Hash("missing-prepared-key") } : action).ToImmutableArray()
            };
            await Assert.ThrowsAsync<InvalidOperationException>(() => new PlanExecutor(root, dotnetPath: dotnet, worker: second).ExecuteAsync(missing, ["B"], default));
            Assert.Equal("A", Assert.Single(second.Executed));
        }
        finally { Directory.Delete(root, true); }
    }

    private sealed class CountingWorker(IBuildActionWorker inner) : IBuildActionWorker
    {
        public List<string> Executed { get; } = [];
        public Task ExecuteAsync(BuildPlan plan, PlannedAction action, CancellationToken token)
        {
            Executed.Add(action.Id);
            return inner.ExecuteAsync(plan, action, token);
        }
    }
}
