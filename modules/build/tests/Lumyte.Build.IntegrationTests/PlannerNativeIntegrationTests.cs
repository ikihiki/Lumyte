using Lumyte.Build.Hosting;
using System.Collections.Immutable;
using Lumyte.Build.Execution;
using Lumyte.Build.Native;
using Lumyte.Build.Planning;
using Xunit;

namespace Lumyte.Build.IntegrationTests;

/// <summary>Represents planner native integration tests for the build engine.</summary>
public sealed class PlannerNativeIntegrationTests
{
    /// <summary>Verifies git cmake runtime edit restores managed artifact without compilation.</summary>
    [Fact]
    public async Task GitCMakeRuntimeEditRestoresManagedArtifactWithoutCompilationAsync()
    {
        string root = Path.Combine(Path.GetTempPath(), "lumyte-plan-native-" + Guid.NewGuid().ToString("N"));
        Directory.CreateDirectory(Path.Combine(root, "native"));
        string dotnet = Environment.GetEnvironmentVariable("DOTNET_HOST_PATH") ?? (Environment.GetEnvironmentVariable("DOTNET_ROOT") is { Length: > 0 } sdk ? Path.Combine(sdk, "dotnet") : "dotnet");
        try
        {
            File.WriteAllText(Path.Combine(root, ".gitignore"), "/bin/\n/obj/\n/artifacts/\n");
            File.WriteAllText(Path.Combine(root, "native/CMakeLists.txt"), "cmake_minimum_required(VERSION 3.20)\nproject(tiny LANGUAGES CXX)\nadd_library(tiny SHARED tiny.cpp)\nset_target_properties(tiny PROPERTIES WINDOWS_EXPORT_ALL_SYMBOLS ON)\n");
            File.WriteAllText(Path.Combine(root, "native/tiny.cpp"), "extern \"C\" int answer(){return 41;}\n");
            File.WriteAllText(Path.Combine(root, "Consumer.csproj"), """
                <Project Sdk="Microsoft.NET.Sdk"><PropertyGroup><TargetFramework>net10.0</TargetFramework></PropertyGroup><ItemGroup>
                <LumyteCMakeBuild Include="native" Id="tiny" CMakeTarget="tiny" ArtifactKind="SharedLibrary" Generator="Ninja" />
                <LumyteNativeOutput Include="Library" Build="tiny" Usage="Runtime" />
                </ItemGroup></Project>
                """.Replace("Generator=\"Ninja\"", OperatingSystem.IsWindows() ? "Generator=\"Ninja\"" : "Generator=\"Unix Makefiles\"", StringComparison.Ordinal));
            File.WriteAllText(Path.Combine(root, "Consumer.cs"), "public class Consumer {}\n");
            File.WriteAllText(Path.Combine(root, "Module.slnx"), "<Solution><Properties Name='Lumyte.Module'><Property Name='Id' Value='fixture'/><Property Name='SchemaVersion' Value='1'/></Properties><Project Path='Consumer.csproj'/></Solution>");
            await GitAsync("init", "-q"); await CommitAsync("baseline");
            File.AppendAllText(Path.Combine(root, "Consumer.cs"), "// managed edit\n"); await CommitAsync("managed change");
            var planner = new BuildPlanner(root, dotnet, new GitBuildSource(root));
            BuildPlan first = await planner.CreateAsync(new("HEAD~1", "HEAD", false, MissingArtifactPolicy.BuildMissing), default);
            var managedWorker = new CountingWorker(new MSBuildWorker(root, dotnet));
            var nativeWorker = new CountingWorker(new NativeBuildWorker());
            var executor = new PlanExecutor(root, dotnetPath: dotnet, worker: managedWorker, nativeWorker: nativeWorker, source: new GitBuildSource(root));
            await executor.ExecuteAsync(first, BuildIds(first), default);
            Assert.Equal(1, managedWorker.Count); Assert.Equal(1, nativeWorker.Count);
            byte[] expected = File.ReadAllBytes(Path.Combine(root, "bin/Release/net10.0/Consumer.dll"));
            File.WriteAllText(Path.Combine(root, "native/tiny.cpp"), "extern \"C\" int answer(){return 42;}\n"); await CommitAsync("native runtime change");
            BuildPlan second = await planner.CreateAsync(new("HEAD~1", "HEAD", false, MissingArtifactPolicy.RequirePrebuilt), default);
            PlannedAction managed = Assert.Single(second.Actions.Where(a => a.Worker == "MSBuild"));
            Assert.False(managed.Affected);
            NativeBuildDefinition[]? consumers = System.Text.Json.JsonSerializer.Deserialize<NativeBuildDefinition[]>(managed.Payload!);
            Assert.Equal(root, Assert.Single(consumers!).RepositoryRoot);
            Assert.Contains("Runtime", Assert.Single(consumers![0].Outputs).Usage);
            Assert.Equal(Assert.Single(first.Actions.Where(a => a.Worker == "MSBuild")).InputKey, managed.InputKey);
            Assert.NotEqual(Assert.Single(first.Actions.Where(a => a.Worker == "CMake")).InputKey, Assert.Single(second.Actions.Where(a => a.Worker == "CMake")).InputKey);
            Directory.Delete(Path.Combine(root, "bin"), true); Directory.Delete(Path.Combine(root, "obj/Release"), true);
            await executor.ExecuteAsync(second, BuildIds(second), default);
            Assert.Equal(1, managedWorker.Count); Assert.Equal(2, nativeWorker.Count);
            Assert.Equal(expected, File.ReadAllBytes(Path.Combine(root, "bin/Release/net10.0/Consumer.dll")));
            string project = Path.Combine(root, "Consumer.csproj");
            File.WriteAllText(project, File.ReadAllText(project).Replace("</Project>", "<ItemGroup><AdditionalFiles Include='native/tiny.cpp'/></ItemGroup></Project>", StringComparison.Ordinal));
            await CommitAsync("declare native source as generator input");
            BuildPlan additionalBaseline = await planner.CreateAsync(new("HEAD~1", "HEAD", false, MissingArtifactPolicy.BuildMissing), default);
            File.AppendAllText(Path.Combine(root, "native/tiny.cpp"), "// generator-visible edit\n"); await CommitAsync("edit explicit generator input");
            BuildPlan additionalChange = await planner.CreateAsync(new("HEAD~1", "HEAD", false, MissingArtifactPolicy.BuildMissing), default);
            PlannedAction compilation = Assert.Single(additionalChange.Actions.Where(a => a.Worker == "MSBuild"));
            Assert.True(compilation.Affected);
            Assert.NotEqual(Assert.Single(additionalBaseline.Actions.Where(a => a.Worker == "MSBuild")).InputKey, compilation.InputKey);
        }
        finally { Directory.Delete(root, true); }
        async Task GitAsync(params string[] args) => await ProcessRunner.RunAsync("git", args, root, default);
        async Task CommitAsync(string message) { await GitAsync("add", "."); await GitAsync("-c", "user.name=Fixture", "-c", "user.email=fixture@example.invalid", "commit", "-qm", message); }
    }
    /// <summary>Verifies native generated bindings require preparation before managed compilation.</summary>
    [Fact]
    public async Task GitCMakeGeneratedBindingsPrepareThenCompileAndReuseAsync()
    {
        string root = Path.Combine(Path.GetTempPath(), "lumyte-plan-bindings-" + Guid.NewGuid().ToString("N"));
        Directory.CreateDirectory(Path.Combine(root, "native"));
        string dotnet = Environment.GetEnvironmentVariable("DOTNET_HOST_PATH") ?? (Environment.GetEnvironmentVariable("DOTNET_ROOT") is { Length: > 0 } sdk ? Path.Combine(sdk, "dotnet") : "dotnet");
        try
        {
            File.WriteAllText(Path.Combine(root, ".gitignore"), "/bin/\n/obj/\n/artifacts/\n");
            File.WriteAllText(Path.Combine(root, "native/CMakeLists.txt"), """
                cmake_minimum_required(VERSION 3.20)
                project(tiny LANGUAGES CXX)
                add_library(tiny SHARED tiny.cpp)
                set_target_properties(tiny PROPERTIES WINDOWS_EXPORT_ALL_SYMBOLS ON)
                file(MAKE_DIRECTORY "$ENV{LUMYTE_NATIVE_OUTPUT}")
                configure_file("${CMAKE_CURRENT_SOURCE_DIR}/Bindings.cs.in" "$ENV{LUMYTE_NATIVE_OUTPUT}/Bindings.cs" COPYONLY)
                """);
            File.WriteAllText(Path.Combine(root, "native/tiny.cpp"), "extern \"C\" int answer(){return 42;}\n");
            string template = Path.Combine(root, "native/Bindings.cs.in");
            File.WriteAllText(template, "public static class GeneratedBinding { public static int Answer => 42; }\n");
            File.WriteAllText(Path.Combine(root, "Consumer.csproj"), """
                <Project Sdk="Microsoft.NET.Sdk"><PropertyGroup><TargetFramework>net10.0</TargetFramework><DefaultItemExcludes>$(DefaultItemExcludes);artifacts/**</DefaultItemExcludes></PropertyGroup><ItemGroup>
                <LumyteCMakeBuild Include="native" Id="tiny" CMakeTarget="tiny" ArtifactKind="SharedLibrary" Generator="Ninja" />
                <LumyteNativeOutput Include="Bindings.cs" Origin="BuildOutput" Build="tiny" Usage="Compile" />
                </ItemGroup></Project>
                """.Replace("Generator=\"Ninja\"", OperatingSystem.IsWindows() ? "Generator=\"Ninja\"" : "Generator=\"Unix Makefiles\"", StringComparison.Ordinal));
            File.WriteAllText(Path.Combine(root, "Consumer.cs"), "public class Consumer { public int Answer() => GeneratedBinding.Answer; }\n");
            File.WriteAllText(Path.Combine(root, "Module.slnx"), "<Solution><Properties Name='Lumyte.Module'><Property Name='Id' Value='fixture'/><Property Name='SchemaVersion' Value='1'/></Properties><Project Path='Consumer.csproj'/></Solution>");
            await GitAsync("init", "-q"); await CommitAsync("baseline");
            File.AppendAllText(Path.Combine(root, "Consumer.cs"), "// selected managed consumer\n"); await CommitAsync("managed change");
            var managedWorker = new CountingWorker(new MSBuildWorker(root, dotnet));
            var nativeWorker = new CountingWorker(new NativeBuildWorker());
            var executor = new PlanExecutor(root, dotnetPath: dotnet, worker: managedWorker, nativeWorker: nativeWorker, source: new GitBuildSource(root));
            BuildPlan preparation = await PlanAsync();
            Assert.True(preparation.RequiresReplanning);
            Assert.Equal("CMake", Assert.Single(preparation.Actions).Worker);
            await executor.ExecuteAsync(preparation, BuildIds(preparation), default);
            Assert.Equal(1, nativeWorker.Count); Assert.Equal(0, managedWorker.Count);
            Assert.False(Directory.Exists(Path.Combine(root, "bin")));
            BuildPlan ready = await PlanAsync();
            Assert.False(ready.RequiresReplanning);
            string managedKey = Assert.Single(ready.Actions.Where(action => action.Worker == "MSBuild")).InputKey;
            await executor.ExecuteAsync(ready, BuildIds(ready), default);
            Assert.Equal(1, nativeWorker.Count); Assert.Equal(1, managedWorker.Count);
            Assert.Equal(42, Answer());
            await executor.ExecuteAsync(await PlanAsync(), BuildIds(ready), default);
            Assert.Equal(1, nativeWorker.Count); Assert.Equal(1, managedWorker.Count);
            PlannedAction nativeAction = Assert.Single(ready.Actions.Where(action => action.Worker == "CMake"));
            File.Delete(Path.Combine(root, nativeAction.OutputDirectories[0], "generated", "Bindings.cs"));
            BuildPlan repair = await PlanAsync();
            Assert.True(repair.RequiresReplanning);
            Assert.Equal("CMake", Assert.Single(repair.Actions).Worker);
            await executor.ExecuteAsync(repair, BuildIds(repair), default);
            BuildPlan restored = await PlanAsync();
            Assert.False(restored.RequiresReplanning);
            await executor.ExecuteAsync(restored, BuildIds(restored), default);
            Assert.Equal(1, nativeWorker.Count); Assert.Equal(1, managedWorker.Count);
            File.WriteAllText(template, "public static class GeneratedBinding { public static int Answer => 43; }\n");
            await CommitAsync("generated binding source change");
            BuildPlan nextPreparation = await PlanAsync();
            Assert.True(nextPreparation.RequiresReplanning);
            Assert.Equal("CMake", Assert.Single(nextPreparation.Actions).Worker);
            await executor.ExecuteAsync(nextPreparation, BuildIds(nextPreparation), default);
            BuildPlan changed = await PlanAsync();
            Assert.False(changed.RequiresReplanning);
            PlannedAction changedManaged = Assert.Single(changed.Actions.Where(action => action.Worker == "MSBuild"));
            Assert.True(changedManaged.Affected); Assert.NotEqual(managedKey, changedManaged.InputKey);
            await executor.ExecuteAsync(changed, BuildIds(changed), default);
            Assert.Equal(2, nativeWorker.Count); Assert.Equal(2, managedWorker.Count);
            Assert.Equal(43, Answer());
        }
        finally { Directory.Delete(root, true); }
        int Answer()
        {
            var assembly = System.Reflection.Assembly.Load(File.ReadAllBytes(Path.Combine(root, "bin/Release/net10.0/Consumer.dll")));
            return (int)assembly.GetType("GeneratedBinding")!.GetProperty("Answer")!.GetValue(null)!;
        }
        Task<BuildPlan> PlanAsync() => new BuildPlanner(root, dotnet, new GitBuildSource(root)).CreateAsync(new("HEAD~1", "HEAD", false, MissingArtifactPolicy.BuildMissing), default);
        async Task GitAsync(params string[] args) => await ProcessRunner.RunAsync("git", args, root, default);
        async Task CommitAsync(string message) { await GitAsync("add", "."); await GitAsync("-c", "user.name=Fixture", "-c", "user.email=fixture@example.invalid", "commit", "-qm", message); }
    }
    static ImmutableArray<string> BuildIds(BuildPlan plan) => plan.Actions.Where(a => a.Kind == ActionKind.Build).Select(a => a.Id).ToImmutableArray();
    sealed class CountingWorker(IBuildActionWorker inner) : IBuildActionWorker
    {
        public int Count { get; private set; }
        public Task ExecuteAsync(BuildPlan plan, PlannedAction action, CancellationToken token) { Count++; return inner.ExecuteAsync(plan, action, token); }
    }
}
