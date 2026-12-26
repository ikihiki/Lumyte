using System.Diagnostics;
using System.Xml.Linq;
using Xunit;

namespace Lumyte.Build.IntegrationTests;

/// <summary>Tests the shared tool-declaration guard without product names or native compilers.</summary>
public sealed class PlanGuardNativeConditionsTests
{
    private static string Repository
    {
        get
        {
            string? path = AppContext.BaseDirectory;
            while (path is not null && !File.Exists(Path.Combine(path, "modules/build/src/Lumyte.Build/MSBuild/Lumyte.PlanGuard.targets"))) { path = Path.GetDirectoryName(path); }
            return path ?? throw new DirectoryNotFoundException();
        }
    }
    private static string Dotnet => Environment.GetEnvironmentVariable("DOTNET_HOST_PATH")
        ?? Path.GetFullPath(Path.Combine(System.Runtime.InteropServices.RuntimeEnvironment.GetRuntimeDirectory(), "..", "..", "..", OperatingSystem.IsWindows() ? "dotnet.exe" : "dotnet"));

    /// <summary>No product registration or NoBuild flag can authorize implicit native work.</summary>
    [Theory]
    [InlineData("LumyteCargoBuild", false)]
    [InlineData("LumyteCargoBuild", true)]
    [InlineData("LumyteCMakeBuild", false)]
    [InlineData("LumyteCMakeBuild", true)]
    [InlineData("LumytePythonBuild", false)]
    [InlineData("LumytePythonBuild", true)]
    public async Task ActiveUnplannedNativeExecIsBlockedAsync(string itemType, bool noBuild)
    {
        Result result = await RunAsync(itemType, active: true, skip: false, noBuild);
        Assert.NotEqual(0, result.ExitCode);
        Assert.Contains("refused implicit native compilation", result.Output, StringComparison.Ordinal);
        Assert.False(result.Native);
        Assert.False(result.Managed);
    }

    /// <summary>MSBuild's evaluated absence of a conditional producer requires no C# host-waiver table.</summary>
    [Theory]
    [InlineData("LumyteCargoBuild")]
    [InlineData("LumyteCMakeBuild")]
    [InlineData("LumytePythonBuild")]
    public async Task InactiveDeclarationsAllowManagedBuildAsync(string itemType)
    {
        Result result = await RunAsync(itemType, active: false, skip: false);
        Assert.Equal(0, result.ExitCode);
        Assert.True(result.Managed);
        Assert.False(result.Native);
    }

    /// <summary>Prepared managed execution skips the hook rather than granting global compilation authority.</summary>
    [Theory]
    [InlineData("LumyteCargoBuild")]
    [InlineData("LumyteCMakeBuild")]
    [InlineData("LumytePythonBuild")]
    public async Task PreparedConsumptionNeverEntersCompilerAsync(string itemType)
    {
        Result result = await RunAsync(itemType, active: true, skip: true);
        Assert.Equal(0, result.ExitCode);
        Assert.True(result.Managed);
        Assert.False(result.Native);
    }

    /// <summary>NoBuild shader metadata projection stays inactive while ordinary shader compilation is refused.</summary>
    [Theory]
    [InlineData(false)]
    [InlineData(true)]
    public async Task ShaderGuardRetainsNoBuildContractAsync(bool noBuild)
    {
        Result result = await RunAsync("SlangShader", active: true, skip: false, noBuild);
        Assert.Equal(noBuild, result.ExitCode == 0);
        Assert.Equal(noBuild, result.Managed);
        Assert.False(result.Native);
    }

    private sealed record Result(int ExitCode, string Output, bool Managed, bool Native);
    private static async Task<Result> RunAsync(string itemType, bool active, bool skip, bool noBuild = false)
    {
        string root = Path.Combine(Path.GetTempPath(), "tool-plan-guard-" + Guid.NewGuid().ToString("N"));
        Directory.CreateDirectory(root);
        try
        {
            string project = Path.Combine(root, "fixture.proj");
            bool shader = itemType == "SlangShader";
            string target = shader ? "CompileSlangShaders" : "BuildLumyteDeclaredNative";
            string condition = shader ? "'@(SlangShader)' != '' and '$(NoBuild)' != 'true'" : "'@(" + itemType + ")' != '' and '$(LumyteNativeSkip)' != 'true'";
            new XDocument(new XElement("Project",
                new XElement("PropertyGroup", new XElement("LumytePlanExecution", "true"), new XElement("LumytePlannedProject", project),
                    new XElement("LumyteNativeSkip", skip.ToString().ToLowerInvariant()), new XElement("NoBuild", noBuild.ToString().ToLowerInvariant())),
                new XElement("ItemGroup", new XElement(itemType, new XAttribute("Include", "arbitrary-project-input"),
                    new XAttribute("Condition", active ? "true" : "false"))),
                new XElement("Target", new XAttribute("Name", target), new XAttribute("Condition", condition),
                    new XElement("WriteLinesToFile", new XAttribute("File", Path.Combine(root, "native")), new XAttribute("Lines", "unexpected compiler"))),
                new XElement("Import", new XAttribute("Project", Path.Combine(Repository, "modules/build/src/Lumyte.Build/MSBuild/Lumyte.PlanGuard.targets"))),
                new XElement("Target", new XAttribute("Name", "CoreCompile"),
                    new XElement("WriteLinesToFile", new XAttribute("File", Path.Combine(root, "managed")), new XAttribute("Lines", "managed"))),
                new XElement("Target", new XAttribute("Name", "Build"), new XAttribute("DependsOnTargets", target + ";CoreCompile")))).Save(project);
            var start = new ProcessStartInfo(Dotnet) { WorkingDirectory = root, UseShellExecute = false, RedirectStandardOutput = true, RedirectStandardError = true };
            foreach (string argument in new[] { "msbuild", project, "-nologo", "-t:Build", "-v:minimal" }) { start.ArgumentList.Add(argument); }
            using Process process = Process.Start(start)!;
            Task<string> stdout = process.StandardOutput.ReadToEndAsync(), stderr = process.StandardError.ReadToEndAsync();
            await process.WaitForExitAsync();
            return new(process.ExitCode, await stdout + await stderr, File.Exists(Path.Combine(root, "managed")), File.Exists(Path.Combine(root, "native")));
        }
        finally { Directory.Delete(root, true); }
    }
}
