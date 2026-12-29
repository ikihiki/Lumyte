using System.Collections.Immutable;
using System.Runtime.InteropServices;
using Lumyte.Build.Execution;
using Lumyte.Build.Hosting;
using Lumyte.Build.Planning;
using Xunit;

namespace Lumyte.Build.IntegrationTests;

/// <summary>Exercises SDK-added transitive references across runtime and host-tool variants of a real diamond.</summary>
public sealed class PlannedReferenceDiamondRoutingTests
{
    /// <summary>A runtime owner must not confuse its runtime dependency with a host tool's private variant.</summary>
    [Fact]
    public Task RuntimeAndToolDiamondBuildsPublishesAndRunsAsync() => VerifyAsync(nativeAot: false);

    /// <summary>The same routing remains correct through real NativeAOT linking and restored publication execution.</summary>
    [PlatformDistributionFact]
    public Task NativeAotRuntimeAndToolDiamondPublishesAndRunsAsync() => VerifyAsync(nativeAot: true);

    /// <summary>Two genuinely compile-visible variants without SDK item identity remain an explicit ambiguity.</summary>
    [Fact]
    public async Task TwoVisibleAssemblyVariantsRemainAmbiguousAsync()
    {
        using var fixture = new Fixture();
        BuildPlan plan = await fixture.PlanAsync(nativeAot: false, toolOnly: false);
        InvalidOperationException error = await Assert.ThrowsAsync<InvalidOperationException>(() => fixture.BuildAsync(plan));
        Assert.Contains("Ambiguous planned transitive reference", error.Message);
    }

    private static async Task VerifyAsync(bool nativeAot)
    {
        using var fixture = new Fixture();
        BuildPlan plan = await fixture.PlanAsync(nativeAot, toolOnly: true);
        await fixture.BuildAsync(plan);
        PlannedAction root = Assert.Single(plan.Actions, action => action.Kind == ActionKind.Build && action.ProjectPath == "App/App.csproj");
        PlannedAction runtime = Assert.Single(plan.Actions, action => action.Kind == ActionKind.Build && action.ProjectPath == "Shared/Shared.csproj" && action.Properties.GetValueOrDefault("Flavor") == "Runtime");
        PlannedAction tool = Assert.Single(plan.Actions, action => action.Kind == ActionKind.Build && action.ProjectPath == "Tool/Tool.csproj");
        PlannedAction toolShared = Assert.Single(plan.Actions, action => action.Kind == ActionKind.Build && action.ProjectPath == "Shared/Shared.csproj" && action.Properties.GetValueOrDefault("Flavor") == "Tool");
        string[] references = File.ReadAllLines(Path.Combine(fixture.Root, root.OutputDirectories[0], "references.txt"));
        string runtimeReference = Assert.Single(references, line => line.StartsWith(Path.Combine(fixture.Root, "Shared/Shared.csproj") + "|", StringComparison.Ordinal));
        Assert.Contains(Path.GetFullPath(runtime.OutputDirectories[0], fixture.Root), runtimeReference);
        Assert.DoesNotContain(Path.GetFullPath(toolShared.OutputDirectories[0], fixture.Root), runtimeReference);
        Assert.Equal("ToolToken", (await ProcessRunner.RunAsync(fixture.Dotnet, [Path.Combine(fixture.Root, tool.OutputDirectories[0], "Tool.dll")], fixture.Root, default)).Trim());
        await fixture.PublishAsync(plan);
        await VerifyPublicationAsync();
        Directory.Delete(Path.Combine(fixture.Root, "artifacts/published"), true);
        await fixture.BuildAsync(plan);
        await fixture.PublishAsync(plan);
        await VerifyPublicationAsync();

        async Task VerifyPublicationAsync()
        {
            string executable = Path.Combine(fixture.Root, "artifacts/published", nativeAot ? "App" + (OperatingSystem.IsWindows() ? ".exe" : "") : "App.dll");
            string output = nativeAot
                ? await ProcessRunner.RunAsync(executable, [], fixture.Root, default)
                : await ProcessRunner.RunAsync(fixture.Dotnet, [executable], fixture.Root, default);
            Assert.Equal("42", output.Trim());
        }
    }

    private sealed class Fixture : IDisposable
    {
        internal string Root { get; } = Path.Combine(Path.GetTempPath(), "planned-reference-diamond-" + Guid.NewGuid().ToString("N"));
        internal string Dotnet => Environment.GetEnvironmentVariable("DOTNET_ROOT") is { Length: > 0 } sdk ? Path.Combine(sdk, "dotnet") : "dotnet";
        private GitBuildSource? _source;
        internal async Task<BuildPlan> PlanAsync(bool nativeAot, bool toolOnly)
        {
            void Write(string path, string content)
            {
                string file = Path.Combine(Root, path); Directory.CreateDirectory(Path.GetDirectoryName(file)!); File.WriteAllText(file, content);
            }
            const string Properties = "<PropertyGroup><TargetFramework>net10.0</TargetFramework></PropertyGroup>";
            Write(".gitignore", "artifacts/\n**/bin/\n**/obj/\n");
            Write("Directory.Build.rsp", "-nodeReuse:false\n");
            Write("App/App.csproj", "<Project Sdk='Microsoft.NET.Sdk'>" + Properties + """
                <PropertyGroup><OutputType>Exe</OutputType><InvariantGlobalization>true</InvariantGlobalization></PropertyGroup>
                <ItemGroup><ProjectReference Include="../Runtime/Runtime.csproj" />
                """ + "<ProjectReference Include='../Tool/Tool.csproj' " + (toolOnly ? "ReferenceOutputAssembly='false' " : "") + "PrivateAssets='all' GlobalPropertiesToRemove='PublishAot;PublishTrimmed;SelfContained;RuntimeIdentifier' AdditionalProperties='Flavor=Tool' /></ItemGroup>" + """
                <Target Name="RecordReferenceRouting" AfterTargets="ResolveLumytePlannedTransitiveReferences">
                  <WriteLinesToFile File="$(OutDir)references.txt" Lines="@(ProjectReference->'%(FullPath)|%(LumytePreparedOutputDirectory)|%(ReferenceOutputAssembly)')" Overwrite="true" />
                </Target>
                </Project>
                """);
            Write("Runtime/Runtime.csproj", "<Project Sdk='Microsoft.NET.Sdk'>" + Properties + "<ItemGroup><ProjectReference Include='../Shared/Shared.csproj' AdditionalProperties='Flavor=Runtime'/></ItemGroup></Project>");
            Write("Tool/Tool.csproj", "<Project Sdk='Microsoft.NET.Sdk'>" + Properties + "<PropertyGroup><OutputType>Exe</OutputType><ShouldBeValidatedAsExecutableReference>false</ShouldBeValidatedAsExecutableReference></PropertyGroup><ItemGroup><ProjectReference Include='../Shared/Shared.csproj'/></ItemGroup></Project>");
            Write("Shared/Shared.csproj", "<Project Sdk='Microsoft.NET.Sdk'>" + Properties + "<PropertyGroup Condition=\"'$(Flavor)' == 'Runtime'\"><DefineConstants>$(DefineConstants);RUNTIME</DefineConstants></PropertyGroup></Project>");
            Write("App/Program.cs", "Shared.RuntimeToken token = RuntimeApi.Create(); System.Console.WriteLine(token.Answer);");
            Write("Runtime/RuntimeApi.cs", "public static class RuntimeApi { public static Shared.RuntimeToken Create() => new(); }");
            Write("Tool/Program.cs", "var token = new Shared.ToolToken(); System.Console.WriteLine(token.GetType().Name);");
            Write("Shared/Types.cs", "#if RUNTIME\nnamespace Shared { public sealed class RuntimeToken { public int Answer => 42; } }\n#else\nnamespace Shared { public sealed class ToolToken {} }\n#endif\n");
            string[] projects = ["App/App.csproj", "Runtime/Runtime.csproj", "Tool/Tool.csproj", "Shared/Shared.csproj"];
            Write("Module.slnx", "<Solution><Properties Name='Lumyte.Module'><Property Name='Id' Value='fixture'/><Property Name='SchemaVersion' Value='1'/></Properties>" + string.Join("", projects.Select(path => "<Project Path='" + path + "'/>")) + "</Solution>");
            await ProcessRunner.RunAsync("git", ["init", "-q"], Root, default);
            await ProcessRunner.RunAsync("git", ["add", "."], Root, default);
            await ProcessRunner.RunAsync("git", ["-c", "user.name=Fixture", "-c", "user.email=f@example.invalid", "commit", "-qm", "diamond fixture"], Root, default);
            _source = new GitBuildSource(Root);
            BuildPlan plan = await new BuildPlanner(Root, Dotnet, _source).CreateAsync(new("HEAD", "HEAD", true, MissingArtifactPolicy.BuildMissing)
            {
                BuildAll = true,
                Roots = [projects[0]],
                IsolateVariantOutputs = true,
                Runtime = nativeAot ? RuntimeInformation.RuntimeIdentifier : null,
                Properties = ImmutableDictionary<string, string>.Empty.Add("PublishAot", nativeAot ? "true" : "false")
            }, default);
            PlannedAction root = Assert.Single(plan.Actions, action => action.Kind == ActionKind.Build && action.ProjectPath == projects[0]);
            var publication = new PlannedAction("publish:fixture", ActionKind.Publish, root.ProjectPath, root.VariantKey, Fingerprint.Hash(root.InputKey + "publication"), [root.Id], [])
            { Properties = root.Properties, OutputDirectories = ["artifacts/published"] };
            return plan with { Actions = plan.Actions.Add(publication) };
        }
        internal Task BuildAsync(BuildPlan plan) => new PlanExecutor(Root, dotnetPath: Dotnet, source: _source)
            .ExecuteAsync(plan, plan.Actions.Where(action => action.Kind == ActionKind.Build).Select(action => action.Id).ToImmutableArray(), default);
        internal Task PublishAsync(BuildPlan plan) => new PlanExecutor(Root, dotnetPath: Dotnet, source: _source).ExecuteAsync(plan, ["publish:fixture"], default);
        public void Dispose()
        {
            if (Environment.GetEnvironmentVariable("LUMYTE_KEEP_DIAMOND_FIXTURES") == "1") { Console.WriteLine("Preserved diamond fixture: " + Root); }
            else if (Directory.Exists(Root)) { Directory.Delete(Root, true); }
        }
    }
}
