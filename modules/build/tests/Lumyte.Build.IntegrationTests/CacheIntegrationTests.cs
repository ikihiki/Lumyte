using System.Collections.Immutable;
using Lumyte.Build.Execution;
using Lumyte.Build.Native;
using Lumyte.Build.Planning;
using Xunit;
namespace Lumyte.Build.IntegrationTests;

/// <summary>Represents cache integration tests for the build engine.</summary>
public sealed class CacheIntegrationTests
{
    /// <summary>Verifies real dotnet build restores bin and reference assemblies without rebuilding.</summary>
    [Fact]
    public async Task RealDotnetBuildRestoresBinAndReferenceAssembliesWithoutRebuildingAsync()
    {
        string root = Path.Combine(Path.GetTempPath(), "cache-integration-" + Guid.NewGuid()); Directory.CreateDirectory(root);
        try
        {
            File.WriteAllText(Path.Combine(root, "Tiny.csproj"), "<Project Sdk=\"Microsoft.NET.Sdk\"><PropertyGroup><TargetFramework>net10.0</TargetFramework></PropertyGroup></Project>");
            File.WriteAllText(Path.Combine(root, "Class.cs"), "public class Tiny { public int Value => 42; }");
            ImmutableArray<InputFile> inputs = Fingerprint.Capture(root, ["Tiny.csproj", "Class.cs"]);
            var action = new PlannedAction("build", ActionKind.Build, "Tiny.csproj", "Release", Fingerprint.Compute(inputs), [], []) { OutputDirectories = ["bin/Release", "obj/Release"] };
            var plan = new BuildPlan(1, "base", "head", Fingerprint.Compute(inputs), [action]) { Inputs = inputs };
            string dotnet = Environment.GetEnvironmentVariable("DOTNET_ROOT") is { } sdk ? Path.Combine(sdk, "dotnet") : "dotnet";
            var worker = new CountingWorker(new MSBuildWorker(root, dotnet)); var executor = new PlanExecutor(root, dotnetPath: dotnet, worker: worker);
            await executor.ExecuteAsync(plan, ["build"], default); Assert.Equal(1, worker.Count);
            Assert.True(File.Exists(Path.Combine(root, "obj/Release/net10.0/ref/Tiny.dll")));
            Directory.Delete(Path.Combine(root, "bin/Release"), true); Directory.Delete(Path.Combine(root, "obj/Release"), true);
            await executor.ExecuteAsync(plan, ["build"], default); Assert.Equal(1, worker.Count);
            Assert.True(File.Exists(Path.Combine(root, "bin/Release/net10.0/Tiny.dll"))); Assert.True(File.Exists(Path.Combine(root, "obj/Release/net10.0/ref/Tiny.dll")));
        }
        finally { Directory.Delete(root, true); }
    }
    /// <summary>Verifies native only change deploys current library after managed cache hit.</summary>
    [Fact]
    public async Task NativeOnlyChangeDeploysCurrentLibraryAfterManagedCacheHitAsync()
    {
        string root = Path.Combine(Path.GetTempPath(), "native-cache-integration-" + Guid.NewGuid()); Directory.CreateDirectory(root);
        try
        {
            Directory.CreateDirectory(Path.Combine(root, "native"));
            File.WriteAllText(Path.Combine(root, "native/CMakeLists.txt"), "cmake_minimum_required(VERSION 3.20)\nproject(tiny LANGUAGES CXX)\nadd_library(tiny SHARED tiny.cpp)\n");
            File.WriteAllText(Path.Combine(root, "native/tiny.cpp"), "extern \"C\" int value(){return 1;}");
            File.WriteAllText(Path.Combine(root, "Tiny.csproj"), """
                <Project Sdk="Microsoft.NET.Sdk"><PropertyGroup><TargetFramework>net10.0</TargetFramework><EnableDefaultCompileItems>false</EnableDefaultCompileItems></PropertyGroup><ItemGroup><Compile Include="Class.cs" /></ItemGroup>
                <Target Name="RejectNestedNative" BeforeTargets="BeforeBuild"><Error Condition="'$(LumyteNativeSkip)' != 'true'" Text="Nested native execution" /></Target></Project>
                """);
            File.WriteAllText(Path.Combine(root, "Class.cs"), "public class Tiny {}");
            string dotnet = Environment.GetEnvironmentVariable("DOTNET_ROOT") is { } sdk ? Path.Combine(sdk, "dotnet") : "dotnet";
            var managed = new CountingWorker(new MSBuildWorker(root, dotnet));
            var executor = new PlanExecutor(root, dotnetPath: dotnet, worker: managed, nativeWorker: new Lumyte.Build.Native.NativeBuildWorker());
            BuildPlan Plan()
            {
                NativeBuildDefinition definition = Lumyte.Build.Native.NativeDeclarationReader.Read(root, "Tiny.csproj", "Release", null,
                    [new("LumyteCMakeBuild", "native", new Dictionary<string,string> { ["Id"]="tiny", ["CMakeTarget"]="tiny", ["ArtifactKind"]="SharedLibrary", ["Generator"]="Unix Makefiles" }),
                     new("LumyteNativeOutput", "Library", new Dictionary<string,string> { ["Build"]="tiny", ["Usage"]="Runtime;Publish", ["Destination"]="native/current.so" })]).Single();
                // A planner snapshot is removed before execution; only the live
                // repository and staged outputs exist when consumers resolve results.
                string snapshot = root + "-deleted-snapshot";
                string SnapshotPath(string path) => Path.Combine(snapshot, Path.GetRelativePath(root, path));
                NativeBuildDefinition payload = definition with
                {
                    RepositoryRoot = snapshot,
                    ProjectPath = SnapshotPath(definition.ProjectPath),
                    Source = SnapshotPath(definition.Source),
                    Inputs = definition.Inputs.Select(input => input with { Files = input.Files.Select(SnapshotPath).ToArray() }).ToArray()
                };
                Assert.False(Directory.Exists(snapshot));
                var native = new PlannedAction("native", ActionKind.Build, "Tiny.csproj", "Release", Lumyte.Build.Native.NativeBuildWorker.GetInputKey(definition), [], [])
                { Worker = "CMake", Payload = System.Text.Json.JsonSerializer.Serialize(payload), OutputDirectories = [Path.GetRelativePath(root, Lumyte.Build.Native.NativeBuildWorker.GetOutputDirectory(definition)).Replace('\\', '/')] };
                var build = new PlannedAction("managed", ActionKind.Build, "Tiny.csproj", "Release", Fingerprint.Hash("managed-v1"), ["native"], []) { OutputDirectories = ["bin/Release", "obj/Release"], Payload = System.Text.Json.JsonSerializer.Serialize(new[] { payload }) };
                NativeBuildDefinition secondPayload = payload with { Outputs = payload.Outputs.Select(output => output with { Destination = "different/second.so" }).ToArray() };
                PlannedAction second = build with
                {
                    Id = "second",
                    InputKey = Fingerprint.Hash("managed-second"),
                    OutputDirectories = ["bin/second/Release", "obj/second/Release"],
                    Properties = System.Collections.Immutable.ImmutableDictionary<string, string>.Empty.Add("BaseOutputPath", "bin/second/").Add("IntermediateOutputPath", "obj/second/Release/"),
                    Payload = System.Text.Json.JsonSerializer.Serialize(new[] { secondPayload })
                };
                return new BuildPlan(1, "base", "head", Fingerprint.Compute([]), [native, build, second]) { RepositoryRoot = root };
            }
            await executor.ExecuteAsync(Plan(), ["native", "managed", "second"], default);
            string target = Path.Combine(root, "bin/Release/net10.0/native/current.so");
            string first = Lumyte.Build.Artifacts.ArtifactPaths.Hash(target);
            string secondTarget = Path.Combine(root, "bin/second/Release/net10.0/different/second.so");
            Assert.Equal(first, Lumyte.Build.Artifacts.ArtifactPaths.Hash(secondTarget));
            Assert.False(File.Exists(Path.Combine(root, "bin/second/Release/net10.0/native/current.so")));
            File.WriteAllText(Path.Combine(root, "native/tiny.cpp"), "extern \"C\" int value(){return 42;}");
            await executor.ExecuteAsync(Plan(), ["native", "managed", "second"], default);
            Assert.Equal(2, managed.Count); Assert.NotEqual(first, Lumyte.Build.Artifacts.ArtifactPaths.Hash(target));
            Assert.Equal(Lumyte.Build.Artifacts.ArtifactPaths.Hash(target), Lumyte.Build.Artifacts.ArtifactPaths.Hash(secondTarget));
            Assert.False(File.Exists(Path.Combine(root, "bin/second/Release/net10.0/native/current.so")));
            Assert.False(File.Exists(Path.Combine(root, "artifacts/build/cache/entries", Fingerprint.Hash("managed-v1"), "files/bin/Release/net10.0/native/current.so")));
        }
        finally { Directory.Delete(root, true); }
    }
    sealed class CountingWorker(IBuildActionWorker inner) : IBuildActionWorker
    {
        public int Count;
        public Task ExecuteAsync(BuildPlan plan, PlannedAction action, CancellationToken cancellationToken) { Count++; return inner.ExecuteAsync(plan, action, cancellationToken); }
    }
}
