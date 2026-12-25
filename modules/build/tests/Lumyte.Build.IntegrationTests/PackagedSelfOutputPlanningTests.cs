using System.Collections.Immutable;
using Lumyte.Build.Execution;
using Lumyte.Build.Hosting;
using Lumyte.Build.Planning;
using Xunit;

namespace Lumyte.Build.IntegrationTests;

/// <summary>Already built analyzer-package projections are outputs, not new source inputs on a later plan.</summary>
public sealed class PackagedSelfOutputPlanningTests
{
    /// <summary>Partial generator outputs do not alter source keys or collide with their producing action.</summary>
    [Theory]
    [InlineData(true)]
    [InlineData(false)]
    public async Task PartialBuildThenFreshPlanPreservesOutputInputSeparationAsync(bool packagedOutput)
    {
        string root = Path.Combine(Path.GetTempPath(), "packaged-self-output-" + Guid.NewGuid().ToString("N"));
        Directory.CreateDirectory(root);
        string dotnet = Environment.GetEnvironmentVariable("DOTNET_ROOT") is { Length: > 0 } sdk ? Path.Combine(sdk, "dotnet") : "dotnet";
        try
        {
            void Write(string path, string text)
            {
                string full = Path.Combine(root, path); Directory.CreateDirectory(Path.GetDirectoryName(full)!); File.WriteAllText(full, text);
            }
            const string Properties = "<PropertyGroup><TargetFramework>net10.0</TargetFramework><UseSharedCompilation>false</UseSharedCompilation></PropertyGroup>";
            Write(".gitignore", "artifacts/\n**/bin/\n**/obj/\n");
            Write("Directory.Build.rsp", "-nodeReuse:false\n");
            Write("App/App.csproj", "<Project Sdk='Microsoft.NET.Sdk'>" + Properties + "<ItemGroup><ProjectReference Include='../Generator/Generator.csproj' ReferenceOutputAssembly='false'/></ItemGroup></Project>");
            Write("App/App.cs", "public class Consumer {}");
            Write("Generator/Generator.csproj", "<Project Sdk='Microsoft.NET.Sdk'>" + Properties + "<PropertyGroup><IncludeBuildOutput>false</IncludeBuildOutput></PropertyGroup><ItemGroup><None Include='$(OutputPath)$(AssemblyName).dll' Pack='" + packagedOutput.ToString().ToLowerInvariant() + "' PackagePath='analyzers/dotnet/cs' Visible='false'/></ItemGroup></Project>");
            Write("Generator/Generator.cs", "public class Generator {}");
            Write("Module.slnx", "<Solution><Properties Name='Lumyte.Module'><Property Name='Id' Value='fixture'/><Property Name='SchemaVersion' Value='1'/></Properties><Project Path='App/App.csproj'/><Project Path='Generator/Generator.csproj'/></Solution>");
            await ProcessRunner.RunAsync("git", ["init", "-q"], root, default);
            await ProcessRunner.RunAsync("git", ["add", "."], root, default);
            await ProcessRunner.RunAsync("git", ["-c", "user.name=Fixture", "-c", "user.email=f@example.invalid", "commit", "-qm", "self-output fixture"], root, default);
            var source = new GitBuildSource(root);
            var planner = new BuildPlanner(root, dotnet, source);
            var request = new PlanningRequest("HEAD", "HEAD", true, MissingArtifactPolicy.BuildMissing)
            { BuildAll = true, Roots = ["App/App.csproj"], IsolateVariantOutputs = true };
            var executor = new PlanExecutor(root, dotnetPath: dotnet, source: source);
            BuildPlan cold = await planner.CreateAsync(request, default);
            PlannedAction generator = Assert.Single(cold.Actions, action => action.ProjectPath == "Generator/Generator.csproj");
            await executor.ExecuteAsync(cold, [generator.Id], default);
            BuildPlan partial = await planner.CreateAsync(request, default);
            string dll = generator.OutputDirectories[0] + "/Generator.dll";
            if (!packagedOutput)
            {
                Assert.Contains(partial.Inputs, input => input.Path == dll);
                InvalidDataException error = await Assert.ThrowsAsync<InvalidDataException>(() => executor.ExecuteAsync(partial, partial.Actions.Select(action => action.Id).ToImmutableArray(), default));
                Assert.Contains("Output directory contains plan inputs", error.Message);
                return;
            }
            Assert.DoesNotContain(partial.Inputs, input => input.Path == dll);
            Assert.Equal(generator.InputKey, Assert.Single(partial.Actions, action => action.ProjectPath == generator.ProjectPath).InputKey);
            await executor.ExecuteAsync(partial, partial.Actions.Select(action => action.Id).ToImmutableArray(), default);
            foreach (PlannedAction action in partial.Actions)
            {
                foreach (string directory in action.OutputDirectories)
                { if (Directory.Exists(Path.Combine(root, directory))) { Directory.Delete(Path.Combine(root, directory), true); } }
            }
            BuildPlan restored = await planner.CreateAsync(request with { MissingArtifacts = MissingArtifactPolicy.RequirePrebuilt }, default);
            await executor.ExecuteAsync(restored with { Actions = restored.Actions.Select(action => action with { Affected = false }).ToImmutableArray() }, restored.Actions.Select(action => action.Id).ToImmutableArray(), default);
            Assert.True(File.Exists(Path.Combine(root, generator.OutputDirectories[0], "Generator.dll")));
        }
        finally { Directory.Delete(root, true); }
    }
}
