using System.Collections.Immutable;
using System.Runtime.InteropServices;
using Lumyte.Build.Execution;
using Lumyte.Build.Hosting;
using Lumyte.Build.Planning;
using Xunit;

namespace Lumyte.Build.IntegrationTests;

/// <summary>Evaluated SDK runtime defaults are worker settings, not inherited reference globals.</summary>
public sealed class DirectReferenceRuntimeIdentityTests
{
    /// <summary>Implicit and explicit root RIDs preserve the planner's exact child identity through build and publish.</summary>
    [Theory]
    [InlineData(false)]
    [InlineData(true)]
    public async Task EvaluatedRuntimeDefaultDoesNotBecomeReferenceGlobalAsync(bool explicitRuntime)
    {
        string root = Path.Combine(Path.GetTempPath(), "direct-reference-runtime-" + Guid.NewGuid().ToString("N"));
        Directory.CreateDirectory(root);
        string dotnet = Environment.GetEnvironmentVariable("DOTNET_ROOT") is { Length: > 0 } sdk ? Path.Combine(sdk, "dotnet") : "dotnet";
        try
        {
            void Write(string name, string content)
            {
                string path = Path.Combine(root, name); Directory.CreateDirectory(Path.GetDirectoryName(path)!); File.WriteAllText(path, content);
            }
            const string Properties = "<PropertyGroup><TargetFramework>net10.0</TargetFramework><UseSharedCompilation>false</UseSharedCompilation></PropertyGroup>";
            string rid = RuntimeInformation.RuntimeIdentifier;
            Write(".gitignore", "artifacts/\n**/bin/\n**/obj/\n");
            Write("Directory.Build.rsp", "-nodeReuse:false\n");
            Write("Root/Root.csproj", "<Project Sdk='Microsoft.NET.Sdk'>" + Properties + "<PropertyGroup><OutputType>Exe</OutputType><RuntimeIdentifier Condition=\"'$(RuntimeIdentifier)' == ''\">" + rid + "</RuntimeIdentifier></PropertyGroup><ItemGroup><ProjectReference Include='../Worlds/Worlds.csproj'/><ProjectReference Include='../Extra/Extra.csproj' AdditionalProperties='Flavor=Other'/></ItemGroup></Project>");
            Write("Worlds/Worlds.csproj", "<Project Sdk='Microsoft.NET.Sdk'>" + Properties + "<ItemGroup><ProjectReference Include='../Shared/Shared.csproj'/></ItemGroup></Project>");
            Write("Extra/Extra.csproj", "<Project Sdk='Microsoft.NET.Sdk'>" + Properties + "<ItemGroup><ProjectReference Include='../Worlds/Worlds.csproj'/></ItemGroup></Project>");
            Write("Shared/Shared.csproj", "<Project Sdk='Microsoft.NET.Sdk'>" + Properties + "</Project>");
            Write("Shared/Shared.cs", "public static class Shared { public static int Answer => 42; }");
            Write("Root/Program.cs", "System.Console.WriteLine(Shared.Answer);");
            Write("Worlds/Worlds.cs", "public static class Worlds { public static int Answer => 42; }");
            Write("Module.slnx", "<Solution><Properties Name='Lumyte.Module'><Property Name='Id' Value='fixture'/><Property Name='SchemaVersion' Value='1'/></Properties><Project Path='Root/Root.csproj'/><Project Path='Worlds/Worlds.csproj'/><Project Path='Extra/Extra.csproj'/><Project Path='Shared/Shared.csproj'/></Solution>");
            await ProcessRunner.RunAsync("git", ["init", "-q"], root, default);
            await ProcessRunner.RunAsync("git", ["add", "."], root, default);
            await ProcessRunner.RunAsync("git", ["-c", "user.name=Fixture", "-c", "user.email=f@example.invalid", "commit", "-qm", "runtime identity fixture"], root, default);
            var source = new GitBuildSource(root);
            BuildPlan plan = await new BuildPlanner(root, dotnet, source).CreateAsync(new("HEAD", "HEAD", true, MissingArtifactPolicy.BuildMissing)
            {
                BuildAll = true,
                Roots = ["Root/Root.csproj"],
                IsolateVariantOutputs = true,
                Runtime = explicitRuntime ? rid : null,
                Properties = ImmutableDictionary<string, string>.Empty.Add("LumyteSamplePlatform", "Browser")
            }, default);
            PlannedAction app = Assert.Single(plan.Actions, action => action.ProjectPath == "Root/Root.csproj");
            PlannedAction child = Assert.Single(plan.Actions, action => action.ProjectPath == "Worlds/Worlds.csproj" && !action.Properties.ContainsKey("Flavor"));
            if (!explicitRuntime)
            {
                Assert.Equal(rid, app.Properties["RuntimeIdentifier"]);
                Assert.DoesNotContain("RuntimeIdentifier=", app.VariantKey);
                Assert.DoesNotContain("RuntimeIdentifier=", child.VariantKey);
            }
            var executor = new PlanExecutor(root, dotnetPath: dotnet, source: source);
            var publication = new PlannedAction("publish:root", ActionKind.Publish, app.ProjectPath, app.VariantKey, Fingerprint.Hash(app.InputKey + "publish"), [app.Id], [])
            { Properties = app.Properties, OutputDirectories = ["artifacts/published"] };
            plan = plan with { Actions = plan.Actions.Add(publication) };
            await executor.ExecuteAsync(plan, plan.Actions.Where(action => action.Kind == ActionKind.Build).Select(action => action.Id).ToImmutableArray(), default);
            await executor.ExecuteAsync(plan, [publication.Id], default);
            Assert.Equal("42", (await ProcessRunner.RunAsync(dotnet, [Path.Combine(root, "artifacts/published/Root.dll")], root, default)).Trim());
            Directory.Delete(Path.Combine(root, "artifacts/published"), true);
            await executor.ExecuteAsync(plan, [publication.Id], default);
            Assert.Equal("42", (await ProcessRunner.RunAsync(dotnet, [Path.Combine(root, "artifacts/published/Root.dll")], root, default)).Trim());
        }
        finally { Directory.Delete(root, true); }
    }
}
