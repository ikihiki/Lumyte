using System.Text.Json;
using Lumyte.Build.Execution;
using Lumyte.Build.Hosting;
using Lumyte.Build.Planning;
using Xunit;

namespace Lumyte.Build.IntegrationTests;

/// <summary>Explicit cache roots retain their identity when the graph also contains alternate dependency variants.</summary>
public sealed class ExplicitRootVariantTests
{
    /// <summary>The actual export entry selects the requested default root, without discarding its alternate dependency.</summary>
    [NativeRunnerFact]
    public async Task ExportSelectsEntryVariantRatherThanAllMatchingProjectPathsAsync()
    {
        string root = Path.Combine(Path.GetTempPath(), "explicit-root-" + Guid.NewGuid().ToString("N"));
        Directory.CreateDirectory(root);
        string runner = Path.GetFullPath(Environment.GetEnvironmentVariable("LUMYTE_TEST_NATIVE_RUNNER")!);
        string dotnet = Environment.GetEnvironmentVariable("DOTNET_ROOT") is { Length: > 0 } sdk ? Path.Combine(sdk, "dotnet") : "dotnet";
        try
        {
            void Write(string path, string text) { string full = Path.Combine(root, path); Directory.CreateDirectory(Path.GetDirectoryName(full)!); File.WriteAllText(full, text); }
            Write(".gitignore", "artifacts/\n**/bin/\n**/obj/\n");
            Write(".fallout/parameters.json", "{}");
            const string Properties = "<PropertyGroup><TargetFramework>net10.0</TargetFramework><UseSharedCompilation>false</UseSharedCompilation></PropertyGroup>";
            Write("A/A.csproj", "<Project Sdk='Microsoft.NET.Sdk'>" + Properties + "<ItemGroup><ProjectReference Include='../B/B.csproj' AdditionalProperties='LumyteFlavor=Alternate'/></ItemGroup></Project>");
            Write("A/Api.cs", "public class A { public B Value => new(); }");
            Write("B/B.csproj", "<Project Sdk='Microsoft.NET.Sdk'>" + Properties + "<PropertyGroup><DefineConstants>$(DefineConstants);$(LumyteFlavor)</DefineConstants></PropertyGroup><Target Name='StagePackageAssets'><Copy SourceFiles='$(TargetPath)' DestinationFiles='../artifacts/staged/B.dll'/></Target></Project>");
            Write("B/Api.cs", "public class B {}");
            Write("Module.slnx", "<Solution><Properties Name='Lumyte.Module'><Property Name='Id' Value='fixture'/><Property Name='SchemaVersion' Value='1'/></Properties><Project Path='A/A.csproj'/><Project Path='B/B.csproj'/></Solution>");
            await ProcessRunner.RunAsync("git", ["init", "-q"], root, default);
            await ProcessRunner.RunAsync("git", ["add", "."], root, default);
            await ProcessRunner.RunAsync("git", ["-c", "user.name=Fixture", "-c", "user.email=f@example.invalid", "commit", "-qm", "root variant fixture"], root, default);
            var request = new PlanningRequest("HEAD", "HEAD", true, MissingArtifactPolicy.BuildMissing)
            { BuildAll = true, Roots = ["A/A.csproj", "B/B.csproj"], IsolateVariantOutputs = true };
            BuildPlan plan = await new BuildPlanner(root, dotnet, new GitBuildSource(root)).CreateAsync(request, default);
            Assert.Equal(3, plan.Actions.Length);
            Assert.Equal(2, plan.SelectedRootActionIds.Length);
            PlannedAction selected = Assert.Single(plan.Actions, action => action.ProjectPath == "B/B.csproj" && plan.SelectedRootActionIds.Contains(action.Id));
            Assert.False(selected.Properties.ContainsKey("LumyteFlavor"));
            Assert.Contains(plan.Actions, action => action.ProjectPath == "B/B.csproj" && action.Properties.GetValueOrDefault("LumyteFlavor") == "Alternate");
            await Assert.ThrowsAsync<InvalidOperationException>(() => ProcessRunner.RunAsync(dotnet,
                [runner, "--target", "StagePackageAssets", "--project", "B/B.csproj", "--repository-root", root, "--root", root, "--no-build"], root, default));
            Assert.False(File.Exists(Path.Combine(root, "artifacts/staged/B.dll")));
            await ProcessRunner.RunAsync(dotnet, [runner, "--target", "ExportBuildCache", "--projects-json", "[\"A/A.csproj\",\"B/B.csproj\"]", "--repository-root", root, "--root", root], root, default);
            using var snapshot = JsonDocument.Parse(File.ReadAllText(Path.Combine(root, "artifacts/build-transfer/metadata/plan.json")));
            Assert.Equal(2, snapshot.RootElement.GetProperty("Roots").GetArrayLength());
            Assert.Equal(3, snapshot.RootElement.GetProperty("Plan").GetProperty("Actions").GetArrayLength());
            await ProcessRunner.RunAsync(dotnet, [runner, "--target", "RestoreBuildCache", "--project", "Module.slnx",
                "--repository-root", root, "--root", root, "--no-build"], root, default);
            Assert.True(File.Exists(Path.Combine(root, "A/bin/Release/net10.0/A.dll")));
            Assert.True(File.Exists(Path.Combine(root, "B/bin/Release/net10.0/B.dll")));
            Assert.True(File.Exists(Path.Combine(root, "B/obj/project.assets.json")));
            await ProcessRunner.RunAsync(dotnet, [runner, "--target", "StagePackageAssets", "--project", "B/B.csproj",
                "--repository-root", root, "--root", root, "--no-build"], root, default);
            Assert.Equal(File.ReadAllBytes(Path.Combine(root, "B/bin/Release/net10.0/B.dll")),
                File.ReadAllBytes(Path.Combine(root, "artifacts/staged/B.dll")));
            await ProcessRunner.RunAsync(dotnet, [runner, "--target", "PrepareBuildCache", "--solution", "Module.slnx",
                "--host-only", "--repository-root", root, "--root", root], root, default);
            Assert.True(File.Exists(Path.Combine(root, "artifacts/ci", OperatingSystem.IsWindows() ? "Windows.slnx" : "Linux.slnx")));
        }
        finally { Directory.Delete(root, true); }
    }
}
