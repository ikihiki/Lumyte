using System.Collections.Immutable;
using Lumyte.Build.Execution;
using Lumyte.Build.Hosting;
using Lumyte.Build.Planning;
using Xunit;

namespace Lumyte.Build.IntegrationTests;

/// <summary>SDK-added transitive references inherit their owner, not every branch's removed Browser properties.</summary>
public sealed class BrowserPropertyDiamondRoutingTests
{
    /// <summary>A Browser owner routes the shared Browser variant while another branch removes Browser flags.</summary>
    [Fact]
    public async Task BrowserOwnerSelectsItsInheritedTransitiveVariantAsync()
    {
        string root = Path.Combine(Path.GetTempPath(), "browser-property-diamond-" + Guid.NewGuid().ToString("N"));
        string dotnet = Environment.GetEnvironmentVariable("DOTNET_ROOT") is { Length: > 0 } sdk ? Path.Combine(sdk, "dotnet") : "dotnet";
        Directory.CreateDirectory(root);
        try
        {
            void Write(string name, string content)
            {
                string path = Path.Combine(root, name); Directory.CreateDirectory(Path.GetDirectoryName(path)!); File.WriteAllText(path, content);
            }
            const string Properties = "<PropertyGroup><TargetFramework>net10.0</TargetFramework><UseSharedCompilation>false</UseSharedCompilation></PropertyGroup>";
            Write("Directory.Build.rsp", "-nodeReuse:false\n");
            Write(".gitignore", "artifacts/\n**/bin/\n**/obj/\n");
            Write("App/App.csproj", "<Project Sdk='Microsoft.NET.Sdk'>" + Properties + "<PropertyGroup><OutputType>Exe</OutputType></PropertyGroup><ItemGroup><ProjectReference Include='../Left/Left.csproj'/><ProjectReference Include='../Right/Right.csproj'/></ItemGroup></Project>");
            Write("Left/Left.csproj", "<Project Sdk='Microsoft.NET.Sdk'>" + Properties + "<ItemGroup><ProjectReference Include='../Shared/Shared.csproj'/></ItemGroup></Project>");
            Write("Right/Right.csproj", "<Project Sdk='Microsoft.NET.Sdk'>" + Properties + "<ItemGroup><ProjectReference Include='../Shared/Shared.csproj' GlobalPropertiesToRemove='LumyteParleyBrowser;LumyteBuildParleyNative;LumyteDocumentationSvgWasm'/></ItemGroup></Project>");
            Write("Shared/Shared.csproj", "<Project Sdk='Microsoft.NET.Sdk'>" + Properties + "<PropertyGroup Condition=\"'$(LumyteParleyBrowser)' == 'true'\"><DefineConstants>$(DefineConstants);BROWSER</DefineConstants></PropertyGroup></Project>");
            Write("App/Program.cs", "System.Console.WriteLine(SharedApi.BrowserOnly());");
            Write("Left/Api.cs", "public static class LeftApi { public static int Answer() => SharedApi.BrowserOnly(); }");
            Write("Right/Api.cs", "public static class RightApi { public static int Answer() => SharedApi.NativeOnly(); }");
            Write("Shared/Api.cs", "public static class SharedApi {\n#if BROWSER\npublic static int BrowserOnly() => 42;\n#else\npublic static int NativeOnly() => 43;\n#endif\n}");
            string[] projects = ["App/App.csproj", "Left/Left.csproj", "Right/Right.csproj", "Shared/Shared.csproj"];
            Write("Module.slnx", "<Solution><Properties Name='Lumyte.Module'><Property Name='Id' Value='fixture'/><Property Name='SchemaVersion' Value='1'/></Properties>" + string.Join("", projects.Select(path => "<Project Path='" + path + "'/>")) + "</Solution>");
            await ProcessRunner.RunAsync("git", ["init", "-q"], root, default);
            await ProcessRunner.RunAsync("git", ["add", "."], root, default);
            await ProcessRunner.RunAsync("git", ["-c", "user.name=Fixture", "-c", "user.email=f@example.invalid", "commit", "-qm", "Browser diamond"], root, default);
            var source = new GitBuildSource(root);
            BuildPlan plan = await new BuildPlanner(root, dotnet, source).CreateAsync(new("HEAD", "HEAD", true, MissingArtifactPolicy.BuildMissing)
            {
                BuildAll = true,
                Roots = [projects[0]],
                IsolateVariantOutputs = true,
                Properties = ImmutableDictionary<string, string>.Empty.Add("LumyteSamplePlatform", "Browser").Add("LumyteParleyBrowser", "true")
                    .Add("LumyteBuildParleyNative", "false").Add("LumyteDocumentationSvgWasm", "true")
            }, default);
            Assert.Equal(2, plan.Actions.Count(action => action.ProjectPath == "Shared/Shared.csproj"));
            var executor = new PlanExecutor(root, dotnetPath: dotnet, source: source);
            await executor.ExecuteAsync(plan, plan.Actions.Select(action => action.Id).ToImmutableArray(), default);
            PlannedAction app = Assert.Single(plan.Actions, action => action.ProjectPath == projects[0]);
            Assert.Equal("42", (await ProcessRunner.RunAsync(dotnet, [Path.Combine(root, app.OutputDirectories[0], "App.dll")], root, default)).Trim());
            foreach (PlannedAction action in plan.Actions) { foreach (string directory in action.OutputDirectories) { if (Directory.Exists(Path.Combine(root, directory))) { Directory.Delete(Path.Combine(root, directory), true); } } }
            await executor.ExecuteAsync(plan, plan.Actions.Select(action => action.Id).ToImmutableArray(), default);
            Assert.Equal("42", (await ProcessRunner.RunAsync(dotnet, [Path.Combine(root, app.OutputDirectories[0], "App.dll")], root, default)).Trim());
        }
        finally { Directory.Delete(root, true); }
    }
}
