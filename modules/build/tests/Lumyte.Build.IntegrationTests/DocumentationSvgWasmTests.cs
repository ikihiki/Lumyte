using System.Collections.Immutable;
using System.Diagnostics;
using System.Text.Json;
using System.Xml.Linq;
using Lumyte.Build.Execution;
using Lumyte.Build.Native;
using Lumyte.Build.Planning;
using Xunit;

namespace Lumyte.Build.IntegrationTests;

/// <summary>Checks the documentation-specific SVG Wasm declaration and real target consumption.</summary>
public sealed class DocumentationSvgWasmTests
{
    private const string Import = "samples/Lumyte.Documentation.Runner/Browser.targets";
    private static string Repository()
    {
        string? path = AppContext.BaseDirectory;
        while (path is not null && !File.Exists(Path.Combine(path, Import))) { path = Path.GetDirectoryName(path); }
        return path ?? throw new DirectoryNotFoundException("Keep isolated artifacts beneath the repository.");
    }
    private static string Dotnet => Environment.GetEnvironmentVariable("DOTNET_HOST_PATH")
        ?? Path.GetFullPath(Path.Combine(System.Runtime.InteropServices.RuntimeEnvironment.GetRuntimeDirectory(), "..", "..", "..", OperatingSystem.IsWindows() ? "dotnet.exe" : "dotnet"));

    /// <summary>The actual runner declares independent Cargo producers with explicit Wasm tools and output roles.</summary>
    [NativeRunnerFact]
    public async Task ActualBrowserImportDeclaresSvgWithCompleteInputsAndConsumerIndependentKeyAsync()
    {
        IReadOnlyList<NativeBuildDefinition> definitions = await NativeDeclarationFixture.ReadAsync(
            "samples/Lumyte.Documentation.Runner/Lumyte.Documentation.Runner.csproj", new Dictionary<string, string> { ["LumyteSamplePlatform"] = "Browser" });
        NativeBuildDefinition svg = Assert.Single(definitions, definition => definition.Id == "svg-wasm-library");
        NativeBuildDefinition text = Assert.Single(definitions, definition => definition.Id == "text-wasm-library");
        Assert.Equal("Cargo", svg.Kind);
        Assert.Equal("wasm32-unknown-emscripten", svg.Options["TargetTriple"]);
        Assert.Equal("std;panic_abort", svg.Options["BuildStd"]);
        Assert.Equal("nightly-2026-10-20", svg.Options["RustToolchain"]);
        Assert.Equal(Path.Combine(Repository(), "native/lumyte_svg_usvg/Cargo.toml"), svg.Source);
        Assert.Equal(["Link"], Assert.Single(svg.Outputs, output => output.Include == "Library").Usage);
        NativeOutput notices = Assert.Single(svg.Outputs, output => output.Include == "StandardLibraryNotices");
        Assert.Equal(["Publish"], notices.Usage);
        Assert.Equal("wwwroot/SVG-RUST-STANDARD-LIBRARY-NOTICES.html", notices.Destination);
        Assert.DoesNotContain(text.Outputs, output => output.Destination == notices.Destination);
        Assert.Equal("Python", JsonSerializer.Deserialize<Dictionary<string, string>>(svg.Options["ToolProperties"])!["LumyteEmscriptenPython"]);
    }

    /// <summary>Real prepared projection removes the old archive and skips raw Native without global authorization.</summary>
    [Theory]
    [InlineData("LumytePlanExecution")]
    [InlineData("LumyteNativeSkip")]
    [InlineData("NoBuild")]
    public async Task PreparedProjectionSkipsRawSvgExecAsync(string mode)
    {
        Result result = await RunTargetAsync(mode, prepared: true, artifactExists: true);
        Assert.True(result.Exit == 0, result.Output);
        Assert.False(result.Raw);
        Assert.Contains("lumyte_svg_usvg.a", result.Links, StringComparison.Ordinal);
        Assert.DoesNotContain("old-svg", result.Links, StringComparison.Ordinal);
        Assert.Contains("SVG-THIRD-PARTY-NOTICES.md", result.Content, StringComparison.Ordinal);
    }

    /// <summary>A missing declaration or artifact must fail before raw Native or nested Setup in every prepared mode.</summary>
    [Theory]
    [InlineData("LumytePlanExecution", false, true)]
    [InlineData("LumytePlanExecution", true, false)]
    [InlineData("LumyteNativeSkip", false, true)]
    [InlineData("NoBuild", false, true)]
    public async Task MissingPreparedSvgCannotBootstrapAsync(string mode, bool prepared, bool artifactExists)
    {
        Result result = await RunTargetAsync(mode, prepared, artifactExists);
        Assert.NotEqual(0, result.Exit);
        Assert.False(result.Raw);
        Assert.True(result.Output.Contains("interpreter", StringComparison.OrdinalIgnoreCase) || result.Output.Contains("missing", StringComparison.OrdinalIgnoreCase), result.Output);
    }

    /// <summary>Ordinary source builds continue through the normal Native cache entry point.</summary>
    [Fact]
    public async Task OrdinarySvgTargetStillUsesNativeCacheEntryAsync()
    {
        Result result = await RunTargetAsync("", prepared: false, artifactExists: true);
        Assert.NotEqual(0, result.Exit); // Fixture runner is a sentinel, never a compiler.
        Assert.True(result.Raw);
        Assert.Contains("--target NativeDeclared", result.Output, StringComparison.Ordinal);
    }

    /// <summary>A tiny real Wasm archive restores from the native cache without a second compiler invocation.</summary>
    [DocumentationWasmLlvmFact]
    public async Task TinyRealWasmArchiveRestoresColdWarmWithoutCompilerAsync()
    {
        string bin = Path.GetFullPath(Environment.GetEnvironmentVariable("LUMYTE_TEST_WASM_LLVM_BIN")!);
        string clang = Path.Combine(bin, "clang"), ar = Path.Combine(bin, "llvm-ar");
        Assert.True(File.Exists(clang) && File.Exists(ar), "Provide the selected installed Wasm LLVM tool directory.");
        string root = Path.Combine(Path.GetTempPath(), "svg-wasm-cache-" + Guid.NewGuid().ToString("N"));
        Directory.CreateDirectory(Path.Combine(root, "native"));
        try
        {
            string source = Path.Combine(root, "native/tiny.c"), script = Path.Combine(root, "native/produce.sh");
            File.WriteAllText(source, "int svg_fixture(int value) { return value + 1; }\n");
            File.WriteAllText(script, "set -eu\nprintf built >> \"$1/counter\"\nmkdir -p \"$2\"\n\"$3\" --target=wasm32 -c \"$1/native/tiny.c\" -o \"$2/tiny.o\"\n\"$4\" rcs \"$2/lumyte_svg_usvg.a\" \"$2/tiny.o\"\nprintf fixture-notices > \"$2/RUST-STANDARD-LIBRARY-NOTICES.html\"\n");
            var tools = new HashSet<string>(StringComparer.Ordinal) { clang, ar };
            // Workload clang is a shell launcher for its versioned ELF payload.
            foreach (string payload in Directory.GetFiles(bin, "clang-*").Where(path => System.Text.RegularExpressions.Regex.IsMatch(Path.GetFileName(path), "^clang-[0-9]+$"))) { tools.Add(payload); }
            foreach (string executable in tools.ToArray())
            {
                byte[] header = new byte[4];
                using (FileStream stream = File.OpenRead(executable)) { _ = stream.Read(header); }
                if (!header.SequenceEqual(new byte[] { 127, 69, 76, 70 })) { continue; }
                string dependencies = await NativeProcess.RunAsync("/usr/bin/ldd", [executable], root);
                Assert.DoesNotContain("=> not found", dependencies, StringComparison.Ordinal);
                foreach (string line in dependencies.Split('\n'))
                {
                    string value = line.Contains("=>", StringComparison.Ordinal) ? line[(line.IndexOf("=>", StringComparison.Ordinal) + 2)..].Trim() : line.Trim();
                    string path = value.Split(' ', StringSplitOptions.RemoveEmptyEntries).FirstOrDefault() ?? "";
                    if (Path.IsPathRooted(path) && File.Exists(path)) { tools.Add(path); }
                }
            }
            var options = new Dictionary<string, string>
            {
                ["Executable"] = "/bin/sh",
                ["Arguments"] = JsonSerializer.Serialize(new[] { script, "{root}", "{output}", clang, ar }),
                ["ToolInputs"] = JsonSerializer.Serialize(tools.ToArray()),
                ["OutputFiles"] = JsonSerializer.Serialize(new Dictionary<string, string> { ["archive"] = "lumyte_svg_usvg.a", ["notices"] = "RUST-STANDARD-LIBRARY-NOTICES.html" }),
            };
            var definition = new NativeBuildDefinition("fixture:real-wasm-archive", "Command", root, Path.Combine(root, "consumer.proj"), Path.Combine(root, "native"), "Release", "browser-wasm", options, [], [],
                [new("archive", "Artifact", ["Link"], true, "lumyte_svg_usvg.a"), new("notices", "Artifact", ["Publish"], true, "wwwroot/SVG-RUST-STANDARD-LIBRARY-NOTICES.html")]);
            string key = NativeBuildWorker.GetInputKey(definition);
            string output = Path.GetRelativePath(root, NativeBuildWorker.GetOutputDirectory(definition)).Replace('\\', '/');
            var action = new PlannedAction("native:" + key, ActionKind.Build, "consumer.proj", "Release", key, [], [])
            { Worker = "Command", Payload = JsonSerializer.Serialize(definition), OutputDirectories = [output] };
            var plan = new BuildPlan(1, "fixture", "fixture", Fingerprint.Compute([]), [action]) { RepositoryRoot = root };
            var executor = new PlanExecutor(root, nativeWorker: new NativeBuildWorker());
            await executor.ExecuteAsync(plan, [action.Id], default);
            byte[] cold = File.ReadAllBytes(NativeBuildWorker.ReadResult(definition).Artifacts["archive"]);
            Assert.Equal("!<arch>\n", System.Text.Encoding.ASCII.GetString(cold, 0, 8));
            Directory.Delete(Path.Combine(root, output), true);
            await executor.ExecuteAsync(plan with { MissingArtifacts = MissingArtifactPolicy.RequirePrebuilt, Actions = [action with { Affected = false }] }, [action.Id], default);
            Assert.Equal(cold, File.ReadAllBytes(NativeBuildWorker.ReadResult(definition).Artifacts["archive"]));
            Assert.Equal("built", File.ReadAllText(Path.Combine(root, "counter")));
        }
        finally { Directory.Delete(root, true); }
    }

    private sealed record Result(int Exit, string Output, bool Raw, string Links, string Content);
    private static async Task<Result> RunTargetAsync(string mode, bool prepared, bool artifactExists)
    {
        string root = Path.Combine(Path.GetTempPath(), "svg-target-" + Guid.NewGuid().ToString("N"));
        Directory.CreateDirectory(Path.Combine(root, "src"));
        try
        {
            string project = Path.Combine(root, "consumer.proj");
            string python = Path.Combine(root, "python");
            string tool = Path.Combine(root, "metadata-tool");
            File.WriteAllText(python, "not executed");
            File.WriteAllText(tool, "not executed");
            File.WriteAllText(Path.Combine(root, "src/input"), "fixture source");
            string old = Path.Combine(root, "old-svg");
            var options = new Dictionary<string, string>
            {
                ["Executable"] = tool,
                ["OutputFiles"] = JsonSerializer.Serialize(new Dictionary<string, string> { ["archive"] = "lumyte_svg_usvg.a", ["notices"] = "RUST-STANDARD-LIBRARY-NOTICES.html" }),
                ["NativeProperties"] = JsonSerializer.Serialize(new Dictionary<string, string>
                {
                    ["LumyteDocumentationSvgWasmOutput"] = ".",
                    ["LumyteDocumentationSvgWasmPath"] = "archive",
                    ["LumyteDocumentationSvgWasmRustNoticesPath"] = "notices",
                }),
                ["ConstantProperties"] = JsonSerializer.Serialize(new Dictionary<string, string>
                {
                    ["LumyteEmscriptenPython"] = prepared ? python : "",
                }),
                ["OriginalOutputs"] = JsonSerializer.Serialize(new[] { "old-svg/lumyte_svg_usvg.a", "old-svg/RUST-STANDARD-LIBRARY-NOTICES.html" }),
            };
            var definition = new NativeBuildDefinition("fixture:doc-svg", "Command", root, project, Path.Combine(root, "src"), "Release", "browser-wasm", options, [], [],
                [new("archive", "Artifact", ["Link"], true, "lumyte_svg_usvg.a"), new("notices", "Artifact", ["Publish"], true, "wwwroot/SVG-RUST-STANDARD-LIBRARY-NOTICES.html")]);
            string output = NativeBuildWorker.GetOutputDirectory(definition);
            string bundle = Path.Combine(output, "artifacts/bundle");
            Directory.CreateDirectory(bundle);
            File.WriteAllText(Path.Combine(bundle, "lumyte_svg_usvg.a"), "fixture archive");
            File.WriteAllText(Path.Combine(bundle, "RUST-STANDARD-LIBRARY-NOTICES.html"), "fixture notices");
            File.WriteAllText(Path.Combine(output, "native-outputs.json"), JsonSerializer.Serialize(new NativeProducerInventory(1,
                new Dictionary<string, string> { ["archive"] = "artifacts/bundle/lumyte_svg_usvg.a", ["notices"] = "artifacts/bundle/RUST-STANDARD-LIBRARY-NOTICES.html" }, [], new Dictionary<string, string>())));
            var action = new PlannedAction("fixture-consumer", ActionKind.Build, "consumer.proj", "Release", "fixture", [], [])
            { Payload = JsonSerializer.Serialize(new[] { definition }), Properties = ImmutableDictionary<string, string>.Empty.Add("RuntimeIdentifier", "browser-wasm") };
            var plan = new BuildPlan(1, "fixture", "fixture", Fingerprint.Compute([]), [action]) { RepositoryRoot = root };
            string props = NativeConsumer.WriteProps(root, plan, action)!;
            if (!artifactExists)
            {
                File.Delete(Path.Combine(bundle, "lumyte_svg_usvg.a"));
                try { _ = NativeConsumer.WriteProps(root, plan, action); }
                catch (InvalidOperationException error) { return new(1, error.Message, false, "", ""); }
                throw new InvalidOperationException("Missing staged native output was accepted.");
            }
            string sentinel = Path.Combine(root, "raw-native");
            var properties = new XElement("PropertyGroup", new XElement("LumytePlanExecution", "false"),
                new XElement("LumyteNativeSkip", mode.Length > 0 ? "true" : "false"), new XElement("NoBuild", "false"),
                new XElement("RuntimeIdentifier", "browser-wasm"), new XElement("LumyteRepositoryRoot", Repository() + Path.DirectorySeparatorChar));
            if (mode.Length > 0) { properties.Add(new XElement(mode, "true")); }
            var xml = new XDocument(new XElement("Project", properties,
                new XElement("Import", new XAttribute("Project", props)),
                new XElement("Import", new XAttribute("Project", Path.Combine(Repository(), "native/lumyte_svg_usvg/Browser.Build.targets"))),
                new XElement("Import", new XAttribute("Project", Path.Combine(Repository(), "modules/build/src/Lumyte.Build/MSBuild/Cargo.Emscripten.targets"))),
                new XElement("Target", new XAttribute("Name", "_SetupEmscripten")),
                new XElement("Target", new XAttribute("Name", "Inspect"), new XAttribute("DependsOnTargets", "BuildLumyteDeclaredNative;PrepareLumyteEmscriptenPython"),
                    new XElement("WriteLinesToFile", new XAttribute("File", Path.Combine(root, "links")), new XAttribute("Lines", "@(NativeFileReference)")),
                    new XElement("WriteLinesToFile", new XAttribute("File", Path.Combine(root, "content")), new XAttribute("Lines", "SVG-THIRD-PARTY-NOTICES.md")))));
            if (mode.Length == 0)
            {
                xml.Root!.Add(new XElement("Target", new XAttribute("Name", "BuildLumyteDeclaredNative"),
                    new XElement("Message", new XAttribute("Text", "--target NativeDeclared"), new XAttribute("Importance", "high")),
                    new XElement("WriteLinesToFile", new XAttribute("File", sentinel), new XAttribute("Lines", "raw")),
                    new XElement("Error", new XAttribute("Text", "Fixture runner is a sentinel, not a compiler."))));
            }
            xml.Save(project);
            var start = new ProcessStartInfo(Dotnet) { WorkingDirectory = root, UseShellExecute = false, RedirectStandardOutput = true, RedirectStandardError = true };
            foreach (string argument in new[] { "msbuild", project, "-nologo", "-t:Inspect", "-v:minimal" }) { start.ArgumentList.Add(argument); }
            using Process process = Process.Start(start)!;
            Task<string> stdout = process.StandardOutput.ReadToEndAsync(), stderr = process.StandardError.ReadToEndAsync();
            await process.WaitForExitAsync();
            string Read(string name) => File.Exists(Path.Combine(root, name)) ? File.ReadAllText(Path.Combine(root, name)) : "";
            return new(process.ExitCode, await stdout + await stderr, File.Exists(sentinel), Read("links"), Read("content"));
        }
        finally { Directory.Delete(root, true); }
    }
}

/// <summary>Requires an explicitly selected installed Linux Wasm LLVM payload; never provisions tools.</summary>
public sealed class DocumentationWasmLlvmFactAttribute : FactAttribute
{
    /// <summary>Enables the bounded real compiler fixture only when its selected toolchain is supplied.</summary>
    public DocumentationWasmLlvmFactAttribute()
    {
        if (!OperatingSystem.IsLinux() || string.IsNullOrWhiteSpace(Environment.GetEnvironmentVariable("LUMYTE_TEST_WASM_LLVM_BIN")))
        {
            Skip = "Set LUMYTE_TEST_WASM_LLVM_BIN to an installed Linux Wasm LLVM bin directory.";
        }
    }
}
