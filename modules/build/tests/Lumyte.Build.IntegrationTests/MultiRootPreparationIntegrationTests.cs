using System.Collections;
using System.Reflection;
using System.Runtime.Loader;
using System.Text.Json;
using Lumyte.Build.Execution;
using Lumyte.Build.Planning;
using Xunit;

namespace Lumyte.Build.IntegrationTests;

/// <summary>Checks the actual root coordinator's shared preparation API and prepared-only singleton compatibility.</summary>
public sealed class MultiRootPreparationIntegrationTests
{
    /// <summary>Two roots share one dependency variant, restore without compilation, and fail closed when artifacts are absent.</summary>
    [NativeRunnerFact]
    public async Task MultipleRootsPrepareOnceAndNoBuildRestoresSharedArtifactsAsync()
    {
        string runner = Path.GetFullPath(Environment.GetEnvironmentVariable("LUMYTE_TEST_NATIVE_RUNNER")!);
        string root = Path.Combine(Path.GetTempPath(), "multi-root-preparation-" + Guid.NewGuid().ToString("N"));
        Directory.CreateDirectory(root);
        var context = new AssemblyLoadContext("multi-root-api-" + Guid.NewGuid().ToString("N"), isCollectible: true);
        var resolver = new AssemblyDependencyResolver(runner);
        Assembly? Resolve(AssemblyLoadContext load, AssemblyName name)
            => resolver.ResolveAssemblyToPath(name) is { } path ? load.LoadFromAssemblyPath(path) : null;
        context.Resolving += Resolve;
        // Fallout scans all loaded assemblies, including runner types inspected by other tests.
        AssemblyLoadContext.Default.Resolving += Resolve;
        string dotnet = Environment.GetEnvironmentVariable("DOTNET_ROOT") is { Length: > 0 } sdk ? Path.Combine(sdk, "dotnet") : "dotnet";
        try
        {
            void Write(string path, string text)
            {
                string full = Path.Combine(root, path); Directory.CreateDirectory(Path.GetDirectoryName(full)!); File.WriteAllText(full, text);
            }
            const string Properties = "<PropertyGroup><TargetFramework>net10.0</TargetFramework><UseSharedCompilation>false</UseSharedCompilation></PropertyGroup>";
            Write(".gitignore", "artifacts/\n**/bin/\n**/obj/\n"); Write("Directory.Build.rsp", "-nodeReuse:false\n");
            foreach (string name in new[] { "One", "Two" })
            {
                Write(name + "/" + name + ".csproj", "<Project Sdk='Microsoft.NET.Sdk'>" + Properties + "<ItemGroup><ProjectReference Include='../Shared/Shared.csproj'/></ItemGroup></Project>");
                Write(name + "/Api.cs", "public class " + name + " { public int Answer => Shared.Answer; }");
            }
            Write("Shared/Shared.csproj", "<Project Sdk='Microsoft.NET.Sdk'>" + Properties + "</Project>"); Write("Shared/Api.cs", "public static class Shared { public static int Answer => 42; }");
            Write("Module.slnx", "<Solution><Properties Name='Lumyte.Module'><Property Name='Id' Value='fixture'/><Property Name='SchemaVersion' Value='1'/></Properties>" + string.Join("", new[] { "One", "Two", "Shared" }.Select(name => "<Project Path='" + name + "/" + name + ".csproj'/>")) + "</Solution>");
            await ProcessRunner.RunAsync("git", ["init", "-q"], root, default); await ProcessRunner.RunAsync("git", ["add", "."], root, default);
            await ProcessRunner.RunAsync("git", ["-c", "user.name=Fixture", "-c", "user.email=f@example.invalid", "commit", "-qm", "multi-root fixture"], root, default);
            Type type = context.LoadFromAssemblyPath(runner).GetType("Lumyte.Build.Build", true)!;
            object build = Activator.CreateInstance(type)!;
            type.GetProperty("RepositoryRoot")!.SetValue(build, root); type.GetProperty("DotnetPath")!.SetValue(build, dotnet);
            MethodInfo multiple = type.GetMethod("PrepareCachedProjectsAsync", BindingFlags.NonPublic | BindingFlags.Instance)!;
            async Task<(BuildPlan Plan, IDictionary Roots)> PrepareAsync(bool noBuild)
            {
                var task = (Task)multiple.Invoke(build, [new[] { "One/One.csproj", "Two/Two.csproj", "One" }, null, noBuild, CancellationToken.None])!;
                await task;
                object value = task.GetType().GetProperty("Result")!.GetValue(task)!;
                object plan = value.GetType().GetField("Item1")!.GetValue(value)!;
                return (JsonSerializer.Deserialize<BuildPlan>(JsonSerializer.Serialize(plan, plan.GetType()))!,
                    (IDictionary)value.GetType().GetField("Item2")!.GetValue(value)!);
            }
            (BuildPlan Plan, IDictionary Roots) cold = await PrepareAsync(noBuild: false);
            Assert.Equal(2, cold.Roots.Count); Assert.True(cold.Roots.Contains("One/One.csproj")); Assert.True(cold.Roots.Contains("Two/Two.csproj"));
            Assert.Equal(3, cold.Plan.Actions.Count(action => action.Kind == ActionKind.Build && action.Worker == "MSBuild"));
            foreach (PlannedAction action in cold.Plan.Actions)
            { foreach (string directory in action.OutputDirectories) { if (Directory.Exists(Path.Combine(root, directory))) { Directory.Delete(Path.Combine(root, directory), true); } } }
            (BuildPlan Plan, IDictionary Roots) restored = await PrepareAsync(noBuild: true);
            Assert.All(restored.Plan.Actions.Where(action => action.Kind == ActionKind.Build), action => Assert.False(action.Affected));
            Assert.True(File.Exists(Path.Combine(root, restored.Plan.Actions.Single(action => action.ProjectPath == "Shared/Shared.csproj").OutputDirectories[0], "Shared.dll")));
            MethodInfo singleton = type.GetMethod("PrepareCachedProjectAsync", BindingFlags.NonPublic | BindingFlags.Instance)!;
            await (Task)singleton.Invoke(build, ["One/One.csproj", null, true, CancellationToken.None])!;
            Directory.Delete(Path.Combine(root, "artifacts/build/cache"), true);
            foreach (PlannedAction action in restored.Plan.Actions)
            { foreach (string directory in action.OutputDirectories) { if (Directory.Exists(Path.Combine(root, directory))) { Directory.Delete(Path.Combine(root, directory), true); } } }
            Exception missing = await Assert.ThrowsAnyAsync<Exception>(() => PrepareAsync(noBuild: true));
            Assert.Contains("RequirePrebuilt", missing.ToString());
        }
        finally { AssemblyLoadContext.Default.Resolving -= Resolve; context.Unload(); Directory.Delete(root, true); }
    }
}
