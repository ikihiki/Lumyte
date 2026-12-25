using System.Diagnostics;
using System.Xml.Linq;
using Xunit;

namespace Lumyte.Build.IntegrationTests;

/// <summary>Runs real MSBuild guards without compilers, native tools, restore, or downloads.</summary>
public sealed class PlanGuardNativeConditionsTests
{
    private static string Repository
    {
        get
        {
            string? path = AppContext.BaseDirectory;
            while (path is not null && !File.Exists(Path.Combine(path, "build/Targets/Direct3D12Native.targets"))) { path = Path.GetDirectoryName(path); }
            return path ?? throw new DirectoryNotFoundException("Keep isolated test artifacts beneath the repository.");
        }
    }
    private static string Dotnet => Environment.GetEnvironmentVariable("DOTNET_HOST_PATH")
        ?? Path.GetFullPath(Path.Combine(System.Runtime.InteropServices.RuntimeEnvironment.GetRuntimeDirectory(), "..", "..", "..", OperatingSystem.IsWindows() ? "dotnet.exe" : "dotnet"));

    /// <summary>The real off-host native target must not prevent its managed facade from building.</summary>
    [Fact]
    public async Task InactiveHostTargetAllowsGuardedManagedBuildAsync()
    {
        string target = OperatingSystem.IsWindows() ? "BuildLumyteCefSupervisor" : "BuildLumyteDirect3D12Native";
        string import = OperatingSystem.IsWindows() ? "CefSupervisor.targets" : "Direct3D12Native.targets";
        Result result = await RunAsync(target, null, [], import);
        Assert.True(result.ExitCode == 0, result.Output);
        Assert.True(result.Managed);
        Assert.False(result.Native);
        Assert.Equal("authorized=", result.Authorization.Trim());
    }

    /// <summary>Only a genuinely active native leaf is rejected, including NoBuild native misuse.</summary>
    [Theory]
    [InlineData("BuildLumyteParleyNative", "")]
    [InlineData("BuildLumyteParleyNative", "true")]
    [InlineData("BuildLumyteParleyWasm", "")]
    [InlineData("BuildLumyteWgpuNative", "")]
    [InlineData("BuildLumyteUsvgNative", "")]
    public async Task ActiveUnplannedNativeExecIsBlockedAsync(string target, string noBuild)
    {
        Result result = await RunAsync(target, "true", [new("NoBuild", noBuild)]);
        Assert.NotEqual(0, result.ExitCode);
        Assert.Contains("refused implicit native compilation", result.Output, StringComparison.Ordinal);
        Assert.False(result.Native);
        Assert.False(result.Managed);
    }

    /// <summary>Both browser forms disable Parley desktop native work without global authorization.</summary>
    [Theory]
    [InlineData("RuntimeIdentifier", "browser-wasm")]
    [InlineData("LumyteParleyBrowser", "true")]
    public async Task BrowserInactiveParleyAllowsManagedBuildAsync(string name, string value)
    {
        const string Condition = "'$(RuntimeIdentifier)' != 'browser-wasm' and '$(LumyteParleyBrowser)' != 'true'";
        Result result = await RunAsync("BuildLumyteParleyNative", Condition, [new(name, value)]);
        Assert.True(result.ExitCode == 0, result.Output);
        Assert.True(result.Managed);
        Assert.False(result.Native);
        Assert.Equal("authorized=", result.Authorization.Trim());
    }

    /// <summary>NoBuild shader packaging must not be mistaken for a compiler invocation.</summary>
    [Fact]
    public async Task ShaderNoBuildHookIsInactiveButActiveShaderExecIsBlockedAsync()
    {
        const string Condition = "'@(SlangShader)' != '' and '$(NoBuild)' != 'true' and '$(LumyteShaderPrepared)' != 'true'";
        Result inactive = await RunAsync("CompileSlangShaders", Condition, [new("NoBuild", "true")], shader: true);
        Assert.True(inactive.ExitCode == 0, inactive.Output);
        Assert.True(inactive.Managed);
        Assert.False(inactive.Native);
        Result active = await RunAsync("CompileSlangShaders", Condition, [], shader: true);
        Assert.NotEqual(0, active.ExitCode);
        Assert.Contains("refused implicit native compilation", active.Output, StringComparison.Ordinal);
        Assert.False(active.Native);
    }

    /// <summary>Python setup is guarded only when it can execute, before it can provision tools.</summary>
    [Fact]
    public async Task WgpuPreparationMatchesExplicitPythonConditionAsync()
    {
        const string Condition = "'$(LumyteWgpuPython)' == ''";
        Result inactive = await RunAsync("PrepareLumyteWgpuPython", Condition, [new("LumyteWgpuPython", "already-selected-python")]);
        Assert.True(inactive.ExitCode == 0, inactive.Output);
        Assert.True(inactive.Managed);
        Assert.False(inactive.Native);
        Result active = await RunAsync("PrepareLumyteWgpuPython", Condition, []);
        Assert.NotEqual(0, active.ExitCode);
        Assert.False(active.Native);
    }

    /// <summary>Python setup remains guarded even when compilation is disabled or marked prepared.</summary>
    [Theory]
    [InlineData("false", "false")]
    [InlineData("true", "true")]
    public async Task WgpuPythonSetupCannotBeWaivedByCompilationFlagsAsync(string enabled, string prepared)
    {
        Result result = await RunAsync("PrepareLumyteWgpuPython", "'$(LumyteWgpuPython)' == ''", [new("LumyteBuildWgpuNative", enabled), new("LumyteNativeAdapterPrepared_wgpu", prepared)]);
        Assert.NotEqual(0, result.ExitCode);
        Assert.Contains("refused implicit native compilation", result.Output, StringComparison.Ordinal);
        Assert.False(result.Native);
    }

    /// <summary>Backend preparation skips its own raw leaf but never authorizes another backend.</summary>
    [Fact]
    public async Task PreparedMarkerIsScopedToItsOwnRawBackendAsync()
    {
        Result own = await RunAsync("BuildLumyteParleyNative", "'$(LumyteNativeAdapterPrepared_parley)' != 'true'", [new("LumyteNativeAdapterPrepared_parley", "true")]);
        Assert.True(own.ExitCode == 0, own.Output);
        Assert.False(own.Native);
        Assert.Equal("authorized=", own.Authorization.Trim());
        Result other = await RunAsync("BuildLumyteWgpuNative", "true", [new("LumyteNativeAdapterPrepared_parley", "true")]);
        Assert.NotEqual(0, other.ExitCode);
        Assert.Contains("refused implicit native compilation", other.Output, StringComparison.Ordinal);
        Assert.False(other.Native);
    }

    /// <summary>CEF is guarded on Linux and inactive on other hosts.</summary>
    [Fact]
    public async Task CefGuardMatchesLinuxProducerHostAsync()
    {
        Result result = await RunAsync("BuildLumyteCefSupervisor", "$([MSBuild]::IsOSPlatform('Linux'))", []);
        Assert.Equal(!OperatingSystem.IsLinux(), result.ExitCode == 0);
        Assert.False(result.Native);
        Assert.Equal(!OperatingSystem.IsLinux(), result.Managed);
    }

    /// <summary>The guard leaves the separately validated generic declaration projection untouched.</summary>
    [Fact]
    public async Task GenericDeclaredProjectionIsNotBlanketRejectedAsync()
    {
        Result result = await RunAsync("BuildLumyteDeclaredNative", "false", []);
        Assert.True(result.ExitCode == 0, result.Output);
        Assert.True(result.Managed);
        Assert.False(result.Native);
    }

    private sealed record Result(int ExitCode, string Output, bool Managed, bool Native, string Authorization);
    private static async Task<Result> RunAsync(string target, string? condition, KeyValuePair<string, string>[] properties, string? actualImport = null, bool shader = false)
    {
        string root = Path.Combine(Path.GetTempPath(), "plan-native-guard-" + Guid.NewGuid().ToString("N"));
        Directory.CreateDirectory(root);
        try
        {
            string project = Path.Combine(root, "fixture.proj");
            var group = new XElement("PropertyGroup", new XElement("LumytePlanExecution", "true"), new XElement("LumytePlannedProject", project),
                new XElement("LumyteBuildParleyNative", "true"), new XElement("LumyteBuildParleyWasm", "true"),
                new XElement("LumyteBuildWgpuNative", "true"), new XElement("LumyteBuildUsvgNative", "true"));
            foreach (KeyValuePair<string, string> property in properties) { group.Add(new XElement(property.Key, property.Value)); }
            var content = new XElement("Project", group);
            if (actualImport is not null)
            {
                content.Add(new XElement("Import", new XAttribute("Project", Path.Combine(Repository, "build/Targets", actualImport))));
            }
            else
            {
                content.Add(new XElement("Target", new XAttribute("Name", target), new XAttribute("Condition", condition!),
                    new XElement("Exec", new XAttribute("Command", "echo native > \"" + Path.Combine(root, "native.sentinel") + "\""))));
            }
            if (shader) { content.Add(new XElement("ItemGroup", new XElement("SlangShader", new XAttribute("Include", "fixture.slang")))); }
            content.Add(new XElement("Import", new XAttribute("Project", Path.Combine(Repository, "modules/build/src/Lumyte.Build/MSBuild/Lumyte.PlanGuard.targets"))));
            content.Add(new XElement("Target", new XAttribute("Name", "CoreCompile"),
                new XElement("WriteLinesToFile", new XAttribute("File", Path.Combine(root, "managed.sentinel")), new XAttribute("Lines", "managed")),
                new XElement("WriteLinesToFile", new XAttribute("File", Path.Combine(root, "authorization")), new XAttribute("Lines", "authorized=$(LumyteNativeActionAuthorized)"))));
            content.Add(new XElement("Target", new XAttribute("Name", "Build"), new XAttribute("DependsOnTargets", target + ";CoreCompile")));
            new XDocument(content).Save(project);
            var start = new ProcessStartInfo(Dotnet) { WorkingDirectory = root, UseShellExecute = false, RedirectStandardOutput = true, RedirectStandardError = true };
            foreach (string argument in new[] { "msbuild", project, "-nologo", "-t:Build", "-v:minimal" }) { start.ArgumentList.Add(argument); }
            using Process process = Process.Start(start)!;
            Task<string> stdout = process.StandardOutput.ReadToEndAsync(), stderr = process.StandardError.ReadToEndAsync();
            await process.WaitForExitAsync();
            return new(process.ExitCode, await stdout + await stderr, File.Exists(Path.Combine(root, "managed.sentinel")), File.Exists(Path.Combine(root, "native.sentinel")),
                File.Exists(Path.Combine(root, "authorization")) ? File.ReadAllText(Path.Combine(root, "authorization")) : "");
        }
        finally { Directory.Delete(root, true); }
    }
}
