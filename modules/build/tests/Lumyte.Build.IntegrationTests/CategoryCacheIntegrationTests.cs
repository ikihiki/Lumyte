using System.Diagnostics;
using Xunit;

namespace Lumyte.Build.IntegrationTests;

/// <summary>Exercises the ordinary SDK category commands through the real cached coordinator.</summary>
public sealed class CategoryCacheIntegrationTests
{
    /// <summary>Builds through MSBuild, restores deleted DLLs, and restores ordinary SDK outputs without compiling.</summary>
    [NativeRunnerFact]
    public async Task SdkCategoryUsesCacheAndRestoresSdkOutputsWithoutCompilingAsync()
    {
        string root = Path.Combine(Path.GetTempPath(), "lumyte-category-cache-" + Guid.NewGuid().ToString("N"));
        string runner = Path.GetFullPath(Environment.GetEnvironmentVariable("LUMYTE_TEST_NATIVE_RUNNER")!);
        string repository = FindRepository();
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
            Write("tests/Categories/TestCpu.proj", File.ReadAllText(Path.Combine(repository, "tests/Categories/TestCpu.proj")));
            Write("tests/Categories/TestCategory.targets", File.ReadAllText(Path.Combine(repository, "tests/Categories/TestCategory.targets")));
            Write("build/Targets/CategoryCache.targets", File.ReadAllText(Path.Combine(repository, "build/Targets/CategoryCache.targets")));
            Write("build/_build.csproj", "<Project/>");
            Write("modules/build/src/Lumyte.Build/Lumyte.Build.csproj", "<Project/>");
            Write("tests/Fixture.Tests/Fixture.Tests.csproj", "<Project Sdk='Microsoft.NET.Sdk'><PropertyGroup><TargetFramework>net10.0</TargetFramework><IsTestProject>true</IsTestProject><IsPublishable>true</IsPublishable><LumyteTestCategory>Cpu</LumyteTestCategory></PropertyGroup></Project>");
            Write("tests/Fixture.Tests/Library.cs", "public static class Library { public static int Answer => 42; }");
            const string Projects = "<Project Path='build/_build.csproj'/><Project Path='modules/build/src/Lumyte.Build/Lumyte.Build.csproj'/><Project Path='tests/Fixture.Tests/Fixture.Tests.csproj'/>";
            Write("Lumyte.slnx", "<Solution>" + Projects + "</Solution>");
            Write("Fixture.slnx", "<Solution><Properties Name='Lumyte.Module'><Property Name='SchemaVersion' Value='1'/><Property Name='Id' Value='fixture'/></Properties>" + Projects + "</Solution>");
            await CommandAsync("git", ["init", "-q"]);
            await CommandAsync("git", ["add", "."]);
            await CommandAsync("git", ["-c", "user.name=Fixture", "-c", "user.email=fixture@example.invalid", "commit", "-qm", "fixture"]);
            string[] build = ["build", "tests/Categories/TestCpu.proj", "-c", "Release", "-p:LUMYTE_BUILD_ASSEMBLY=" + runner];
            Assert.Equal(0, (await CommandAsync(dotnet, build)).Code);
            string[] binaries = Directory.GetFiles(Path.Combine(root, "artifacts/build/variants"), "Fixture.Tests.dll", SearchOption.AllDirectories);
            Assert.NotEmpty(binaries);
            foreach (string binary in binaries) { File.Delete(binary); }
            (int Code, string Output) warm = await CommandAsync(dotnet, build);
            Assert.Equal(0, warm.Code);
            Assert.Contains("Cache hit:", warm.Output);
            Assert.NotEmpty(Directory.GetFiles(Path.Combine(root, "artifacts/build/variants"), "Fixture.Tests.dll", SearchOption.AllDirectories));
            int entryCount = Directory.GetDirectories(Path.Combine(root, "artifacts/build/cache/entries")).Length;
            (int Code, string Output) publication = await CommandAsync(dotnet, ["publish", "tests/Categories/TestCpu.proj", "-c", "Release", "--no-build", "--no-restore", "-p:LUMYTE_BUILD_ASSEMBLY=" + runner]);
            Assert.True(publication.Code == 0, publication.Output);
            Assert.DoesNotContain("Execute Build:", publication.Output);
            Assert.True(File.Exists(Path.Combine(root, "tests/Fixture.Tests/bin/Release/net10.0/Fixture.Tests.dll")));
            Assert.False(Directory.Exists(Path.Combine(root, "artifacts/test-publish")));
            Assert.Equal(entryCount, Directory.GetDirectories(Path.Combine(root, "artifacts/build/cache/entries")).Length);

            Directory.Delete(Path.Combine(root, "artifacts/build/cache/entries"), true);
            (int Code, string Output) missing = await CommandAsync(dotnet, ["publish", "tests/Categories/TestCpu.proj", "-c", "Release", "--no-build", "--no-restore", "-p:LUMYTE_BUILD_ASSEMBLY=" + runner]);
            Assert.NotEqual(0, missing.Code);
            Assert.DoesNotContain("Execute Build:", missing.Output);
        }
        finally { Directory.Delete(root, true); }

        async Task<(int Code, string Output)> CommandAsync(string executable, string[] arguments)
        {
            var start = new ProcessStartInfo(executable) { WorkingDirectory = root, RedirectStandardOutput = true, RedirectStandardError = true };
            foreach (string argument in arguments) { start.ArgumentList.Add(argument); }
            start.Environment["LUMYTE_BUILD_ASSEMBLY"] = runner;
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
        for (DirectoryInfo? directory = new(AppContext.BaseDirectory); directory is not null; directory = directory.Parent)
        {
            if (File.Exists(Path.Combine(directory.FullName, "Lumyte.slnx"))) { return directory.FullName; }
        }
        throw new DirectoryNotFoundException("Repository checkout is required.");
    }
}
