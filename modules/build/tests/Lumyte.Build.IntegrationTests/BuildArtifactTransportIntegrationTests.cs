using System.Diagnostics;
using Xunit;

namespace Lumyte.Build.IntegrationTests;

/// <summary>Exercises the ordinary SDK category commands through the real cached coordinator.</summary>
public sealed class BuildArtifactTransportIntegrationTests
{
    /// <summary>Builds through MSBuild, restores deleted DLLs, and creates a cold no-build publication.</summary>
    [NativeRunnerFact]
    public Task BundledClientRestoresAndRunsOriginalProjectsAsync() => ExerciseAsync("Cpu");

    /// <summary>Transfers GPU support, DXC and runtime-only native updates to a project-based consumer.</summary>
    [NativeRunnerFact]
    public Task GpuBundleIncludesSupportAndFreshNativeRuntimeAsync() => ExerciseAsync("Gpu");

    /// <summary>Rejects conflicting native and content destinations before deployment.</summary>
    [NativeRunnerFact]
    public Task NativeContentCollisionFailsClosedAsync() => ExerciseAsync("Cpu", "content");

    /// <summary>Rejects native outputs that would replace the managed test assembly.</summary>
    [NativeRunnerFact]
    public Task NativeManagedCollisionFailsClosedAsync() => ExerciseAsync("Cpu", "managed");

    /// <summary>Rejects two native producers projecting different files to the same destination.</summary>
    [NativeRunnerFact]
    public Task NativeNativeCollisionFailsClosedAsync() => ExerciseAsync("Cpu", "native");

    private static async Task ExerciseAsync(string category, string? collision = null)
    {
        string root = Path.Combine(Path.GetTempPath(), "lumyte-category-cache-" + Guid.NewGuid().ToString("N"));
        string runner = Path.GetFullPath(Environment.GetEnvironmentVariable("LUMYTE_TEST_NATIVE_RUNNER")!);
        string repository = FindRepository();
        string testName = category == "Cpu" ? "Fixture.Tests" : "Fixture.Tests.Gpu";
        string dotnet = Environment.GetEnvironmentVariable("DOTNET_ROOT") is { Length: > 0 } sdk ? Path.Combine(sdk, "dotnet") : "dotnet";
        Directory.CreateDirectory(root);
        try
        {
            void Write(string relative, string content)
            {
                string file = Path.Combine(root, relative); Directory.CreateDirectory(Path.GetDirectoryName(file)!); File.WriteAllText(file, content);
            }
            Write(".gitignore", "artifacts/\n**/bin/\n**/obj/\n.fallout/\n");
            Write("global.json", File.ReadAllText(Path.Combine(repository, "global.json")));
            Write("tests/Categories/Test" + category + ".proj", File.ReadAllText(Path.Combine(repository, "tests/Categories/Test" + category + ".proj")));
            Write("tests/Categories/TestCategory.targets", File.ReadAllText(Path.Combine(repository, "tests/Categories/TestCategory.targets")));
            Write("build/Targets/CategoryCache.targets", File.ReadAllText(Path.Combine(repository, "build/Targets/CategoryCache.targets")));
            Write("build/_build.csproj", "<Project/>");
            Write("modules/build/src/Lumyte.Build/Lumyte.Build.csproj", "<Project/>");
            Write("tests/" + testName + "/" + testName + ".csproj", "<Project Sdk='Microsoft.NET.Sdk'><PropertyGroup><TargetFramework>net10.0</TargetFramework><IsTestProject>true</IsTestProject><IsPublishable>true</IsPublishable><LumyteTestCategory>" + category + "</LumyteTestCategory></PropertyGroup><ItemGroup><PackageReference Include='Microsoft.NET.Test.Sdk' Version='17.14.1'/><PackageReference Include='xunit' Version='2.9.3'/><PackageReference Include='xunit.runner.visualstudio' Version='3.1.5'/></ItemGroup><ItemGroup><None Update='payload.txt' CopyToOutputDirectory='PreserveNewest'/><None Update='publish-only.txt' CopyToOutputDirectory='PreserveNewest' CopyToPublishDirectory='Always'/><LumyteCMakeBuild Include='native'><Id>fixture</Id><CMakeTarget>fixture</CMakeTarget><ArtifactKind>SharedLibrary</ArtifactKind><Generator>Unix Makefiles</Generator></LumyteCMakeBuild><LumyteNativeOutput Include='Library'><Build>fixture</Build><Usage>Runtime;Publish</Usage><Destination>native/current.so</Destination></LumyteNativeOutput><LumyteCMakeBuild Include='publishnative'><Id>publishfixture</Id><CMakeTarget>publishfixture</CMakeTarget><ArtifactKind>SharedLibrary</ArtifactKind><Generator>Unix Makefiles</Generator></LumyteCMakeBuild><LumyteNativeOutput Include='Library'><Build>publishfixture</Build><Usage>Publish</Usage><Destination>native/publish-only.so</Destination></LumyteNativeOutput></ItemGroup></Project>");
            Write("tests/" + testName + "/native/CMakeLists.txt", "cmake_minimum_required(VERSION 3.20)\nproject(fixture LANGUAGES CXX)\nadd_library(fixture SHARED fixture.cpp)\n");
            Write("tests/" + testName + "/native/fixture.cpp", "extern \"C\" int value(){return 1;}\n");
            Write("tests/" + testName + "/publishnative/CMakeLists.txt", "cmake_minimum_required(VERSION 3.20)\nproject(publishfixture LANGUAGES CXX)\nadd_library(publishfixture SHARED fixture.cpp)\n");
            Write("tests/" + testName + "/publishnative/fixture.cpp", "extern \"C\" int value(){return 7;}\n");
            if (collision is not null)
            {
                string projectFile = Path.Combine(root, "tests", testName, testName + ".csproj");
                string projectText = File.ReadAllText(projectFile);
                if (collision == "content") { projectText = projectText.Replace("CopyToPublishDirectory='Always'", "CopyToPublishDirectory='Always' TargetPath='native/publish-only.so'", StringComparison.Ordinal); }
                else
                {
                    string collisionPath = collision == "native" ? "native/current.so" : testName + ".dll";
                    projectText = projectText.Replace("<Destination>native/publish-only.so</Destination>", "<Destination>" + collisionPath + "</Destination>", StringComparison.Ordinal);
                }
                File.WriteAllText(projectFile, projectText);
            }
            Write("tests/" + testName + "/payload.txt", "runtime content");
            Write("tests/" + testName + "/publish-only.txt", "publish content");
            Write("tests/" + testName + "/App.config", "<configuration/>");
            Write("samples/Lumyte.Documentation.Runner/Lumyte.Documentation.Runner.csproj", "<Project Sdk='Microsoft.NET.Sdk'><PropertyGroup><TargetFramework>net10.0</TargetFramework></PropertyGroup></Project>");
            Write("samples/Lumyte.Documentation.Runner/Library.cs", "public class Support {}");
            Write("artifacts/dev-env/dxc/lib/libdxcompiler.so", "dxc fixture");
            Write("Directory.Build.targets", "<Project><Target Name='RejectConsumerCompiler' BeforeTargets='CoreCompile' Condition=\"'$(LUMYTE_PREBUILT_CONSUMER)' == '1'\"><Error Text='Consumer must not compile'/></Target></Project>");
            Write("tests/" + testName + "/Library.cs", "public sealed class Library { [Xunit.Fact] public void Answer() { Xunit.Assert.Equal(42, 40 + 2); } }");
            string projects = "<Project Path='build/_build.csproj'/><Project Path='modules/build/src/Lumyte.Build/Lumyte.Build.csproj'/><Project Path='tests/" + testName + "/" + testName + ".csproj'/><Project Path='samples/Lumyte.Documentation.Runner/Lumyte.Documentation.Runner.csproj'/>";
            Write("Lumyte.slnx", "<Solution>" + projects + "</Solution>");
            Write("Fixture.slnx", "<Solution><Properties Name='Lumyte.Module'><Property Name='SchemaVersion' Value='1'/><Property Name='Id' Value='fixture'/></Properties>" + projects + "</Solution>");
            await CommandAsync("git", ["init", "-q"]);
            await CommandAsync("git", ["add", "."]);
            await CommandAsync("git", ["-c", "user.name=Fixture", "-c", "user.email=fixture@example.invalid", "commit", "-qm", "fixture"]);
            string[] build = ["build", "tests/Categories/Test" + category + ".proj", "-c", "Release", "-p:LUMYTE_BUILD_ASSEMBLY=" + runner];
            Assert.Equal(0, (await CommandAsync(dotnet, build)).Code);
            string[] binaries = Directory.GetFiles(Path.Combine(root, "artifacts/build/variants"), testName + ".dll", SearchOption.AllDirectories);
            Assert.NotEmpty(binaries);
            foreach (string binary in binaries) { File.Delete(binary); }
            (int Code, string Output) warm = await CommandAsync(dotnet, build);
            Assert.Equal(0, warm.Code);
            Assert.Contains("Cache hit:", warm.Output);
            Assert.NotEmpty(Directory.GetFiles(Path.Combine(root, "artifacts/build/variants"), testName + ".dll", SearchOption.AllDirectories));
            string[] prepare = [runner, "--target", "PrepareBuildCache", "--categories", category, "--repository-root", root, "--root", root, "--no-build"];
            (int Code, string Output) publication = await CommandAsync(dotnet, prepare);
            if (collision is not null)
            {
                Assert.NotEqual(0, publication.Code);
                Assert.Contains("Deployment destination collision", publication.Output);
                return;
            }
            Assert.True(publication.Code == 0, publication.Output);
            Assert.DoesNotContain("Execute Build:", publication.Output);
            string deployment = Path.Combine(root, "tests", testName, "bin/Release/net10.0");
            Assert.True(File.Exists(Path.Combine(deployment, testName + ".dll")));
            Assert.False(Directory.Exists(Path.Combine(root, "artifacts/test-publish")));
            if (category == "Gpu")
            {
                byte[] managed = File.ReadAllBytes(Path.Combine(deployment, testName + ".dll"));
                byte[] native = File.ReadAllBytes(Path.Combine(deployment, "native/current.so"));
                byte[] publishNative = File.ReadAllBytes(Path.Combine(deployment, "native/publish-only.so"));
                Write("tests/" + testName + "/native/fixture.cpp", "extern \"C\" int value(){return 200;}\n");
                (int Code, string Output) updated = await CommandAsync(dotnet, [runner, "--target", "PrepareBuildCache", "--categories", "Gpu", "--repository-root", root, "--root", root]);
                Assert.True(updated.Code == 0, updated.Output);
                Assert.Contains("Cache hit: build:tests/" + testName + "/" + testName + ".csproj", updated.Output, StringComparison.OrdinalIgnoreCase);
                Assert.Equal(managed, File.ReadAllBytes(Path.Combine(deployment, testName + ".dll")));
                Assert.NotEqual(native, File.ReadAllBytes(Path.Combine(deployment, "native/current.so")));
                Assert.Equal(publishNative, File.ReadAllBytes(Path.Combine(deployment, "native/publish-only.so")));
                byte[] runtimeAfter = File.ReadAllBytes(Path.Combine(deployment, "native/current.so"));
                Write("tests/" + testName + "/publishnative/fixture.cpp", "extern \"C\" int value(){return 700;}\n");
                (int Code, string Output) publishUpdated = await CommandAsync(dotnet, [runner, "--target", "PrepareBuildCache", "--categories", "Gpu", "--repository-root", root, "--root", root]);
                Assert.True(publishUpdated.Code == 0, publishUpdated.Output);
                Assert.Contains("Cache hit: build:tests/" + testName + "/" + testName + ".csproj", publishUpdated.Output, StringComparison.OrdinalIgnoreCase);
                Assert.Equal(managed, File.ReadAllBytes(Path.Combine(deployment, testName + ".dll")));
                Assert.Equal(runtimeAfter, File.ReadAllBytes(Path.Combine(deployment, "native/current.so")));
                Assert.NotEqual(publishNative, File.ReadAllBytes(Path.Combine(deployment, "native/publish-only.so")));
                Assert.Equal(0, (await CommandAsync("git", ["add", "."])).Code);
                Assert.Equal(0, (await CommandAsync("git", ["-c", "user.name=Fixture", "-c", "user.email=fixture@example.invalid", "commit", "-qm", "native runtime updates"])).Code);
            }
            (int Code, string Output) exported = await CommandAsync(dotnet, [runner, "--target", "ExportBuildCache", "--categories", category, "--repository-root", root, "--root", root, "--no-build"]);
            Assert.True(exported.Code == 0, exported.Output);
            Assert.DoesNotContain("Execute Build:", exported.Output);
            string originalBundle = Path.Combine(root, "artifacts/build-transfer");
            string archive = Path.Combine(root, "artifacts/build-transfer.zip");
            string bundle = Path.Combine(root, "artifacts/downloaded-transfer");
            System.IO.Compression.ZipFile.CreateFromDirectory(originalBundle, archive);
            System.IO.Compression.ZipFile.ExtractToDirectory(archive, bundle);
            if (!OperatingSystem.IsWindows())
            {
                foreach (string file in Directory.GetFiles(bundle, "*", SearchOption.AllDirectories))
                { File.SetUnixFileMode(file, UnixFileMode.UserRead | UnixFileMode.UserWrite | UnixFileMode.GroupRead | UnixFileMode.OtherRead); }
            }
            string consumer = root + "-consumer";
            try
            {
                Assert.Equal(0, (await CommandAsync("git", ["worktree", "add", "--detach", consumer, "HEAD"])).Code);
                Directory.CreateDirectory(Path.Combine(consumer, ".fallout"));
                (int Code, string Output) restored = await CommandAsync(dotnet,
                    [Path.Combine(bundle, "metadata/client/_build.dll"), "--target", "RestoreBuildCache", "--build-cache-bundle", bundle,
                     "--repository-root", consumer, "--root", consumer, "--categories", category, "--no-build"], consumer);
                Assert.True(restored.Code == 0, restored.Output);
                Assert.DoesNotContain("Execute Build:", restored.Output);
                string restoredDeployment = Path.Combine(consumer, "tests", testName, "bin/Release/net10.0");
                Assert.Equal("runtime content", File.ReadAllText(Path.Combine(restoredDeployment, "payload.txt")));
                Assert.True(File.Exists(Path.Combine(restoredDeployment, testName + ".dll.config")));
                Assert.Equal("publish content", File.ReadAllText(Path.Combine(restoredDeployment, "publish-only.txt")));
                Assert.Equal(File.ReadAllBytes(Path.Combine(deployment, "native/publish-only.so")), File.ReadAllBytes(Path.Combine(restoredDeployment, "native/publish-only.so")));
                if (!OperatingSystem.IsWindows())
                { Assert.Equal(File.GetUnixFileMode(Path.Combine(deployment, "native/current.so")), File.GetUnixFileMode(Path.Combine(restoredDeployment, "native/current.so"))); }
                if (category == "Gpu")
                {
                    Assert.True(File.Exists(Path.Combine(consumer, "artifacts/runtime-support/DocumentationRunner/Lumyte.Documentation.Runner.dll")));
                    if (OperatingSystem.IsLinux()) { Assert.Equal("dxc fixture", File.ReadAllText(Path.Combine(consumer, "artifacts/dev-env/dxc/lib/libdxcompiler.so"))); }
                }
                (int Code, string Output) tested = await CommandAsync(dotnet, ["msbuild", "tests/Categories/Test" + category + ".proj", "-target:Test"], consumer);
                Assert.True(tested.Code == 0, tested.Output);
                Assert.Contains("Passed", tested.Output);
                Assert.False(Directory.Exists(Path.Combine(consumer, "artifacts/test-publish")));
            }
            finally
            {
                if (Directory.Exists(consumer)) { await CommandAsync("git", ["worktree", "remove", "--force", consumer]); }
            }
            Directory.Delete(Path.Combine(root, "artifacts/build/cache/entries"), true);
            (int Code, string Output) missing = await CommandAsync(dotnet, [runner, "--target", "RestoreBuildCache", "--categories", category, "--repository-root", root, "--root", root, "--no-build"]);
            Assert.NotEqual(0, missing.Code);
            Assert.DoesNotContain("Execute Build:", missing.Output);
        }
        finally { Directory.Delete(root, true); }

        async Task<(int Code, string Output)> CommandAsync(string executable, string[] arguments, string? workingDirectory = null)
        {
            var start = new ProcessStartInfo(executable) { WorkingDirectory = workingDirectory ?? root, RedirectStandardOutput = true, RedirectStandardError = true };
            foreach (string argument in arguments) { start.ArgumentList.Add(argument); }
            start.Environment["LUMYTE_BUILD_ASSEMBLY"] = runner;
            start.Environment["LUMYTE_ENV_ROOT"] = Path.Combine(root, "artifacts/dev-env");
            if (workingDirectory is not null) { start.Environment["LUMYTE_PREBUILT_CONSUMER"] = "1"; }
            using Process process = Process.Start(start)!;
            Task<string> stdout = process.StandardOutput.ReadToEndAsync(); Task<string> stderr = process.StandardError.ReadToEndAsync();
            using var timeout = new CancellationTokenSource(TimeSpan.FromMinutes(3));
            try { await process.WaitForExitAsync(timeout.Token); }
            catch { if (!process.HasExited) { process.Kill(true); await process.WaitForExitAsync(); } throw; }
            return (process.ExitCode, await stdout + await stderr);
        }
    }
    private static string FindRepository()
    {
        if (Environment.GetEnvironmentVariable("LUMYTE_TEST_REPOSITORY_ROOT") is { Length: > 0 } root) { return Path.GetFullPath(root); }
        for (DirectoryInfo? directory = new(AppContext.BaseDirectory); directory is not null; directory = directory.Parent)
        {
            if (File.Exists(Path.Combine(directory.FullName, "Lumyte.slnx"))) { return directory.FullName; }
        }
        throw new DirectoryNotFoundException("Repository checkout is required.");
    }
}
