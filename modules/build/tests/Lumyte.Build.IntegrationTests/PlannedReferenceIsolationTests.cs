using System.Collections.Immutable;
using Lumyte.Build.Execution;
using Lumyte.Build.Hosting;
using Lumyte.Build.Planning;
using Xunit;

namespace Lumyte.Build.IntegrationTests;

/// <summary>Checks variant routing for references introduced at evaluation and SDK execution time.</summary>
public sealed class PlannedReferenceIsolationTests
{
    /// <summary>SDK-added transitive project references use the independently planned dependency outputs.</summary>
    [Fact]
    public async Task TransitiveReferencesUseTheirOwnOutputDirectoriesAsync()
    {
        using var fixture = new Fixture();
        fixture.Write("A/A.csproj", Project("<ItemGroup><ProjectReference Include='../B/B.csproj'/></ItemGroup>"));
        fixture.Write("B/B.csproj", Project("<ItemGroup><ProjectReference Include='../deep/C/C.csproj'/></ItemGroup>"));
        fixture.Write("deep/C/C.csproj", Project(""));
        fixture.Write("A/Class.cs", "public class A { public C Value => B.Value; }");
        fixture.Write("B/Class.cs", "public static class B { public static C Value => new C(); }");
        fixture.Write("deep/C/Class.cs", "public class C {}");
        BuildPlan plan = await fixture.BuildAsync(["A/A.csproj", "B/B.csproj", "deep/C/C.csproj"]);
        PlannedAction root = plan.Actions.Single(action => action.ProjectPath == "A/A.csproj");
        Assert.True(File.Exists(Path.Combine(fixture.Root, root.OutputDirectories[0], "A.dll")));
    }

    /// <summary>Metadata on two references to the same project stays scoped to each property variant.</summary>
    [Fact]
    public async Task SameProjectReferenceVariantsKeepTheirOwnPreparedDirectoriesAsync()
    {
        using var fixture = new Fixture();
        fixture.Write("A/A.csproj", Project("""
            <ItemGroup>
              <ProjectReference Include="../B/B.csproj" AdditionalProperties="Flavor=One" ReferenceOutputAssembly="false" />
              <ProjectReference Include="../B/B.csproj" AdditionalProperties="Flavor=Two" ReferenceOutputAssembly="false" />
            </ItemGroup>
            <Target Name="RecordReferenceMetadata" AfterTargets="Build">
              <WriteLinesToFile File="$(OutDir)references.txt" Lines="@(ProjectReference->'%(AdditionalProperties)|%(LumytePreparedOutputDirectory)')" Overwrite="true" />
            </Target>
            """));
        fixture.Write("B/B.csproj", Project(""));
        fixture.Write("A/Class.cs", "public class A {}");
        fixture.Write("B/Class.cs", "public class B {}");
        BuildPlan plan = await fixture.BuildAsync(["A/A.csproj", "B/B.csproj"]);
        PlannedAction root = plan.Actions.Single(action => action.ProjectPath == "A/A.csproj");
        string[] lines = File.ReadAllLines(Path.Combine(fixture.Root, root.OutputDirectories[0], "references.txt"));
        foreach (string flavor in new[] { "One", "Two" })
        {
            PlannedAction dependency = plan.Actions.Single(action => action.ProjectPath == "B/B.csproj" && action.Properties.GetValueOrDefault("Flavor") == flavor);
            string line = Assert.Single(lines, value => value.StartsWith("Flavor=" + flavor + ";", StringComparison.Ordinal));
            Assert.Equal(Path.GetFullPath(dependency.OutputDirectories[0], fixture.Root), line[(line.LastIndexOf('|') + 1)..]);
        }
    }

    private static string Project(string content) => "<Project Sdk='Microsoft.NET.Sdk'><PropertyGroup><TargetFramework>net10.0</TargetFramework></PropertyGroup>" + content + "</Project>";

    private sealed class Fixture : IDisposable
    {
        internal string Root { get; } = Path.Combine(Path.GetTempPath(), "planned-reference-isolation-" + Guid.NewGuid().ToString("N"));
        internal void Write(string relative, string content)
        {
            string path = Path.Combine(Root, relative); Directory.CreateDirectory(Path.GetDirectoryName(path)!); File.WriteAllText(path, content);
        }
        internal async Task<BuildPlan> BuildAsync(string[] projects)
        {
            Write(".gitignore", "artifacts/\n**/bin/\n**/obj/\n");
            Write("Module.slnx", "<Solution><Properties Name='Lumyte.Module'><Property Name='Id' Value='fixture'/><Property Name='SchemaVersion' Value='1'/></Properties>" + string.Join("", projects.Select(path => "<Project Path='" + path + "'/>")) + "</Solution>");
            string dotnet = Environment.GetEnvironmentVariable("DOTNET_ROOT") is { Length: > 0 } sdk ? Path.Combine(sdk, "dotnet") : "dotnet";
            await ProcessRunner.RunAsync("git", ["init", "-q"], Root, default);
            await ProcessRunner.RunAsync("git", ["add", "."], Root, default);
            await ProcessRunner.RunAsync("git", ["-c", "user.name=Fixture", "-c", "user.email=f@example.invalid", "commit", "-qm", "fixture"], Root, default);
            var source = new GitBuildSource(Root);
            BuildPlan plan = await new BuildPlanner(Root, dotnet, source).CreateAsync(new("HEAD", "HEAD", true, MissingArtifactPolicy.BuildMissing)
            { BuildAll = true, Roots = [projects[0]], IsolateVariantOutputs = true }, default);
            await new PlanExecutor(Root, dotnetPath: dotnet, source: source).ExecuteAsync(plan, plan.Actions.Select(action => action.Id).ToImmutableArray(), default);
            return plan;
        }
        public void Dispose() { if (Directory.Exists(Root)) { Directory.Delete(Root, true); } }
    }
}
