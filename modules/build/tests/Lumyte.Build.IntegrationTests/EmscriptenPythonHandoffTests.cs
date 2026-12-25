using System.Diagnostics;
using System.Reflection;
using System.Text.Json;
using System.Xml.Linq;
using Lumyte.Build.Native;
using Xunit;

namespace Lumyte.Build.IntegrationTests;

/// <summary>Exercises the real Emscripten interpreter target without running Setup or native compilation.</summary>
public sealed class EmscriptenPythonHandoffTests
{
    /// <summary>Prepared consumption retains SDK environment projection but never reads a stale Setup path file.</summary>
    [Theory]
    [InlineData("LumytePlanExecution", "Unix")]
    [InlineData("LumytePlanExecution", "Windows_NT")]
    [InlineData("LumyteNativeSkip", "Unix")]
    [InlineData("NoBuild", "Unix")]
    public async Task PreparedInterpreterSkipsSetupAndPreservesSdkEnvironmentAsync(string mode, string os)
    {
        Result result = await RunAsync(mode, os, pathExists: true, marker: true);
        Assert.True(result.ExitCode == 0, result.Output);
        Assert.False(result.Setup);
        Assert.Contains("PYTHON=" + result.Python, result.Environment, StringComparison.Ordinal);
        Assert.Contains("PYTHON3=" + result.Python, result.Environment, StringComparison.Ordinal);
        Assert.Contains("EMSDK_PYTHON=" + result.Python, result.Environment, StringComparison.Ordinal);
        Assert.Contains("PYTHONHOME=", result.Environment, StringComparison.Ordinal);
        Assert.Contains("PYTHONPATH=", result.Environment, StringComparison.Ordinal);
        Assert.Contains("PYTHONNOUSERSITE=1", result.Environment, StringComparison.Ordinal);
        Assert.Contains("DOTNET_EMSCRIPTEN_NODE_JS=selected-sdk-node", result.Environment, StringComparison.Ordinal);
        Assert.Equal(result.Python, result.ObservedPython.Trim());
        if (os == "Windows_NT") { Assert.Equal(Path.GetDirectoryName(result.Python) + Path.DirectorySeparatorChar, result.ToolsPath.Trim()); }
    }

    /// <summary>Prepared modes cannot use Setup as a fallback, even when the old global authorization is set.</summary>
    [Theory]
    [InlineData("LumytePlanExecution", false, true)]
    [InlineData("LumytePlanExecution", true, false)]
    [InlineData("LumyteNativeSkip", false, true)]
    [InlineData("NoBuild", false, true)]
    public async Task MissingInvalidOrUnmarkedHandoffFailsBeforeSetupAsync(string mode, bool pathExists, bool marker)
    {
        Result result = await RunAsync(mode, "Unix", pathExists, marker, globallyAuthorized: true);
        Assert.NotEqual(0, result.ExitCode);
        Assert.False(result.Setup);
        Assert.Contains("prepared", result.Output, StringComparison.OrdinalIgnoreCase);
    }

    /// <summary>Empty handoffs are rejected before the raw runner can bootstrap in every consumption mode.</summary>
    [Theory]
    [InlineData("LumytePlanExecution")]
    [InlineData("LumyteNativeSkip")]
    [InlineData("NoBuild")]
    public async Task EmptyHandoffCannotBootstrapAsync(string mode)
    {
        Result result = await RunAsync(mode, "Unix", pathExists: false, marker: true, emptyPath: true);
        Assert.NotEqual(0, result.ExitCode);
        Assert.False(result.Setup);
        Assert.Contains("prepared", result.Output, StringComparison.OrdinalIgnoreCase);
    }

    /// <summary>The target itself enforces cache-only consumption even without the engine guard import.</summary>
    [Fact]
    public async Task NoBuildWithoutPlanGuardCannotProvisionAsync()
    {
        Result result = await RunAsync("NoBuild", "Unix", pathExists: false, marker: true, globallyAuthorized: true, emptyPath: true, importGuard: false);
        Assert.NotEqual(0, result.ExitCode);
        Assert.False(result.Setup);
        Assert.Contains("Setup/bootstrap is forbidden", result.Output, StringComparison.Ordinal);
    }

    /// <summary>A missing handoff must not turn a skipped design-time or missing-workload hook into work.</summary>
    [Theory]
    [InlineData("DesignTimeBuild")]
    [InlineData("_IsToolchainMissing")]
    public async Task InactiveHookRemainsInactiveAsync(string inactiveProperty)
    {
        Result result = await RunAsync("LumytePlanExecution", "Unix", pathExists: false, marker: false, inactiveProperty: inactiveProperty);
        Assert.True(result.ExitCode == 0, result.Output);
        Assert.False(result.Setup);
        Assert.DoesNotContain("EMSDK_PYTHON=", result.Environment, StringComparison.Ordinal);
    }

    /// <summary>Ordinary nonprepared builds retain their existing verified Setup route.</summary>
    [Fact]
    public async Task OrdinaryBuildStillInvokesSetupAsync()
    {
        Result result = await RunAsync("", "Unix", pathExists: true, marker: false);
        Assert.NotEqual(0, result.ExitCode); // The fixture Setup sentinel deliberately exits 97.
        Assert.True(result.Setup);
    }

    /// <summary>The actual Wasm adapter records the interpreter already used in its argv and tool identity.</summary>
    [NativeRunnerFact]
    public async Task WasmDefinitionHandsOffItsIdentityBoundInterpreterAsync()
    {
        string repository = Repository();
        string root = Path.Combine(repository, "artifacts/tests/wasm-python-metadata-" + Guid.NewGuid().ToString("N"));
        Directory.CreateDirectory(root);
        try
        {
            string rust = Path.Combine(root, "rust");
            Directory.CreateDirectory(Path.Combine(rust, "bin"));
            Directory.CreateDirectory(Path.Combine(rust, "lib/rustlib/src/rust/library"));
            File.WriteAllText(Path.Combine(rust, "lib/rustlib/src/rust/library/Cargo.toml"), "fixture metadata");
            string cargo = Path.Combine(rust, "bin", OperatingSystem.IsWindows() ? "cargo.exe" : "cargo");
            string rustc = Path.Combine(rust, "bin", OperatingSystem.IsWindows() ? "rustc.exe" : "rustc");
            string python = Path.Combine(root, "python/python");
            string sdk = Path.Combine(root, "sdk");
            string cache = Path.Combine(root, "cache");
            string nodeRoot = Path.Combine(root, "node");
            string node = Path.Combine(nodeRoot, "bin", OperatingSystem.IsWindows() ? "node.exe" : "node");
            foreach (string path in new[] { cargo, rustc, python, node })
            {
                Directory.CreateDirectory(Path.GetDirectoryName(path)!);
                File.WriteAllText(path, "metadata fixture: must not execute");
            }
            Directory.CreateDirectory(sdk);
            Directory.CreateDirectory(cache);
            Type type = Assembly.LoadFrom(Path.GetFullPath(Environment.GetEnvironmentVariable("LUMYTE_TEST_NATIVE_RUNNER")!)).GetType("Lumyte.Build.LegacyNativeAdapter", true)!;
            object adapter = Activator.CreateInstance(type, repository, Dotnet, true)!;
            JsonElement evaluation = JsonSerializer.SerializeToElement(new
            {
                Properties = new Dictionary<string, string>
                {
                    ["MSBuildAllProjects"] = Path.Combine(repository, "build/Targets/ParleyBrowser.targets"),
                    ["RuntimeIdentifier"] = "browser-wasm",
                    ["LumyteParleyPythonPath"] = python,
                    ["LumyteWgpuCargo"] = cargo,
                    ["LumyteWgpuRustc"] = rustc,
                    ["EmscriptenSdkToolsPath"] = sdk,
                    ["EmscriptenCacheSdkCacheDir"] = cache,
                    ["EmscriptenNodeToolsPath"] = nodeRoot,
                },
            });
            var task = (Task<IReadOnlyList<NativeBuildDefinition>>)type.GetMethod("ReadAsync")!.Invoke(adapter,
                [repository, Path.Combine(repository, "samples/Lumyte.Documentation.Runner/Lumyte.Documentation.Runner.csproj"), new Dictionary<string, string>(), evaluation, CancellationToken.None])!;
            NativeBuildDefinition definition = Assert.Single(await task);
            Dictionary<string, string> properties = JsonSerializer.Deserialize<Dictionary<string, string>>(definition.Options["ConstantProperties"])!;
            Assert.Equal(python, properties["LumyteParleyPythonPath"]);
            Assert.Equal("true", properties["LumyteNativeAdapterPrepared_parley_wasm"]);
            string[] arguments = JsonSerializer.Deserialize<string[]>(definition.Options["Arguments"])!;
            Assert.Equal(python, arguments[Array.IndexOf(arguments, "--python") + 1]);
            Assert.Contains(Path.GetDirectoryName(python)!, JsonSerializer.Deserialize<string[]>(definition.Options["ToolInputs"])!);
        }
        finally { Directory.Delete(root, true); }
    }

    private sealed record Result(int ExitCode, string Output, bool Setup, string Python, string Environment, string ObservedPython, string ToolsPath);
    private static async Task<Result> RunAsync(string mode, string os, bool pathExists, bool marker, bool globallyAuthorized = false, string? inactiveProperty = null, bool emptyPath = false, bool importGuard = true)
    {
        string root = Path.Combine(Path.GetTempPath(), "emscripten-python-" + Guid.NewGuid().ToString("N"));
        Directory.CreateDirectory(root);
        try
        {
            string project = Path.Combine(root, "fixture.proj");
            string python = Path.Combine(root, "selected/python");
            Directory.CreateDirectory(Path.GetDirectoryName(python)!);
            if (pathExists) { File.WriteAllText(python, "selected interpreter fixture"); }
            string setup = Path.Combine(root, "setup-invoked");
            string pathFile = Path.Combine(root, "stale-path.txt");
            File.WriteAllText(pathFile, "stale interpreter must not replace prepared path");
            var properties = new XElement("PropertyGroup", new XElement("OS", os),
                new XElement("LumytePlanExecution", "false"), new XElement("LumyteNativeSkip", "false"), new XElement("NoBuild", "false"), new XElement("LumyteParleyPythonPath", emptyPath ? "" : python),
                new XElement("LumyteParleyPythonPathFile", pathFile), new XElement("LumyteNativeAdapterPrepared_parley_wasm", marker ? "true" : "false"),
                new XElement("LumyteNativeActionAuthorized", globallyAuthorized ? "true" : "false"));
            if (mode.Length > 0) { properties.Add(new XElement(mode, "true")); }
            if (inactiveProperty is not null) { properties.Add(new XElement(inactiveProperty, "true")); }
            var projectXml = new XDocument(new XElement("Project", properties,
                new XElement("Import", new XAttribute("Project", Path.Combine(Repository(), "build/Targets/EmscriptenPython.targets"))),
                new XElement("PropertyGroup", new XElement("_LumyteParleyBuildCommand", "echo setup > \"" + setup + "\" && exit 97")),
                new XElement("Import", new XAttribute("Project", Path.Combine(Repository(), "modules/build/src/Lumyte.Build/MSBuild/Lumyte.PlanGuard.targets"))),
                new XElement("Target", new XAttribute("Name", "_SetupEmscripten"), new XElement("ItemGroup", new XElement("EmscriptenEnvVars", new XAttribute("Include", "DOTNET_EMSCRIPTEN_NODE_JS=selected-sdk-node")))),
                new XElement("Target", new XAttribute("Name", "Inspect"), new XAttribute("DependsOnTargets", "_SetupEmscripten"),
                    new XElement("WriteLinesToFile", new XAttribute("File", Path.Combine(root, "environment")), new XAttribute("Lines", "@(EmscriptenEnvVars)")),
                    new XElement("WriteLinesToFile", new XAttribute("File", Path.Combine(root, "python")), new XAttribute("Lines", "$(LumyteParleyPythonPath)")),
                    new XElement("WriteLinesToFile", new XAttribute("File", Path.Combine(root, "tools")), new XAttribute("Lines", "$(EmscriptenPythonToolsPath)")))));
            if (!importGuard)
            {
                projectXml.Root!.Elements("Import").Where(import => ((string)import.Attribute("Project")!).EndsWith("Lumyte.PlanGuard.targets", StringComparison.Ordinal)).Remove();
            }
            projectXml.Save(project);
            var start = new ProcessStartInfo(Dotnet) { WorkingDirectory = root, UseShellExecute = false, RedirectStandardOutput = true, RedirectStandardError = true };
            foreach (string argument in new[] { "msbuild", project, "-nologo", "-t:Inspect", "-v:minimal" }) { start.ArgumentList.Add(argument); }
            using Process process = Process.Start(start)!;
            Task<string> stdout = process.StandardOutput.ReadToEndAsync(), stderr = process.StandardError.ReadToEndAsync();
            await process.WaitForExitAsync();
            string Read(string name) => File.Exists(Path.Combine(root, name)) ? File.ReadAllText(Path.Combine(root, name)) : "";
            return new(process.ExitCode, await stdout + await stderr, File.Exists(setup), python, Read("environment"), Read("python"), Read("tools"));
        }
        finally { Directory.Delete(root, true); }
    }
    private static string Repository()
    {
        string? path = AppContext.BaseDirectory;
        while (path is not null && !File.Exists(Path.Combine(path, "build/Targets/EmscriptenPython.targets"))) { path = Path.GetDirectoryName(path); }
        return path ?? throw new DirectoryNotFoundException("Keep isolated artifacts beneath the repository.");
    }
    private static string Dotnet => Environment.GetEnvironmentVariable("DOTNET_HOST_PATH")
        ?? Path.GetFullPath(Path.Combine(System.Runtime.InteropServices.RuntimeEnvironment.GetRuntimeDirectory(), "..", "..", "..", OperatingSystem.IsWindows() ? "dotnet.exe" : "dotnet"));
}
