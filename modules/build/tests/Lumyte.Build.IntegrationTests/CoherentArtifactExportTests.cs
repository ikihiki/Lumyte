using System.Diagnostics;
using Lumyte.Build.Artifacts;
using Xunit;

namespace Lumyte.Build.IntegrationTests;

/// <summary>Exercises coherent category preparation with isolated transport and project-based consumers.</summary>
public sealed class CoherentArtifactExportTests
{
    /// <summary>Shared dependencies compile once, category closures stay isolated, and both project-based bundles run tests.</summary>
    [CoherentExportFact]
    public async Task CpuAndIntegrationSharePreparationButNeverDeploymentClosuresAsync()
    {
        if (OperatingSystem.IsWindows()) { throw new PlatformNotSupportedException("The explicitly gated fixture requires Linux native tools."); }
        string repository = FindRepository();
        string runner = Path.GetFullPath(Environment.GetEnvironmentVariable("LUMYTE_TEST_NATIVE_RUNNER")!);
        string dotnet = Environment.GetEnvironmentVariable("DOTNET_ROOT") is { Length: > 0 } sdk ? Path.Combine(sdk, "dotnet") : "dotnet";
        string parent = Path.Combine(Path.GetTempPath(), "coherent-test-export-" + Guid.NewGuid().ToString("N"));
        string root = Path.Combine(parent, "producer");
        Directory.CreateDirectory(root);
        try
        {
            void Write(string relative, string content)
            {
                string file = Path.Combine(root, relative);
                Directory.CreateDirectory(Path.GetDirectoryName(file)!);
                File.WriteAllText(file, content);
            }
            Write(".gitignore", "artifacts/\n**/bin/\n**/obj/\n.fallout/\n");
            Directory.CreateDirectory(Path.Combine(root, ".fallout"));
            Write("global.json", File.ReadAllText(Path.Combine(repository, "global.json")));
            Write("Directory.Build.props", "<Project><PropertyGroup><NuGetAudit>false</NuGetAudit><UseSharedCompilation>false</UseSharedCompilation><BaseOutputPath>bin/$(MSBuildProjectName)/</BaseOutputPath><BaseIntermediateOutputPath>obj/$(MSBuildProjectName)/</BaseIntermediateOutputPath><DefaultItemExcludesInProjectFolder>bin/**;obj/**</DefaultItemExcludesInProjectFolder></PropertyGroup></Project>");
            Write("Directory.Build.targets", "<Project><Target Name='RejectConsumerCompiler' BeforeTargets='CoreCompile' Condition=\"'$(LUMYTE_PREBUILT_CONSUMER)' == '1'\"><Error Text='Consumer must not compile'/></Target></Project>");
            Write("NuGet.Config", "<configuration><packageSources><clear /></packageSources></configuration>");
            foreach (string category in new[] { "Cpu", "Integration" })
            {
                string categoryProject = File.ReadAllText(Path.Combine(repository, "tests/Categories/Test" + category + ".proj"));
                string testProject = category == "Cpu" ? "Fixture.Tests.csproj" : "Fixture.Tests.Integration.csproj";
                categoryProject = categoryProject.Replace("</PropertyGroup>", "<TestProjectPattern>$(MSBuildThisFileDirectory)../Tools/Fixture.Tests/" + testProject + "</TestProjectPattern></PropertyGroup>", StringComparison.Ordinal);
                if (category == "Integration")
                {
                    categoryProject = categoryProject.Replace("</Project>", "<ItemGroup><_SupportProject Include='../../src/Support/Support.csproj'><Publication>IntegrationSupport</Publication></_SupportProject></ItemGroup></Project>", StringComparison.Ordinal);
                }
                Write("tests/Categories/Test" + category + ".proj", categoryProject);
            }
            Write("tests/Categories/TestCategory.targets", File.ReadAllText(Path.Combine(repository, "tests/Categories/TestCategory.targets")));
            Write("build/Targets/CategoryCache.targets", File.ReadAllText(Path.Combine(repository, "build/Targets/CategoryCache.targets")));
            Write("build/_build.csproj", "<Project/>");
            Write("modules/build/src/Lumyte.Build/Lumyte.Build.csproj", "<Project/>");
            Write("src/Shared/Shared.csproj", "<Project Sdk='Microsoft.NET.Sdk'><PropertyGroup><TargetFramework>net10.0</TargetFramework></PropertyGroup><Target Name='CountSharedCompilation' BeforeTargets='CoreCompile'><MakeDir Directories='../../artifacts/counts'/><WriteLinesToFile File='../../artifacts/counts/shared' Lines='compiled' Overwrite='false'/></Target></Project>");
            Write("src/Shared/Shared.cs", "public static class Shared { public static int Value => 42; }");
            foreach (string category in new[] { "Cpu", "Integration" })
            {
                string id = category.ToLowerInvariant();
                Write("src/" + category + "Native/" + category + "Native.csproj", "<Project Sdk='Microsoft.NET.Sdk'><PropertyGroup><TargetFramework>net10.0</TargetFramework></PropertyGroup><ItemGroup><LumyteCMakeBuild Include='native'><Id>" + id + "-publish-only</Id><CMakeTarget>fixture</CMakeTarget><ArtifactKind>SharedLibrary</ArtifactKind><Generator>Ninja</Generator></LumyteCMakeBuild><LumyteNativeOutput Include='Library'><Build>" + id + "-publish-only</Build><Usage>Publish</Usage><Destination>native/" + id + "-only.so</Destination></LumyteNativeOutput></ItemGroup></Project>");
                Write("src/" + category + "Native/Owner.cs", "public class " + category + "NativeOwner {}");
                Write("src/" + category + "Native/native/CMakeLists.txt", "cmake_minimum_required(VERSION 3.20)\nproject(fixture LANGUAGES CXX)\nadd_library(fixture SHARED fixture.cpp)\n");
                Write("src/" + category + "Native/native/fixture.cpp", "extern \"C\" int value(){return 42;}\n");
                string name = category == "Cpu" ? "Fixture.Tests" : "Fixture.Tests.Integration";
                Write("tests/Tools/Fixture.Tests/" + name + ".csproj", "<Project Sdk='Microsoft.NET.Sdk'><PropertyGroup><TargetFramework>net10.0</TargetFramework><IsTestProject>true</IsTestProject><LumyteTestCategory>" + category + "</LumyteTestCategory><DefineConstants>$(DefineConstants);" + category.ToUpperInvariant() + "</DefineConstants></PropertyGroup><ItemGroup><PackageReference Include='Microsoft.NET.Test.Sdk' Version='17.14.1'/><PackageReference Include='xunit' Version='2.9.3'/><PackageReference Include='xunit.runner.visualstudio' Version='3.1.5'/><ProjectReference Include='../../../src/Shared/Shared.csproj'/><ProjectReference Include='../../../src/" + category + "Native/" + category + "Native.csproj'/><None Include='" + id + "-publish.txt' CopyToOutputDirectory='PreserveNewest' CopyToPublishDirectory='Always'/></ItemGroup></Project>");
                Write("tests/Tools/Fixture.Tests/" + id + "-publish.txt", category);
            }
            Write("tests/Tools/Fixture.Tests/Tests.cs", "using System; using System.IO; public class Tests { [Xunit.Fact] public void ScopedDeployment() { Xunit.Assert.Equal(42, Shared.Value);\n#if CPU\nXunit.Assert.True(File.Exists(Path.Combine(AppContext.BaseDirectory, \"native/cpu-only.so\"))); Xunit.Assert.False(File.Exists(Path.Combine(AppContext.BaseDirectory, \"native/integration-only.so\")));\n#else\nXunit.Assert.True(File.Exists(Path.Combine(AppContext.BaseDirectory, \"native/integration-only.so\"))); Xunit.Assert.False(File.Exists(Path.Combine(AppContext.BaseDirectory, \"native/cpu-only.so\")));\n#endif\n} }");
            Write("src/Support/Support.csproj", "<Project Sdk='Microsoft.NET.Sdk'><PropertyGroup><TargetFramework>net10.0</TargetFramework></PropertyGroup><ItemGroup><None Include='support-only.txt' CopyToOutputDirectory='PreserveNewest' CopyToPublishDirectory='Always'/></ItemGroup></Project>");
            Write("src/Support/Support.cs", "public class IntegrationSupport {}");
            Write("src/Support/support-only.txt", "integration support");
            string paths = "<Project Path='build/_build.csproj'/><Project Path='modules/build/src/Lumyte.Build/Lumyte.Build.csproj'/><Project Path='src/Shared/Shared.csproj'/><Project Path='src/CpuNative/CpuNative.csproj'/><Project Path='src/IntegrationNative/IntegrationNative.csproj'/><Project Path='src/Support/Support.csproj'/><Project Path='tests/Tools/Fixture.Tests/Fixture.Tests.csproj'/><Project Path='tests/Tools/Fixture.Tests/Fixture.Tests.Integration.csproj'/>";
            Write("Lumyte.slnx", "<Solution>" + paths + "</Solution>");
            Write("Fixture.slnx", "<Solution><Properties Name='Lumyte.Module'><Property Name='SchemaVersion' Value='1'/><Property Name='Id' Value='fixture'/></Properties>" + paths + "</Solution>");
            string trace = Path.Combine(root, "artifacts/dotnet-queries");
            Directory.CreateDirectory(Path.GetDirectoryName(trace)!);
            string wrapper = Path.Combine(root, "trace-dotnet.sh");
            File.WriteAllText(wrapper, "#!/bin/sh\nprintf '%s\\n' \"$*\" >> '" + trace + "'\nexec '" + dotnet + "' \"$@\"\n");
            File.SetUnixFileMode(wrapper, UnixFileMode.UserRead | UnixFileMode.UserWrite | UnixFileMode.UserExecute);
            foreach (string[] command in new[] { new[] { "init", "-q" }, new[] { "add", "." }, new[] { "-c", "user.name=Fixture", "-c", "user.email=fixture@example.invalid", "commit", "-qm", "coherent export fixture" } })
            { Assert.Equal(0, (await CommandAsync("git", command, root)).Code); }
            (int Code, string Output) exported = await CommandAsync(dotnet, [runner, "--target", "ExportBuildCache", "--categories", "Cpu,Integration", "--repository-root", root, "--root", root, "--dotnet-path", wrapper], root);
            Assert.True(exported.Code == 0, exported.Output);
            Assert.Single(File.ReadAllLines(Path.Combine(root, "artifacts/counts/shared")));
            string[] queries = File.ReadAllLines(trace);
            Assert.Equal(2, queries.Count(line => line.Contains("-target:CollectProjects", StringComparison.Ordinal)));
            Assert.DoesNotContain(queries, line => line.Contains("-target:AssignTargetPaths", StringComparison.Ordinal));
            Assert.DoesNotContain(queries, line => line.Contains("-getProperty:TargetPath", StringComparison.Ordinal));
            Assert.Equal(1, exported.Output.Split("Execute Build: build:src/Shared/Shared.csproj", StringSplitOptions.None).Length - 1);
            string commit = (await CommandAsync("git", ["rev-parse", "HEAD"], root)).Output.Trim();
            string bundle = Path.Combine(parent, "bundle");
            ArtifactBundle.CopyDirectory(Path.Combine(root, "artifacts/build-transfer"), bundle);
            ArtifactBundleManifest manifest = ArtifactBundle.Read(root, bundle, commit);
            using var metadata = System.Text.Json.JsonDocument.Parse(File.ReadAllText(Path.Combine(bundle, "metadata/plan.json")));
            Lumyte.Build.Planning.BuildPlan plan = System.Text.Json.JsonSerializer.Deserialize<Lumyte.Build.Planning.BuildPlan>(metadata.RootElement.GetProperty("Plan").GetRawText())!;
            int managedCount = plan.Actions.Count(action => action.Worker == "MSBuild");
            int referenceQueries = queries.Count(line => line.Split(' ').Contains("-getItem:ProjectReference", StringComparer.Ordinal));
            Assert.Equal(managedCount + 2, referenceQueries);
            Assert.Equal(manifest.Entries.Length, Directory.GetDirectories(Path.Combine(bundle, "entries")).Length);
            Assert.Equal(manifest.Entries.Length, Directory.GetDirectories(Path.Combine(root, "artifacts/build/cache/entries")).Length);
            Assert.False(Directory.Exists(Path.Combine(root, "artifacts/test-publish")));
            string nativeSource = Directory.EnumerateFiles(Path.Combine(root, "artifacts/native"), "libfixture.so", SearchOption.AllDirectories).First();
            UnixFileMode nativeMode = File.GetUnixFileMode(nativeSource);
            foreach (string category in new[] { "Cpu", "Integration" })
            {
                string consumer = Path.Combine(parent, "consumer-" + category);
                Assert.Equal(0, (await CommandAsync("git", ["worktree", "add", "--detach", consumer, "HEAD"], root)).Code);
                Directory.CreateDirectory(Path.Combine(consumer, ".fallout"));
                (int Code, string Output) restored = await CommandAsync(dotnet,
                    [Path.Combine(bundle, "metadata/client/_build.dll"), "--target", "RestoreBuildCache", "--build-cache-bundle", bundle, "--categories", category, "--repository-root", consumer, "--root", consumer, "--no-build"], consumer, prebuilt: true);
                Assert.True(restored.Code == 0, restored.Output);
                Assert.DoesNotContain("Execute Build:", restored.Output);
                string name = category == "Cpu" ? "Fixture.Tests" : "Fixture.Tests.Integration";
                string other = category == "Cpu" ? "Fixture.Tests.Integration" : "Fixture.Tests";
                string deployment = Path.Combine(consumer, "tests/Tools/Fixture.Tests/bin", name, "Release/net10.0");
                Assert.False(Directory.Exists(Path.Combine(consumer, "tests/Tools/Fixture.Tests/bin", other)));
                Assert.Equal(nativeMode, File.GetUnixFileMode(Path.Combine(deployment, "native", category.ToLowerInvariant() + "-only.so")));
                Assert.Equal(category == "Integration", File.Exists(Path.Combine(consumer, "artifacts/runtime-support/IntegrationSupport/support-only.txt")));
                (int Code, string Output) tested = await CommandAsync(dotnet, ["msbuild", "tests/Categories/Test" + category + ".proj", "-target:Test"], consumer, prebuilt: true);
                Assert.True(tested.Code == 0, tested.Output);
                Assert.Contains("Passed", tested.Output);
                Assert.False(Directory.Exists(Path.Combine(consumer, "artifacts/test-publish")));
                await CommandAsync("git", ["worktree", "remove", "--force", consumer], root);
            }
            string cpuKey = plan.Actions.Single(action => action.ProjectPath == "tests/Tools/Fixture.Tests/Fixture.Tests.csproj").InputKey;
            string damaged = Directory.EnumerateFiles(Path.Combine(bundle, "entries", cpuKey), "*", SearchOption.AllDirectories).First(file => !file.EndsWith(".json", StringComparison.Ordinal));
            File.AppendAllText(damaged, "corrupt fixture payload");
            string rejected = Path.Combine(parent, "rejected-consumer");
            Assert.Equal(0, (await CommandAsync("git", ["worktree", "add", "--detach", rejected, "HEAD"], root)).Code);
            Directory.CreateDirectory(Path.Combine(rejected, ".fallout"));
            (int Code, string Output) corrupt = await CommandAsync(dotnet, [Path.Combine(bundle, "metadata/client/_build.dll"), "--target", "RestoreBuildCache", "--build-cache-bundle", bundle, "--categories", "Cpu", "--repository-root", rejected, "--root", rejected, "--no-build"], rejected, prebuilt: true);
            Assert.NotEqual(0, corrupt.Code);
            Assert.False(Directory.Exists(Path.Combine(rejected, "artifacts/build/cache/entries")));
            Assert.False(Directory.Exists(Path.Combine(rejected, "tests/Tools/Fixture.Tests/bin")));
            await CommandAsync("git", ["worktree", "remove", "--force", rejected], root);
        }
        finally { Directory.Delete(parent, true); }
    }

    private static async Task<(int Code, string Output)> CommandAsync(string executable, string[] args, string cwd, bool prebuilt = false)
    {
        var start = new ProcessStartInfo(executable) { WorkingDirectory = cwd, UseShellExecute = false, RedirectStandardOutput = true, RedirectStandardError = true };
        foreach (string arg in args) { start.ArgumentList.Add(arg); }
        start.Environment["MSBUILDDISABLENODEREUSE"] = "1";
        start.Environment["DOTNET_CLI_USE_MSBUILD_SERVER"] = "0";
        if (prebuilt) { start.Environment["LUMYTE_PREBUILT_CONSUMER"] = "1"; }
        using Process process = Process.Start(start)!;
        Task<string> stdout = process.StandardOutput.ReadToEndAsync(), stderr = process.StandardError.ReadToEndAsync();
        using var timeout = new CancellationTokenSource(TimeSpan.FromMinutes(6));
        try { await process.WaitForExitAsync(timeout.Token); }
        catch { if (!process.HasExited) { process.Kill(true); await process.WaitForExitAsync(); } throw; }
        return (process.ExitCode, await stdout + await stderr);
    }
    private static string FindRepository()
    {
        for (DirectoryInfo? directory = new(AppContext.BaseDirectory); directory is not null; directory = directory.Parent)
        { if (File.Exists(Path.Combine(directory.FullName, "Lumyte.slnx"))) { return directory.FullName; } }
        throw new DirectoryNotFoundException("Keep isolated test artifacts beneath the repository.");
    }
}

/// <summary>Requires explicit isolated root-runner provisioning and the Linux native fixture toolchain.</summary>
public sealed class CoherentExportFactAttribute : FactAttribute
{
    /// <summary>Never provisions tools or introduces a root-runner project dependency in the CPU test graph.</summary>
    public CoherentExportFactAttribute()
    {
        if (!OperatingSystem.IsLinux() || string.IsNullOrWhiteSpace(Environment.GetEnvironmentVariable("LUMYTE_TEST_NATIVE_RUNNER")))
        { Skip = "Provide LUMYTE_TEST_NATIVE_RUNNER and installed Linux CMake/Ninja/C++ tools for coherent transport verification."; }
    }
}
