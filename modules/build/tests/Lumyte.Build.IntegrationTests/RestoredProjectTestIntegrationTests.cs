using System.Collections.Immutable;
using Lumyte.Build.Artifacts;
using Lumyte.Build.Execution;
using Lumyte.Build.Planning;
using Xunit;

namespace Lumyte.Build.IntegrationTests;

/// <summary>Verifies ordinary project-based dotnet test consumes the shared build artifact entry.</summary>
public sealed class RestoredProjectTestIntegrationTests
{
    /// <summary>Restores bin and complete SDK obj metadata without a test export or compiler execution.</summary>
    [Fact]
    public async Task ProjectTestRunsFromTheBuildArtifactEntryAsync()
    {
        string root = Path.Combine(Path.GetTempPath(), "restored-project-test-" + Guid.NewGuid().ToString("N"));
        Directory.CreateDirectory(root);
        try
        {
            File.WriteAllText(Path.Combine(root, "Fixture.csproj"), """
                <Project Sdk="Microsoft.NET.Sdk"><PropertyGroup><TargetFramework>net10.0</TargetFramework><IsTestProject>true</IsTestProject><EnableDefaultItems>false</EnableDefaultItems></PropertyGroup><ItemGroup>
                <Compile Include="Tests.cs"/><PackageReference Include="Microsoft.NET.Test.Sdk" Version="17.14.1"/><PackageReference Include="xunit" Version="2.9.3"/><PackageReference Include="xunit.runner.visualstudio" Version="3.1.5"/>
                </ItemGroup></Project>
                """);
            File.WriteAllText(Path.Combine(root, "Tests.cs"), "public class Tests { [Xunit.Fact] public void Restored() => Xunit.Assert.Equal(42, 42); }");
            string dotnet = Environment.GetEnvironmentVariable("DOTNET_ROOT") is { } sdk ? Path.Combine(sdk, "dotnet") : "dotnet";
            ImmutableArray<InputFile> inputs = Fingerprint.Capture(root, ["Fixture.csproj", "Tests.cs"]);
            var action = new PlannedAction("fixture", ActionKind.Build, "Fixture.csproj", "Release", Fingerprint.Compute(inputs), [], [])
            {
                OutputDirectories = ["artifacts/variant/bin/Release/net10.0", "artifacts/variant/obj"],
                Properties = ImmutableDictionary<string, string>.Empty
                    .Add("BaseOutputPath", "artifacts/variant/bin/")
                    .Add("BaseIntermediateOutputPath", "artifacts/variant/obj/"),
            };
            var plan = new BuildPlan(1, "base", "head", Fingerprint.Compute(inputs), [action]) { Inputs = inputs };
            await new PlanExecutor(root, dotnetPath: dotnet).ExecuteAsync(plan, [action.Id], default);
            Directory.Delete(Path.Combine(root, "artifacts/variant"), true);
            var store = new ArtifactStore(root);
            Assert.True(store.TryRestore(action.InputKey, action.OutputDirectories, out _, new Dictionary<string, string>
            {
                [action.OutputDirectories[0]] = "bin/Release/net10.0",
                [action.OutputDirectories[1]] = "obj",
            }));
            string result = await ProcessRunner.RunAsync(dotnet, ["test", "Fixture.csproj", "-c", "Release", "--no-build", "--no-restore"], root, default);
            Assert.Contains("Passed", result);
            Assert.False(Directory.Exists(Path.Combine(root, "artifacts/variant")));
            Assert.Single(Directory.GetDirectories(Path.Combine(root, "artifacts/build/cache/entries")));
        }
        finally { Directory.Delete(root, true); }
    }
    /// <summary>Normal CLI restoration discovers an ancestor entry and makes the original project runnable.</summary>
    [NativeRunnerFact]
    public async Task CliRestoresAncestorAndRunsOriginalProjectAsync()
    {
        string runner = Path.GetFullPath(Environment.GetEnvironmentVariable("LUMYTE_TEST_NATIVE_RUNNER")!);
        string dotnet = Environment.GetEnvironmentVariable("DOTNET_ROOT") is { } sdk ? Path.Combine(sdk, "dotnet") : "dotnet";
        string root = Path.Combine(Path.GetTempPath(), "git-project-cache-" + Guid.NewGuid().ToString("N"));
        Directory.CreateDirectory(Path.Combine(root, ".fallout"));
        try
        {
            File.WriteAllText(Path.Combine(root, "Fixture.csproj"), """
                <Project Sdk="Microsoft.NET.Sdk"><PropertyGroup><TargetFramework>net10.0</TargetFramework><IsTestProject>true</IsTestProject><EnableDefaultItems>false</EnableDefaultItems></PropertyGroup><ItemGroup>
                <Compile Include="Tests.cs"/><PackageReference Include="Microsoft.NET.Test.Sdk" Version="17.14.1"/><PackageReference Include="xunit" Version="2.9.3"/><PackageReference Include="xunit.runner.visualstudio" Version="3.1.5"/>
                <Compile Include="fixtures/Shared.cs"/>
                <ProjectReference Include="library/Library.csproj"/>
                <LumyteCMakeBuild Include="native" Id="tiny" CMakeTarget="tiny" ArtifactKind="SharedLibrary"/>
                <LumyteNativeOutput Include="Library" Build="tiny" Usage="Runtime"/>
                </ItemGroup></Project>
                """);
            File.WriteAllText(Path.Combine(root, "Tests.cs"), "public class Tests { [System.Runtime.InteropServices.DllImport(\"tiny\")] private static extern int answer(); [Xunit.Fact] public void Native() => Xunit.Assert.Equal(Library.Value.Answer, answer()); }");
            Directory.CreateDirectory(Path.Combine(root, "fixtures"));
            File.WriteAllText(Path.Combine(root, "fixtures/Shared.cs"), "public static class FixtureInput { public static int Answer => 42; }");
            Directory.CreateDirectory(Path.Combine(root, "library"));
            File.WriteAllText(Path.Combine(root, "library/Library.csproj"), "<Project Sdk='Microsoft.NET.Sdk'><PropertyGroup><TargetFramework>net10.0</TargetFramework></PropertyGroup></Project>");
            File.WriteAllText(Path.Combine(root, "library/Value.cs"), "namespace Library; public static class Value { public static int Answer => 42; }");
            Directory.CreateDirectory(Path.Combine(root, "native"));
            File.WriteAllText(Path.Combine(root, "native/CMakeLists.txt"), "cmake_minimum_required(VERSION 3.20)\nproject(tiny LANGUAGES CXX)\nadd_library(tiny SHARED tiny.cpp)\nset_target_properties(tiny PROPERTIES WINDOWS_EXPORT_ALL_SYMBOLS ON)\n");
            File.WriteAllText(Path.Combine(root, "native/tiny.cpp"), "extern \"C\" int answer(){return 42;}");
            File.WriteAllText(Path.Combine(root, "Module.slnx"), "<Solution><Properties Name='Lumyte.Module'><Property Name='Id' Value='fixture'/><Property Name='SchemaVersion' Value='1'/></Properties><Project Path='Fixture.csproj'/></Solution>");
            Directory.CreateDirectory(Path.Combine(root, "second"));
            File.WriteAllText(Path.Combine(root, "second/Second.csproj"), """
                <Project Sdk="Microsoft.NET.Sdk"><PropertyGroup><TargetFramework>net10.0</TargetFramework><IsTestProject>true</IsTestProject><EnableDefaultItems>false</EnableDefaultItems></PropertyGroup><ItemGroup>
                <Compile Include="Tests.cs"/><PackageReference Include="Microsoft.NET.Test.Sdk" Version="17.14.1"/><PackageReference Include="xunit" Version="2.9.3"/><PackageReference Include="xunit.runner.visualstudio" Version="3.1.5"/>
                </ItemGroup></Project>
                """);
            File.WriteAllText(Path.Combine(root, "second/Tests.cs"), "public class Tests { [Xunit.Fact] public void Other() => Xunit.Assert.True(true); }");
            File.WriteAllText(Path.Combine(root, "Module.slnx"), "<Solution><Properties Name='Lumyte.Module'><Property Name='Id' Value='fixture'/><Property Name='SchemaVersion' Value='1'/></Properties><Project Path='Fixture.csproj'/><Project Path='second/Second.csproj'/><Project Path='library/Library.csproj'/></Solution>");
            Directory.CreateDirectory(Path.Combine(root, "tests/Categories"));
            File.WriteAllText(Path.Combine(root, "tests/Categories/TestIntegration.proj"), """
                <Project><Target Name="CollectProjects"><ItemGroup>
                <ProjectReference Include="../../Fixture.csproj;../../second/Second.csproj" TestAssembly="true"/>
                <ProjectReference Include="../../library/Library.csproj" TestAssembly="false" Publication="_support/Library"/>
                </ItemGroup></Target></Project>
                """);
            File.WriteAllText(Path.Combine(root, "Directory.Build.targets"), "<Project><Target Name='ForbidConsumerCompiler' BeforeTargets='CoreCompile' Condition=\"'$(LUMYTE_FIXTURE_FORBID_COMPILERS)' == '1'\"><Error Text='Consumer must not compile'/></Target></Project>");
            File.WriteAllText(Path.Combine(root, ".gitignore"), "artifacts/\nbin/\nobj/\n.fallout/\n");
            await ProcessRunner.RunAsync("git", ["init", "-q"], root, default);
            await ProcessRunner.RunAsync("git", ["add", "."], root, default);
            await ProcessRunner.RunAsync("git", ["-c", "user.name=Fixture", "-c", "user.email=fixture@example.invalid", "commit", "-qm", "baseline"], root, default);
            string parent = (await ProcessRunner.RunAsync("git", ["rev-parse", "HEAD"], root, default)).Trim();
            await RunAsync("Compile");
            await RunAsync("Compile", "second/Second.csproj");
            await ProcessRunner.RunAsync("git", ["-c", "user.name=Fixture", "-c", "user.email=fixture@example.invalid", "commit", "--allow-empty", "-qm", "new revision"], root, default);
            Directory.Delete(Path.Combine(root, "artifacts/build/variants"), true);
            string restored = await RunAsync("RestoreBuildCache");
            Assert.Contains("Git artifact candidate: " + parent, restored);
            Assert.DoesNotContain("Execute Build:", restored);
            string tests = await ProcessRunner.RunAsync(dotnet, ["test", "Fixture.csproj", "-c", "Release", "--no-build", "--no-restore"], root, default);
            Assert.Contains("Passed", tests);
            string secondTests = await ProcessRunner.RunAsync(dotnet, ["test", "second/Second.csproj", "-c", "Release", "--no-build", "--no-restore"], root, default);
            Assert.Contains("Passed", secondTests);
            Assert.Contains("Restored SDK project outputs: second/Second.csproj", restored);
            Assert.False(Directory.Exists(Path.Combine(root, "library/bin")));
            Assert.DoesNotContain("Restored SDK project outputs: library/Library.csproj", restored);
            string unified = await ProcessRunner.RunAsync(dotnet,
                [runner, "--target", "Test", "--project", "Fixture.csproj", "--repository-root", root, "--root", root, "--no-build", "--no-restore"], root, default);
            Assert.Contains("Completed 1 selected test variants.", unified);
            Assert.DoesNotContain("Execute Publish", unified);
            Assert.False(Directory.Exists(Path.Combine(root, "artifacts/test-cache")));
            Assert.False(Directory.Exists(Path.Combine(root, "artifacts/test-publish")));
            string exported = await RunAsync("ExportBuildCache");
            Assert.DoesNotContain("Execute Build:", exported);
            string toolEnvironment = Path.Combine(root, "artifacts/mock-env");
            Directory.CreateDirectory(Path.Combine(toolEnvironment, "dxc/lib"));
            File.WriteAllText(Path.Combine(toolEnvironment, "dxc/lib/fixture.so"), "runtime-tool");
            string categoryExport = await ProcessRunner.RunAsync(dotnet,
                [runner, "--target", "ExportBuildCache", "--categories", "Integration", "--output", "artifacts/category-transfer", "--repository-root", root, "--root", root, "--no-build"], root, default, new Dictionary<string, string> { ["LUMYTE_ENV_ROOT"] = toolEnvironment });
            Assert.DoesNotContain("Execute Build:", categoryExport);
            string consumer = root + "-consumer";
            try
            {
                await ProcessRunner.RunAsync("git", ["worktree", "add", "--detach", consumer, "HEAD"], root, default);
                Directory.CreateDirectory(Path.Combine(consumer, ".fallout"));
                var forbidden = new Dictionary<string, string> { ["LUMYTE_FIXTURE_FORBID_COMPILERS"] = "1" };
                InvalidOperationException unknown = await Assert.ThrowsAsync<InvalidOperationException>(() => ProcessRunner.RunAsync(dotnet,
                    [runner, "--target", "RestoreBuildCache", "--build-cache-bundle", Path.Combine(root, "artifacts/build-transfer"), "--categories", "Gpu", "--repository-root", consumer, "--root", consumer, "--no-build"], consumer, default, forbidden));
                Assert.Contains("No transferred projects match", unknown.Message);
                Assert.False(Directory.Exists(Path.Combine(consumer, "artifacts/build/cache")));
                string imported = await ProcessRunner.RunAsync(dotnet,
                    [runner, "--target", "RestoreBuildCache", "--build-cache-bundle", Path.Combine(root, "artifacts/build-transfer"), "--repository-root", consumer, "--root", consumer, "--no-build"], consumer, default, forbidden);
                Assert.DoesNotContain("Execute Build:", imported);
                Assert.Contains("Restored SDK project outputs: second/Second.csproj", imported);
                foreach (string project in new[] { "Fixture.csproj", "second/Second.csproj" })
                {
                    string consumed = await ProcessRunner.RunAsync(dotnet, ["test", project, "-c", "Release", "--no-build", "--no-restore"], consumer, default, forbidden);
                    Assert.Contains("Passed", consumed);
                }
                Assert.False(Directory.Exists(Path.Combine(consumer, "artifacts/test-publish")));
                Assert.False(Directory.Exists(Path.Combine(consumer, "artifacts/test-cache")));
                Assert.False(Directory.Exists(Path.Combine(consumer, "library/bin")));
                string categoryRestore = await ProcessRunner.RunAsync(dotnet,
                    [runner, "--target", "RestoreBuildCache", "--build-cache-bundle", Path.Combine(root, "artifacts/category-transfer"), "--categories", "Integration", "--repository-root", consumer, "--root", consumer, "--no-build"], consumer, default, forbidden);
                Assert.DoesNotContain("Execute Build:", categoryRestore);
                Assert.True(File.Exists(Path.Combine(consumer, "artifacts/runtime-support/Library/Library.dll")));
                Assert.Equal("runtime-tool", File.ReadAllText(Path.Combine(consumer, "artifacts/dev-env/dxc/lib/fixture.so")));
                File.AppendAllText(Path.Combine(consumer, "fixtures/Shared.cs"), "\n// changed source\n");
                InvalidOperationException stale = await Assert.ThrowsAsync<InvalidOperationException>(() => ProcessRunner.RunAsync(dotnet,
                    [runner, "--target", "RestoreBuildCache", "--build-cache-bundle", Path.Combine(root, "artifacts/build-transfer"), "--repository-root", consumer, "--root", consumer, "--no-build"], consumer, default, forbidden));
                Assert.Contains("Build transfer source changed", stale.Message);
            }
            finally
            {
                if (Directory.Exists(consumer))
                { await ProcessRunner.RunAsync("git", ["worktree", "remove", "--force", consumer], root, default); }
            }
        }
        finally { Directory.Delete(root, true); }

        Task<string> RunAsync(string target, string project = "Fixture.csproj") => ProcessRunner.RunAsync(dotnet,
            new[] { runner, "--target", target, "--repository-root", root, "--root", root }
                .Concat(target is "RestoreBuildCache" or "ExportBuildCache" ? new[] { "--projects-json", "[\"Fixture.csproj\",\"second/Second.csproj\"]" } : new[] { "--project", project })
                .Concat(target == "ExportBuildCache" ? new[] { "--no-build" } : Array.Empty<string>()), root, default);
    }

}
