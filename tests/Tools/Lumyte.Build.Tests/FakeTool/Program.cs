using System.Text.Json;
using System.Xml.Linq;

namespace Lumyte.Build.Tests.FakeTool;

internal static class Program
{
    private static readonly string[] _observedVariables =
    [
        "PATH", "ALSOFT_DRIVERS", "PARLEY_TEST_INHERITED", "CARGO_ENCODED_RUSTFLAGS", "RUSTFLAGS",
        "CARGO_PROFILE_RELEASE_LTO", "DOTNET_EMSCRIPTEN_LLVM_ROOT", "DOTNET_EMSCRIPTEN_BINARYEN_ROOT",
        "DOTNET_EMSCRIPTEN_NODE_JS", "EM_CONFIG", "EM_CACHE", "EM_FROZEN_CACHE", "EMSDK_PYTHON",
        "PYTHON", "PYTHON3", "PYTHONHOME", "PYTHONPATH", "PYTHONNOUSERSITE", "CC_wasm32_unknown_emscripten",
        "AR_wasm32_unknown_emscripten", "CARGO_TARGET_WASM32_UNKNOWN_EMSCRIPTEN_LINKER",
        "LUMYTE_BUILD_ASSEMBLY", "LUMYTE_BENCHMARK_PROJECT", "Configuration", "ShouldUnsetParentConfigurationAndPlatform",
        "LUMYTE_LANE_CATALOG", "LUMYTE_LANE_INVENTORY", "LUMYTE_TEST_SERIAL", "LUMYTE_CPU_METHOD_PARALLELISM", "LUMYTE_GRAPHICS_GPU_TESTS", "LUMYTE_OPENAL_TESTS", "LUMYTE_UI_BENCHMARK_GPU",
    ];

    private static int Main(string[] args)
    {
        string tool = Path.GetFileNameWithoutExtension(Environment.ProcessPath ?? string.Empty).Split(' ')[0];
        string identity = Path.Combine(AppContext.BaseDirectory, "aot-executable.txt");
        if (Environment.GetEnvironmentVariable("LUMYTE_TEST_STAGE_AOT") == "1" && File.Exists(identity))
        {
            tool = File.ReadAllText(identity);
        }

        string log = Environment.GetEnvironmentVariable("PARLEY_TEST_LOG") ?? throw new InvalidOperationException("Missing test log directory.");
        Dictionary<string, string?> observed = _observedVariables.ToDictionary(name => name, Environment.GetEnvironmentVariable);
        Directory.CreateDirectory(log);
        string record = JsonSerializer.Serialize(new { arguments = args, environment = observed, workingDirectory = Environment.CurrentDirectory });
        File.WriteAllText(Path.Combine(log, tool + ".json"), record);
        File.AppendAllText(Path.Combine(log, tool + ".jsonl"), record + "\n");

        if (tool == "cargo" && args.Contains("fetch", StringComparer.Ordinal))
        {
            return 0;
        }

        if (tool == "dotnet")
        {
            if (args.SequenceEqual(["workload", "--version"]) && Environment.GetEnvironmentVariable("LUMYTE_TEST_WORKLOAD_VERSION") is string workloadVersion)
            {
                Console.WriteLine(workloadVersion);
            }

            if (args.SequenceEqual(["workload", "list"]) && Environment.GetEnvironmentVariable("LUMYTE_TEST_WASM_INSTALLED") == "1")
            {
                Console.WriteLine("wasm-tools  10.0.403  SDK 10.0.403");
            }

            string? failingCommand = Environment.GetEnvironmentVariable("LUMYTE_TEST_DOTNET_FAIL_COMMAND");
            if ((failingCommand is null || args.FirstOrDefault() == failingCommand) &&
                int.TryParse(Environment.GetEnvironmentVariable("LUMYTE_TEST_DOTNET_EXIT"), out int dotnetExitCode))
            {
                Console.Error.WriteLine("Requested fake dotnet failure: " + dotnetExitCode);
                return dotnetExitCode;
            }

            if (args.FirstOrDefault() == "test" && Environment.GetEnvironmentVariable("LUMYTE_LANE_INVENTORY") is { } inventoryDirectory
                && Environment.GetEnvironmentVariable("LUMYTE_TEST_SKIP_INVENTORY") != "1")
            {
                // Simulate the process protocol only. SolutionFilterSdkTests uses
                // the real SDK/xUnit discovery, including deliberate drift failure.
                Directory.CreateDirectory(inventoryDirectory);
                using var catalog = JsonDocument.Parse(File.ReadAllText(Environment.GetEnvironmentVariable("LUMYTE_LANE_CATALOG")!));
                string root = Path.GetDirectoryName(Path.GetDirectoryName(Environment.GetEnvironmentVariable("LUMYTE_LANE_CATALOG")))!;
                int resultsIndex = Array.IndexOf(args, "--results-directory");
                string results = args[resultsIndex + 1];
                Directory.CreateDirectory(results);
                foreach (JsonElement entry in catalog.RootElement.EnumerateArray())
                {
                    string project = Path.GetFullPath(entry.GetProperty("Project").GetString()!, root);
                    if (Environment.GetEnvironmentVariable("LUMYTE_TEST_EMPTY_TRX") != "1")
                    {
                        File.WriteAllText(Path.Combine(results, Path.GetFileNameWithoutExtension(project) + ".trx"), "<TestRun><ResultSummary><Counters total=\"1\" /></ResultSummary></TestRun>");
                    }

                    File.WriteAllText(Path.Combine(inventoryDirectory, Path.GetFileName(project) + ".json"), JsonSerializer.Serialize(new { Project = project, Error = (string?)null }));
                }
            }

            if (args.FirstOrDefault() == "format" && Environment.GetEnvironmentVariable("LUMYTE_TEST_FORMAT_WORKSPACE_FAILURE") == "1")
            {
                Console.Error.WriteLine("Msbuild failed when processing the file fixture.csproj with message: simulated load failure");
            }

            if (args.FirstOrDefault() == "msbuild" && args.Contains("-getProperty:IsPackable", StringComparer.Ordinal))
            {
                var project = XDocument.Load(args[1]);
                Console.WriteLine(project.Descendants("IsPackable").LastOrDefault()?.Value ?? "true");
            }

            if (args.FirstOrDefault() == "publish" && args.Contains("-o", StringComparer.Ordinal) && args.Contains("-p:LumyteSamplePlatform=Browser", StringComparer.Ordinal))
            {
                string output = args[Array.IndexOf(args, "-o") + 1];
                Directory.CreateDirectory(Path.Combine(output, "wwwroot", "_framework"));
                File.WriteAllText(Path.Combine(output, "wwwroot", "index.html"), "browser fixture");
                foreach (string page in new[] { "graphics/browser", "graphics/text-browser", "ui/application-browser", "ui/navigation-browser", "ui/pages-browser", "ui/transitions-browser", "audio/execution-browser", "audio/browser" })
                {
                    string directory = Path.Combine(output, "wwwroot", page);
                    Directory.CreateDirectory(directory);
                    File.WriteAllText(Path.Combine(directory, "index.html"), "browser fixture");
                }

                File.WriteAllText(Path.Combine(output, "wwwroot", "_framework", "fixture.wasm"), "wasm fixture");
            }

            if (args.FirstOrDefault() == "publish" && args.Contains("-p:PublishAot=true", StringComparer.Ordinal)
                && Environment.GetEnvironmentVariable("LUMYTE_TEST_STAGE_AOT") == "1")
            {
                string output = args[Array.IndexOf(args, "-o") + 1];
                Directory.CreateDirectory(output);
                foreach (string file in Directory.GetFiles(AppContext.BaseDirectory))
                {
                    File.Copy(file, Path.Combine(output, Path.GetFileName(file)), overwrite: true);
                }

                string executable = Path.Combine(output, Path.GetFileName(args[1]) + (OperatingSystem.IsWindows() ? ".exe" : string.Empty));
                File.Copy(Environment.ProcessPath!, executable, overwrite: true);
                File.WriteAllText(Path.Combine(output, "aot-executable.txt"), Path.GetFileName(args[1]));
                if (!OperatingSystem.IsWindows())
                {
                    File.SetUnixFileMode(executable, UnixFileMode.UserRead | UnixFileMode.UserWrite | UnixFileMode.UserExecute);
                }
            }

            return 0;
        }

        if (Environment.GetEnvironmentVariable("LUMYTE_TEST_STAGE_AOT") == "1" && tool.StartsWith("Lumyte.", StringComparison.Ordinal))
        {
            return Environment.GetEnvironmentVariable("LUMYTE_TEST_AOT_FAIL_EXECUTABLE") == tool ? 29 : 0;
        }

        if (Environment.GetEnvironmentVariable("LUMYTE_TEST_QUALITY_TOOLS") == "1")
        {
            if (tool == "git")
            {
                Console.Write("native.cpp\0");
                return 0;
            }

            if (tool == "mise")
            {
                Console.WriteLine(Path.Combine(Environment.CurrentDirectory, "markdownlint.mjs"));
                return 0;
            }

            if (tool is "node" or "clang-format")
            {
                return Environment.GetEnvironmentVariable("LUMYTE_TEST_QUALITY_FAIL_TOOL") == tool ? 23 : 0;
            }
        }

        if (tool == "python")
        {
            Console.WriteLine(Environment.GetEnvironmentVariable("PARLEY_TEST_PYTHON_VERSION") ?? "Python 3.12.16");
            return 0;
        }

        if (tool == "rustc")
        {
            Console.WriteLine(Environment.GetEnvironmentVariable("PARLEY_TEST_SYSROOT"));
            return 0;
        }

        if (tool != "cargo")
        {
            Console.Error.WriteLine("Unexpected fake tool: " + tool);
            return 13;
        }

        if (int.TryParse(Environment.GetEnvironmentVariable("PARLEY_TEST_CARGO_EXIT"), out int exitCode) && exitCode != 0)
        {
            Console.Error.WriteLine("Requested fake Cargo failure: " + exitCode);
            return exitCode;
        }

        if (Environment.GetEnvironmentVariable("PARLEY_TEST_SKIP_ARTIFACT") == "1")
        {
            return 0;
        }

        int targetIndex = Array.IndexOf(args, "--target-dir");
        if (targetIndex < 0 || targetIndex + 1 >= args.Length)
        {
            throw new InvalidOperationException("Cargo did not receive its target directory as an argument.");
        }

        string target = args[targetIndex + 1];
        string[] files = args.Contains("wasm32-unknown-emscripten", StringComparer.Ordinal)
            ? [Path.Combine(target, "wasm32-unknown-emscripten", "release", "liblumyte_text_parley.a")]
            : [Path.Combine(target, "release", "liblumyte_text_parley.so"), Path.Combine(target, "release", "liblumyte_text_parley.dylib"), Path.Combine(target, "release", "lumyte_text_parley.dll")];
        foreach (string file in files)
        {
            Directory.CreateDirectory(Path.GetDirectoryName(file)!);
            File.WriteAllText(file, "Test-only Parley artifact.");
        }

        return 0;
    }
}
