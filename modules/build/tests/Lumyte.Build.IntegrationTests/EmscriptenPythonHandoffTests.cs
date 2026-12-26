using System.Diagnostics;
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

    /// <summary>Missing bound interpreters cannot use Setup as a fallback in any consumption mode.</summary>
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
        Assert.Contains("declared native producer", result.Output, StringComparison.OrdinalIgnoreCase);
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
        Assert.Contains("declared native producer", result.Output, StringComparison.OrdinalIgnoreCase);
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

    /// <summary>Tool-only SDK integration cannot provision an undeclared interpreter.</summary>
    [Fact]
    public async Task OrdinaryBuildCannotInventAnInterpreterAsync()
    {
        Result result = await RunAsync("", "Unix", pathExists: true, marker: false);
        Assert.NotEqual(0, result.ExitCode); // The fixture Setup sentinel deliberately exits 97.
        Assert.False(result.Setup);
    }

    /// <summary>The project-declared Cargo environment uses the same explicit interpreter for every SDK setting.</summary>
    [NativeRunnerFact]
    public async Task WasmDefinitionHandsOffItsIdentityBoundInterpreterAsync()
    {
        NativeBuildDefinition definition = Assert.Single(await NativeDeclarationFixture.ReadAsync(
            "samples/Lumyte.Documentation.Runner/Lumyte.Documentation.Runner.csproj", new Dictionary<string, string> { ["LumyteSamplePlatform"] = "Browser" }), item => item.Id == "text-wasm-library");
        var options = definition.Options.ToDictionary(pair => pair.Key, pair => pair.Value);
        options["PythonExecutable"] = Path.Combine(Path.GetTempPath(), "selected-interpreter");
        IReadOnlyDictionary<string, string?> environment = NativeOutputResolver.Environment(definition with { Options = options }, Path.GetTempPath());
        foreach (string name in new[] { "PYTHON", "PYTHON3", "EMSDK_PYTHON" })
        { Assert.Equal(options["PythonExecutable"], environment[name]); }
        Assert.Equal("1", environment["PYTHONNOUSERSITE"]);
        Assert.Equal("1", environment["PYTHONDONTWRITEBYTECODE"]);
        Assert.Null(environment["PYTHONHOME"]);
        Assert.Null(environment["PYTHONPATH"]);
        Assert.Equal("Python", JsonSerializer.Deserialize<Dictionary<string, string>>(options["ToolProperties"])!["LumyteEmscriptenPython"]);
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
                new XElement("LumytePlanExecution", "false"), new XElement("LumyteNativeSkip", "false"), new XElement("NoBuild", "false"), new XElement("LumyteEmscriptenPython", emptyPath || !marker ? "" : python),
                new XElement("LumyteEmscriptenPythonFile", pathFile), new XElement("LumyteNativeAdapterPrepared_parley_wasm", marker ? "true" : "false"),
                new XElement("LumyteNativeActionAuthorized", globallyAuthorized ? "true" : "false"));
            if (mode.Length > 0) { properties.Add(new XElement(mode, "true")); }
            if (inactiveProperty is not null) { properties.Add(new XElement(inactiveProperty, "true")); }
            var projectXml = new XDocument(new XElement("Project", properties,
                new XElement("Import", new XAttribute("Project", Path.Combine(Repository(), "modules/build/src/Lumyte.Build/MSBuild/Cargo.Emscripten.targets"))),
                new XElement("PropertyGroup", new XElement("_LumyteParleyBuildCommand", "echo setup > \"" + setup + "\" && exit 97")),
                new XElement("Import", new XAttribute("Project", Path.Combine(Repository(), "modules/build/src/Lumyte.Build/MSBuild/Lumyte.PlanGuard.targets"))),
                new XElement("Target", new XAttribute("Name", "BuildLumyteDeclaredNative")),
                new XElement("Target", new XAttribute("Name", "_SetupEmscripten"), new XElement("ItemGroup", new XElement("EmscriptenEnvVars", new XAttribute("Include", "DOTNET_EMSCRIPTEN_NODE_JS=selected-sdk-node")))),
                new XElement("Target", new XAttribute("Name", "Inspect"), new XAttribute("DependsOnTargets", "_SetupEmscripten"),
                    new XElement("WriteLinesToFile", new XAttribute("File", Path.Combine(root, "environment")), new XAttribute("Lines", "@(EmscriptenEnvVars)")),
                    new XElement("WriteLinesToFile", new XAttribute("File", Path.Combine(root, "python")), new XAttribute("Lines", "$(LumyteEmscriptenPython)")),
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
        while (path is not null && !File.Exists(Path.Combine(path, "modules/build/src/Lumyte.Build/MSBuild/Cargo.Emscripten.targets"))) { path = Path.GetDirectoryName(path); }
        return path ?? throw new DirectoryNotFoundException("Keep isolated artifacts beneath the repository.");
    }
    private static string Dotnet => Environment.GetEnvironmentVariable("DOTNET_HOST_PATH")
        ?? Path.GetFullPath(Path.Combine(System.Runtime.InteropServices.RuntimeEnvironment.GetRuntimeDirectory(), "..", "..", "..", OperatingSystem.IsWindows() ? "dotnet.exe" : "dotnet"));
}
