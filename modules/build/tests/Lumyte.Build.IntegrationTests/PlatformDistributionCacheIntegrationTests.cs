using System.Diagnostics;
using System.Runtime.InteropServices;
using Xunit;

namespace Lumyte.Build.IntegrationTests;

/// <summary>Runs real WebAssembly and NativeAOT SDK distribution through the root CLI cache.</summary>
public sealed class PlatformDistributionCacheIntegrationTests
{
    /// <summary>NativeAOT publication restores from cache and the restored native executable prints 42.</summary>
    [PlatformDistributionFact]
    public Task NativeAotPublicationRestoresExecutableAsync() => VerifyAsync(browser: false);

    /// <summary>WebAssembly publication restores actual wasm artifacts and runs the restored bundle under Node.</summary>
    [PlatformDistributionFact]
    public Task BrowserPublicationRestoresWasmAsync() => VerifyAsync(browser: true);

    private static async Task VerifyAsync(bool browser)
    {
        string repository = FindRepository();
        string runner = Environment.GetEnvironmentVariable("LUMYTE_TEST_PLATFORM_RUNNER")
            ?? Environment.GetEnvironmentVariable("LUMYTE_TEST_NATIVE_RUNNER")
            ?? throw new InvalidOperationException("Provide a frozen isolated root runner in LUMYTE_TEST_PLATFORM_RUNNER.");
        Assert.True(File.Exists(runner), "Root CLI runner is missing: " + runner);
        string dotnet = Environment.GetEnvironmentVariable("DOTNET_ROOT") is { Length: > 0 } sdk ? Path.Combine(sdk, "dotnet") : "dotnet";
        string root = Path.Combine(Path.GetTempPath(), "platform-distribution-" + Guid.NewGuid().ToString("N"));
        Directory.CreateDirectory(root);
        try
        {
            void Write(string relative, string content)
            {
                string path = Path.Combine(root, relative);
                Directory.CreateDirectory(Path.GetDirectoryName(path)!);
                File.WriteAllText(path, content);
            }
            string name = browser ? "WasmTiny" : "AotTiny";
            string project = name + "/" + name + ".csproj";
            string runtime = browser ? "browser-wasm" : RuntimeInformation.RuntimeIdentifier;
            Write(".gitignore", "artifacts/\n**/bin/\n**/obj/\n.fallout/\n");
            Directory.CreateDirectory(Path.Combine(root, ".fallout"));
            Write("global.json", File.ReadAllText(Path.Combine(repository, "global.json")));
            Write(project, browser ? """
                <Project Sdk="Microsoft.NET.Sdk.WebAssembly">
                  <PropertyGroup><TargetFramework>net10.0</TargetFramework><OutputType>Exe</OutputType>
                    <RuntimeIdentifier>browser-wasm</RuntimeIdentifier><WasmMainJSPath>main.mjs</WasmMainJSPath>
                  </PropertyGroup>
                  <ItemGroup><Content Include="main.mjs" CopyToPublishDirectory="PreserveNewest" TargetPath="wwwroot/main.mjs" /></ItemGroup>
                </Project>
                """ : """
                <Project Sdk="Microsoft.NET.Sdk">
                  <PropertyGroup><TargetFramework>net10.0</TargetFramework><OutputType>Exe</OutputType>
                    <PublishAot>true</PublishAot><InvariantGlobalization>true</InvariantGlobalization>
                  </PropertyGroup>
                </Project>
                """);
            Write(name + "/Program.cs", "System.Console.WriteLine(42);");
            if (browser)
            {
                Write(name + "/main.mjs", """
                    import { dotnet } from './_framework/dotnet.js';
                    await dotnet.withDiagnosticTracing(false).create();
                    await dotnet.run();
                    """);
            }
            Write("build/_build.csproj", "<Project />");
            Write("modules/build/src/Lumyte.Build/Lumyte.Build.csproj", "<Project />");
            string roots = "<Project Path='build/_build.csproj'/><Project Path='modules/build/src/Lumyte.Build/Lumyte.Build.csproj'/><Project Path='" + project + "'/>";
            Write("Lumyte.slnx", "<Solution>" + roots + "</Solution>");
            Write("Fixture.slnx", "<Solution><Properties Name='Lumyte.Module'><Property Name='SchemaVersion' Value='1'/><Property Name='Id' Value='fixture'/></Properties>" + roots + "</Solution>");
            await MustRunAsync("git", ["init", "-q"]);
            await MustRunAsync("git", ["add", "."]);
            await MustRunAsync("git", ["-c", "user.name=Fixture", "-c", "user.email=fixture@example.invalid", "commit", "-qm", "real platform fixture"]);
            string publication = Path.Combine(root, "artifacts/publish", name);
            string[] command = [runner, "--target", "Publish", "--project", project, "--repository-root", root,
                "--configuration", "Release", "--runtime", runtime, "--output", publication, "--dotnet-path", dotnet, "--no-logo", "--verbosity", "minimal"];
            string cold = await MustRunAsync(dotnet, command);
            Assert.Contains("Execute stage: publish:", cold);
            string[] wasm = browser ? Directory.GetFiles(publication, "*.wasm", SearchOption.AllDirectories) : [];
            string executable = browser ? "" : Path.Combine(publication, name + (OperatingSystem.IsWindows() ? ".exe" : ""));
            if (browser) { Assert.NotEmpty(wasm); }
            else { Assert.True(File.Exists(executable), "NativeAOT publication did not produce a native executable."); }
            Directory.Delete(publication, true);
            string warm = await MustRunAsync(dotnet, command.Concat(["--no-build", "true", "--no-restore", "true"]).ToArray());
            Assert.Contains("Stage cache hit: publish:", warm);
            Assert.DoesNotContain("Execute stage: publish:", warm);
            Assert.DoesNotContain("Execute Build:", warm);
            if (browser)
            {
                Assert.NotEmpty(Directory.GetFiles(publication, "*.wasm", SearchOption.AllDirectories));
                string main = Assert.Single(Directory.GetFiles(publication, "main.mjs", SearchOption.AllDirectories));
                string node = Environment.GetEnvironmentVariable("LUMYTE_TEST_NODE") ?? "node";
                string output = await MustRunAsync(node, [main]);
                Assert.Contains("42", output);
            }
            else
            {
                string output = await MustRunAsync(executable, []);
                Assert.Equal("42", output.Trim());
            }

            async Task<string> MustRunAsync(string executablePath, string[] arguments)
            {
                var start = new ProcessStartInfo(executablePath) { WorkingDirectory = root, RedirectStandardOutput = true, RedirectStandardError = true, UseShellExecute = false };
                foreach (string argument in arguments) { start.ArgumentList.Add(argument); }
                start.Environment["LUMYTE_BUILD_ASSEMBLY"] = runner;
                using Process process = Process.Start(start)!;
                Task<string> stdout = process.StandardOutput.ReadToEndAsync();
                Task<string> stderr = process.StandardError.ReadToEndAsync();
                using var timeout = new CancellationTokenSource(TimeSpan.FromMinutes(8));
                try { await process.WaitForExitAsync(timeout.Token); }
                catch
                {
                    if (!process.HasExited) { process.Kill(true); await process.WaitForExitAsync(); }
                    throw;
                }
                string output = await stdout + await stderr;
                Assert.True(process.ExitCode == 0, executablePath + " failed:\n" + output);
                return output;
            }
        }
        finally
        {
            if (Environment.GetEnvironmentVariable("LUMYTE_KEEP_PLATFORM_FIXTURES") == "1")
            { Console.WriteLine("Preserved platform fixture: " + root); }
            else { Directory.Delete(root, true); }
        }
    }

    private static string FindRepository()
    {
        string directory = AppContext.BaseDirectory;
        while (!File.Exists(Path.Combine(directory, "build/_build.csproj")))
        { directory = Path.GetDirectoryName(directory) ?? throw new DirectoryNotFoundException("Repository coordinator not found."); }
        return directory;
    }
}

/// <summary>Requires explicit opt-in for real workload and native-linker distribution checks.</summary>
public sealed class PlatformDistributionFactAttribute : FactAttribute
{
    /// <summary>Enables external-tool tests only when requested; enabled tests fail rather than substitute tools.</summary>
    public PlatformDistributionFactAttribute()
    {
        if (Environment.GetEnvironmentVariable("LUMYTE_RUN_PLATFORM_CACHE_TESTS") != "1")
        { Skip = "Set LUMYTE_RUN_PLATFORM_CACHE_TESTS=1 and LUMYTE_TEST_PLATFORM_RUNNER to a frozen isolated root runner."; }
    }
}
