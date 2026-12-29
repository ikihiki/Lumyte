using Lumyte.Build.Execution;
using Xunit;

namespace Lumyte.Build.IntegrationTests;

/// <summary>Runs real coordinator distribution for a project with both native and managed build actions.</summary>
public sealed class FullBuildNativeDistributionIntegrationTests
{
    /// <summary>Native producers cannot be mistaken for the managed publication root on cold or warm execution.</summary>
    [NativeRunnerFact]
    public Task NativeOwningRootPublishesColdAndWarmThroughCoordinatorAsync() => PublishNativeAsync(false);

    /// <summary>Transitive runtime and publication assets remain present after distribution and cache restoration.</summary>
    [NativeRunnerFact]
    public Task TransitiveNativeAssetsPublishAndRestoreAsync() => PublishNativeAsync(true);

    /// <summary>Build-only project references do not leak their native assets into the product distribution.</summary>
    [NativeRunnerFact]
    public Task ToolOnlyNativeAssetsAreNotPublishedAsync() => PublishNativeAsync(true, true);

    private static async Task PublishNativeAsync(bool transitive, bool toolOnly = false)
    {
        string root = Path.Combine(Path.GetTempPath(), "lumyte-native-distribution-" + Guid.NewGuid().ToString("N"));
        string runner = Path.GetFullPath(Environment.GetEnvironmentVariable("LUMYTE_TEST_NATIVE_RUNNER")!);
        string dotnet = Environment.GetEnvironmentVariable("DOTNET_ROOT") is { Length: > 0 } sdk ? Path.Combine(sdk, "dotnet") : "dotnet";
        Directory.CreateDirectory(root);
        try
        {
            void Write(string path, string text)
            {
                string file = Path.Combine(root, path);
                Directory.CreateDirectory(Path.GetDirectoryName(file)!);
                File.WriteAllText(file, text);
            }
            Write(".gitignore", "artifacts/\n**/bin/\n**/obj/\n");
            Write("Tiny.csproj", """
                <Project Sdk="Microsoft.NET.Sdk"><PropertyGroup><TargetFramework>net10.0</TargetFramework><DefaultItemExcludes>$(DefaultItemExcludes);artifacts/**</DefaultItemExcludes></PropertyGroup><ItemGroup>
                <LumyteCMakeBuild Include="native"><Id>tiny</Id><CMakeTarget>tiny</CMakeTarget><ArtifactKind>SharedLibrary</ArtifactKind><Generator>Unix Makefiles</Generator></LumyteCMakeBuild>
                <LumyteNativeOutput Include="Library"><Build>tiny</Build><Usage>Runtime;Publish</Usage><Destination>native/current.so</Destination></LumyteNativeOutput>
                </ItemGroup></Project>
                """);
            Write("Tiny.slnx", "<Solution><Properties Name='Lumyte.Module'><Property Name='SchemaVersion' Value='1'/><Property Name='Id' Value='tiny'/></Properties><Project Path='Tiny.csproj'/></Solution>");
            if (transitive)
            {
                string original = File.ReadAllText(Path.Combine(root, "Tiny.csproj"));
                string declaration = original[original.IndexOf("<ItemGroup>", StringComparison.Ordinal)..original.IndexOf("</Project>", StringComparison.Ordinal)];
                Write("Dependency/Native.csproj", "<Project Sdk='Microsoft.NET.Sdk'><PropertyGroup><TargetFramework>net10.0</TargetFramework></PropertyGroup>" + declaration.Replace("Include=\"native\"", "Include=\"../native\"", StringComparison.Ordinal) + "</Project>");
                Write("Tiny.csproj", "<Project Sdk='Microsoft.NET.Sdk'><PropertyGroup><TargetFramework>net10.0</TargetFramework><EnableDefaultCompileItems>false</EnableDefaultCompileItems><DefaultItemExcludes>$(DefaultItemExcludes);artifacts/**</DefaultItemExcludes></PropertyGroup><ItemGroup><Compile Include='Class.cs'/><ProjectReference Include='Dependency/Native.csproj'" + (toolOnly ? " ReferenceOutputAssembly='false'" : "") + "/></ItemGroup></Project>");
                string solution = Path.Combine(root, "Tiny.slnx");
                File.WriteAllText(solution, File.ReadAllText(solution).Replace("</Solution>", "<Project Path='Dependency/Native.csproj'/></Solution>", StringComparison.Ordinal));
            }
            Write("Class.cs", "public class Tiny {}");
            Write("native/CMakeLists.txt", "cmake_minimum_required(VERSION 3.20)\nproject(tiny LANGUAGES CXX)\nadd_library(tiny SHARED tiny.cpp)\n");
            Write("native/tiny.cpp", "extern \"C\" int value(){return 1;}\n");
            await ProcessRunner.RunAsync("git", ["init", "-q"], root, default);
            await ProcessRunner.RunAsync("git", ["add", "."], root, default);
            await ProcessRunner.RunAsync("git", ["-c", "user.name=Fixture", "-c", "user.email=f@example.invalid", "commit", "-qm", "fixture"], root, default);
            string output = Path.Combine(root, "artifacts/publish");
            string[] arguments = [runner, "--target", "Publish", "--root", root, "--repository-root", root, "--project", root, "--output", output, "--dotnet-path", dotnet];
            string cold = await ProcessRunner.RunAsync(dotnet, arguments, root, default);
            Assert.Contains("Execute Build: native:", cold);
            Assert.True(File.Exists(Path.Combine(output, "Tiny.dll")));
            string native = Path.Combine(output, "native/current.so");
            Assert.Equal(!toolOnly, File.Exists(native));
            byte[] nativeBytes = toolOnly ? [] : File.ReadAllBytes(native);
            UnixFileMode? nativeMode = OperatingSystem.IsWindows() || toolOnly ? null : File.GetUnixFileMode(native);
            Directory.Delete(output, true);
            string warm = await ProcessRunner.RunAsync(dotnet, arguments.Concat(["--no-build", "--no-restore"]), root, default);
            Assert.Contains("Stage cache hit: publish:Tiny.csproj", warm);
            Assert.DoesNotContain("Execute Build:", warm);
            Assert.True(File.Exists(Path.Combine(output, "Tiny.dll")));
            Assert.Equal(!toolOnly, File.Exists(native));
            if (!toolOnly)
            {
                Assert.Equal(nativeBytes, File.ReadAllBytes(native));
                if (!OperatingSystem.IsWindows()) { Assert.Equal(nativeMode!.Value, File.GetUnixFileMode(native)); }
            }
        }
        finally { Directory.Delete(root, true); }
    }
    /// <summary>Directory-valued selectors preserve dotnet-compatible Compile and PackPrebuilt behavior.</summary>
    [NativeRunnerFact]
    public async Task DirectoryProjectCompilesThenPacksPrebuiltAsync()
    {
        string root = Path.Combine(Path.GetTempPath(), "lumyte-directory-project-" + Guid.NewGuid().ToString("N"));
        string runner = Path.GetFullPath(Environment.GetEnvironmentVariable("LUMYTE_TEST_NATIVE_RUNNER")!);
        string dotnet = Environment.GetEnvironmentVariable("DOTNET_ROOT") is { Length: > 0 } sdk ? Path.Combine(sdk, "dotnet") : "dotnet";
        Directory.CreateDirectory(root);
        try
        {
            File.WriteAllText(Path.Combine(root, ".gitignore"), "artifacts/\n**/bin/\n**/obj/\n.fallout/\n");
            File.WriteAllText(Path.Combine(root, "Tiny.csproj"), "<Project Sdk='Microsoft.NET.Sdk'><PropertyGroup><TargetFramework>net10.0</TargetFramework><DefaultItemExcludes>$(DefaultItemExcludes);artifacts/**</DefaultItemExcludes></PropertyGroup></Project>");
            File.WriteAllText(Path.Combine(root, "Tiny.slnx"), "<Solution><Properties Name='Lumyte.Module'><Property Name='SchemaVersion' Value='1'/><Property Name='Id' Value='tiny'/></Properties><Project Path='Tiny.csproj'/></Solution>");
            File.WriteAllText(Path.Combine(root, "Class.cs"), "public class Tiny {}");
            await ProcessRunner.RunAsync("git", ["init", "-q"], root, default);
            await ProcessRunner.RunAsync("git", ["add", "."], root, default);
            await ProcessRunner.RunAsync("git", ["-c", "user.name=Fixture", "-c", "user.email=f@example.invalid", "commit", "-qm", "fixture"], root, default);
            string[] common = ["--root", root, "--repository-root", root, "--project", root, "--dotnet-path", dotnet];
            await ProcessRunner.RunAsync(dotnet, new[] { runner, "--target", "Compile" }.Concat(common), root, default);
            string prepared = Path.GetDirectoryName(Directory.GetFiles(Path.Combine(root, "artifacts/build/variants"), "Tiny.dll", SearchOption.AllDirectories)
                .First(path => path.Contains(Path.DirectorySeparatorChar + "bin" + Path.DirectorySeparatorChar, StringComparison.Ordinal)))!;
            string output = Path.Combine(root, "artifacts/nuget");
            string pack = await ProcessRunner.RunAsync(dotnet, new[] { runner, "--target", "PackPrebuilt" }.Concat(common)
                .Concat(["--no-build", "--prepared-output-directory", prepared, "--output", output]), root, default);
            Assert.DoesNotContain("Execute Build:", pack);
            Assert.Single(Directory.GetFiles(output, "*.nupkg"));
        }
        finally { Directory.Delete(root, true); }
    }
    /// <summary>Normal prebuilt Pack consumes the isolated build artifact rather than conventional bin outputs.</summary>
    [NativeRunnerFact]
    public async Task DirectoryProjectCompilesThenPacksCachedWithoutConventionalOutputsAsync()
    {
        string root = Path.Combine(Path.GetTempPath(), "lumyte-directory-project-" + Guid.NewGuid().ToString("N"));
        string runner = Path.GetFullPath(Environment.GetEnvironmentVariable("LUMYTE_TEST_NATIVE_RUNNER")!);
        string dotnet = Environment.GetEnvironmentVariable("DOTNET_ROOT") is { Length: > 0 } sdk ? Path.Combine(sdk, "dotnet") : "dotnet";
        Directory.CreateDirectory(root);
        try
        {
            File.WriteAllText(Path.Combine(root, ".gitignore"), "artifacts/\n**/bin/\n**/obj/\n.fallout/\n");
            File.WriteAllText(Path.Combine(root, "Tiny.csproj"), "<Project Sdk='Microsoft.NET.Sdk'><PropertyGroup><TargetFramework>net10.0</TargetFramework><DefaultItemExcludes>$(DefaultItemExcludes);artifacts/**</DefaultItemExcludes></PropertyGroup></Project>");
            File.WriteAllText(Path.Combine(root, "Tiny.slnx"), "<Solution><Properties Name='Lumyte.Module'><Property Name='SchemaVersion' Value='1'/><Property Name='Id' Value='tiny'/></Properties><Project Path='Tiny.csproj'/></Solution>");
            File.WriteAllText(Path.Combine(root, "Class.cs"), "public class Tiny {}");
            await ProcessRunner.RunAsync("git", ["init", "-q"], root, default);
            await ProcessRunner.RunAsync("git", ["add", "."], root, default);
            await ProcessRunner.RunAsync("git", ["-c", "user.name=Fixture", "-c", "user.email=f@example.invalid", "commit", "-qm", "fixture"], root, default);
            string[] common = ["--root", root, "--repository-root", root, "--project", root, "--dotnet-path", dotnet, "--host-only"];
            await ProcessRunner.RunAsync(dotnet, new[] { runner, "--target", "Compile" }.Concat(common), root, default);
            Assert.False(Directory.Exists(Path.Combine(root, "bin")));
            foreach (string directory in Directory.GetDirectories(Path.Combine(root, "artifacts/build/variants")))
            {
                foreach (string child in new[] { "bin", "obj/Release" })
                {
                    string outputs = Path.Combine(directory, child);
                    if (Directory.Exists(outputs)) { Directory.Delete(outputs, true); }
                }
            }
            string output = Path.Combine(root, "artifacts/nuget");
            string pack = await ProcessRunner.RunAsync(dotnet, new[] { runner, "--target", "Pack" }.Concat(common)
                .Concat(["--no-build", "--no-restore", "--output", output]), root, default);
            Assert.DoesNotContain("Execute Build:", pack);
            Assert.Single(Directory.GetFiles(output, "*.nupkg"));
            Directory.Delete(output, true);
            Directory.Delete(Path.Combine(root, "artifacts/pack"), true);
            string warm = await ProcessRunner.RunAsync(dotnet, new[] { runner, "--target", "Pack" }.Concat(common)
                .Concat(["--no-build", "--no-restore", "--output", output]), root, default);
            Assert.Contains("Stage cache hit: pack:Tiny.csproj", warm);
            Assert.DoesNotContain("Execute Build:", warm);
            Assert.Single(Directory.GetFiles(output, "*.nupkg"));
            Directory.Delete(Path.Combine(root, "artifacts/build/cache/entries"), true);
            Directory.Delete(Path.Combine(root, "artifacts/build/variants"), true);
            InvalidOperationException missing = await Assert.ThrowsAsync<InvalidOperationException>(() => ProcessRunner.RunAsync(dotnet,
                new[] { runner, "--target", "Pack" }.Concat(common).Concat(["--no-build", "--no-restore", "--output", output]), root, default));
            Assert.Contains("RequirePrebuilt", missing.Message);
            Assert.DoesNotContain("Execute Build:", missing.Message);
        }
        finally { Directory.Delete(root, true); }
    }

}
