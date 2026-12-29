using System.Diagnostics;
using System.Text.Json;
using Xunit;

namespace Lumyte.Build.IntegrationTests;

/// <summary>Exercises strict CPU verification through the provisioned root CLI.</summary>
public sealed class CiCpuIntegrationTests
{
    /// <summary>Verifies real CPU success, empty selection, and explicit errors without routing.</summary>
    [NativeRunnerFact]
    public async Task CliExecutesWithoutTemporaryRoutingAsync()
    {
        string runner = Path.GetFullPath(Environment.GetEnvironmentVariable("LUMYTE_TEST_NATIVE_RUNNER")!);
        string dotnet = Environment.GetEnvironmentVariable("DOTNET_HOST_PATH")
            ?? (Environment.GetEnvironmentVariable("DOTNET_ROOT") is { Length: > 0 } sdk ? Path.Combine(sdk, "dotnet") : "dotnet");
        string root = Path.Combine(Path.GetTempPath(), "lumyte-ci-cpu-" + Guid.NewGuid().ToString("N"));
        Directory.CreateDirectory(root);
        Directory.CreateDirectory(Path.Combine(root, ".fallout"));
        string planPath = Path.Combine(root, "artifacts", "plans", "cpu.json");
        try
        {
            File.WriteAllText(Path.Combine(root, ".gitignore"), "/bin/\n/obj/\n/artifacts/\n/.fallout/\n");
            File.WriteAllText(Path.Combine(root, "Module.slnx"), "<Solution><Properties Name='Lumyte.Module'><Property Name='Id' Value='fixture'/><Property Name='SchemaVersion' Value='1'/></Properties><Project Path='Cpu.csproj'/><Project Path='Dependency/Lib.csproj'/></Solution>");
            string project = Path.Combine(root, "Cpu.csproj");
            File.WriteAllText(project, """
                <Project Sdk="Microsoft.NET.Sdk"><PropertyGroup><TargetFramework>net10.0</TargetFramework><EnableDefaultCompileItems>false</EnableDefaultCompileItems><EnableDefaultNoneItems>false</EnableDefaultNoneItems><IsTestProject>true</IsTestProject><LumyteTestCategory>Cpu</LumyteTestCategory></PropertyGroup><ItemGroup>
                <ProjectReference Include="Dependency/Lib.csproj"/><Compile Include="Cpu.cs"/><PackageReference Include="Microsoft.NET.Test.Sdk" Version="17.14.1"/>
                <PackageReference Include="xunit" Version="2.9.3"/>
                <PackageReference Include="xunit.runner.visualstudio" Version="3.1.5"/>
                </ItemGroup></Project>
                """);
            Directory.CreateDirectory(Path.Combine(root, "Dependency"));
            File.WriteAllText(Path.Combine(root, "Dependency", "Lib.csproj"), "<Project Sdk='Microsoft.NET.Sdk'><PropertyGroup><TargetFramework>net10.0</TargetFramework></PropertyGroup><ItemGroup><LumyteCMakeBuild Include='native' Id='generated' CMakeTarget='tiny' ArtifactKind='SharedLibrary'/><LumyteNativeOutput Include='Bindings.cs' Origin='BuildOutput' Build='generated' Usage='Compile'/></ItemGroup></Project>");
            Directory.CreateDirectory(Path.Combine(root, "Dependency", "native"));
            File.WriteAllText(Path.Combine(root, "Dependency", "native", "CMakeLists.txt"), """
                cmake_minimum_required(VERSION 3.20)
                project(tiny LANGUAGES CXX)
                add_library(tiny SHARED tiny.cpp)
                set_target_properties(tiny PROPERTIES WINDOWS_EXPORT_ALL_SYMBOLS ON)
                file(MAKE_DIRECTORY "$ENV{LUMYTE_NATIVE_OUTPUT}")
                configure_file("${CMAKE_CURRENT_SOURCE_DIR}/Bindings.cs.in" "$ENV{LUMYTE_NATIVE_OUTPUT}/Bindings.cs" COPYONLY)
                """);
            File.WriteAllText(Path.Combine(root, "Dependency", "native", "tiny.cpp"), "extern \"C\" int answer(){return 42;}\n");
            File.WriteAllText(Path.Combine(root, "Dependency", "native", "Bindings.cs.in"), "public static class GeneratedBinding { public static int Answer => 42; }");
            File.WriteAllText(Path.Combine(root, "Dependency", "Lib.cs"), "public static class Library { public static int Answer => GeneratedBinding.Answer; }");
            string source = Path.Combine(root, "Cpu.cs");
            File.WriteAllText(source, "public class Tests { [Xunit.Fact] public void Check() { Xunit.Assert.Equal(42, Library.Answer); Xunit.Assert.True(true); } }");
            Directory.CreateDirectory(Path.Combine(root, "Other"));
            File.WriteAllText(Path.Combine(root, "Other", "Other.Tests.Integration.csproj"), File.ReadAllText(project)
                .Replace("<LumyteTestCategory>Cpu</LumyteTestCategory>", "<LumyteTestCategory>Integration</LumyteTestCategory>", StringComparison.Ordinal)
                .Replace("Include=\"Dependency/Lib.csproj\"", "Include=\"../Dependency/Lib.csproj\"", StringComparison.Ordinal));
            File.WriteAllText(Path.Combine(root, "Other", "Cpu.cs"), File.ReadAllText(source));
            string module = Path.Combine(root, "Module.slnx");
            File.WriteAllText(module, File.ReadAllText(module).Replace("</Solution>", "<Project Path='Other/Other.Tests.Integration.csproj'/></Solution>", StringComparison.Ordinal));
            await GitAsync("init", "-q");
            await CommitAsync("baseline");
            File.AppendAllText(source, "\n// affected CPU\n");
            await CommitAsync("CPU edit");
            Assert.Equal(0, await RunCiAsync());
            Assert.Equal(0, await RunUnifiedAsync());
            Assert.Equal(0, await RunUnifiedAsync(both: true));
            using (var both = JsonDocument.Parse(File.ReadAllText(Path.Combine(root, "artifacts/plans/test.json"))))
            {
                Assert.Equal(2, both.RootElement.GetProperty("Actions").EnumerateArray().Count(action => action.GetProperty("Kind").GetString() == "Verify"));
            }
            Assert.Equal(0, await RunUnifiedAsync(noBuild: true));
            Assert.Equal(0, await RunUnifiedAsync(affected: true));
            using (var noAffected = JsonDocument.Parse(File.ReadAllText(Path.Combine(root, "artifacts/plans/test.json"))))
            {
                Assert.DoesNotContain(noAffected.RootElement.GetProperty("Actions").EnumerateArray(), action => action.GetProperty("Kind").GetString() == "Verify");
            }
            using (var success = JsonDocument.Parse(File.ReadAllText(planPath)))
            {
                Assert.Single(success.RootElement.GetProperty("Actions").EnumerateArray(), action => action.GetProperty("Kind").GetString() == "Verify");
            }
            Assert.NotEmpty(Directory.EnumerateFiles(Path.Combine(root, "artifacts", "test-results"), "*.trx", SearchOption.AllDirectories));
            Directory.Delete(Path.Combine(root, "artifacts", "test-results"), true);
            File.WriteAllText(Path.Combine(root, "README.md"), "Documentation only");
            await CommitAsync("documentation");
            Assert.Equal(0, await RunCiAsync());
            using (var empty = JsonDocument.Parse(File.ReadAllText(planPath)))
            {
                Assert.Empty(empty.RootElement.GetProperty("Actions").EnumerateArray());
            }
            File.WriteAllText(source, File.ReadAllText(source).Replace("True(true)", "True(false)", StringComparison.Ordinal));
            await CommitAsync("failing CPU");
            Assert.NotEqual(0, await RunCiAsync());
            Assert.NotEmpty(Directory.EnumerateFiles(Path.Combine(root, "artifacts", "test-results"), "*.trx", SearchOption.AllDirectories));
            Assert.NotEqual(0, await RunCiAsync("missing-revision"));
            Assert.False(File.Exists(planPath));
            File.WriteAllText(project, File.ReadAllText(project).Replace("</Project>", "<ItemGroup><SlangShader Include='shader.slang'/></ItemGroup></Project>", StringComparison.Ordinal));
            File.WriteAllText(Path.Combine(root, "shader.slang"), "// unsupported shader");
            await CommitAsync("unsupported adapter");
            Assert.NotEqual(0, await RunCiAsync());
            Assert.False(File.Exists(planPath));

            // Two references differ only in their global property, while sharing product outputs.
            File.Delete(Path.Combine(root, "shader.slang"));
            File.WriteAllText(project, """
                <Project Sdk="Microsoft.NET.Sdk"><PropertyGroup><TargetFramework>net10.0</TargetFramework><EnableDefaultItems>false</EnableDefaultItems></PropertyGroup>
                <Target Name="ForbidCompile" BeforeTargets="CoreCompile"><WriteLinesToFile File="compiled.marker" Lines="unexpected"/><Error Text="Empty CPU selection must not compile"/></Target></Project>
                """);
            foreach (string name in new[] { "Default", "Native" })
            {
                Directory.CreateDirectory(Path.Combine(root, name));
                string metadata = name == "Native" ? " AdditionalProperties='LumyteSamplePlatform=Native'" : "";
                File.WriteAllText(Path.Combine(root, name, name + ".csproj"),
                    "<Project Sdk='Microsoft.NET.Sdk'><PropertyGroup><TargetFramework>net10.0</TargetFramework></PropertyGroup><ItemGroup><ProjectReference Include='../Cpu.csproj'" + metadata + "/></ItemGroup></Project>");
            }
            File.WriteAllText(Path.Combine(root, "Module.slnx"),
                "<Solution><Properties Name='Lumyte.Module'><Property Name='Id' Value='fixture'/><Property Name='SchemaVersion' Value='1'/></Properties><Project Path='Cpu.csproj'/><Project Path='Dependency/Lib.csproj'/><Project Path='Default/Default.csproj'/><Project Path='Native/Native.csproj'/><Project Path='Other/Other.Tests.Integration.csproj'/></Solution>");
            await CommitAsync("isolated variant output layout");
            Assert.Equal(0, await RunCiAsync());
            using var variant = JsonDocument.Parse(File.ReadAllText(planPath));
            Assert.DoesNotContain(variant.RootElement.GetProperty("Actions").EnumerateArray(), action => action.GetProperty("Kind").GetString() == "Verify");
            Assert.False(File.Exists(Path.Combine(root, "compiled.marker")));
        }
        finally { Directory.Delete(root, true); }

        async Task GitAsync(params string[] args)
        {
            Assert.Equal(0, await RunAsync("git", args));
        }
        async Task CommitAsync(string message)
        {
            await GitAsync("add", ".");
            await GitAsync("-c", "user.name=Fixture", "-c", "user.email=fixture@example.invalid", "commit", "-qm", message);
        }
        Task<int> RunUnifiedAsync(bool affected = false, bool noBuild = false, bool both = false)
        {
            var arguments = new List<string> { runner, "--target", "Test", "--repository-root", root, "--projects-json", JsonSerializer.Serialize(both ? new[] { "Cpu.csproj", "Other/*.csproj" } : new[] { "Cpu.csproj" }), "--categories", both ? "Cpu,Integration" : "Cpu", "--base", "HEAD",
                "--test-arguments-json", JsonSerializer.Serialize(new[] { "--filter", "FullyQualifiedName~Check", "--", "xUnit.MaxParallelThreads=1" }) };
            if (affected) { arguments.Add("--affected-only"); }
            if (noBuild) { arguments.Add("--no-build"); }
            return RunAsync(dotnet, arguments.ToArray());
        }
        Task<int> RunCiAsync(string baseline = "HEAD~1") => RunAsync(dotnet,
            [runner, "--target", "CiCpu", "--repository-root", root, "--base", baseline, "--head", "HEAD"]);
        async Task<int> RunAsync(string executable, string[] args)
        {
            var start = new ProcessStartInfo(executable) { WorkingDirectory = root, RedirectStandardOutput = true, RedirectStandardError = true };
            foreach (string argument in args) { start.ArgumentList.Add(argument); }
            using Process process = Process.Start(start)!;
            Task<string> stdout = process.StandardOutput.ReadToEndAsync();
            Task<string> stderr = process.StandardError.ReadToEndAsync();
            using var timeout = new CancellationTokenSource(TimeSpan.FromMinutes(3));
            try { await process.WaitForExitAsync(timeout.Token); }
            catch { process.Kill(entireProcessTree: true); throw; }
            string output = await stdout + await stderr;
            if (process.ExitCode == 134) { throw new InvalidOperationException(output); }
            await File.AppendAllTextAsync(Path.Combine(Path.GetTempPath(), "lumyte-ci-cpu-integration.log"), output);
            return process.ExitCode;
        }
    }
}
