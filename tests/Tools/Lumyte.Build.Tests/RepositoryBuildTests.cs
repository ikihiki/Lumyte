using System.Text.Json;
using System.Xml.Linq;
using Xunit;

namespace Lumyte.Build.Tests;

/// <summary>Checks the repository targets through real Fallout execution and controlled dotnet processes.</summary>
public sealed class RepositoryBuildTests
{
    /// <summary>The tabs gate runs retained controls, actual editor connections and the public sample.</summary>
    /// <returns>The asynchronous assertion.</returns>
    [Fact]
    [Trait("Execution", "Integration")]
    public async Task TabsGateUsesActualEditorAndPublicSampleAsync()
    {
        using var fixture = new BuildFixture();
        BuildFixture.ProcessResult result = await fixture.RunAsync("Test", "--suite", "ui", "--feature", "tabs", "--dotnet-path", fixture.DotnetTool, "--no-build");
        AssertSuccess(result);
        JsonElement[] records = fixture.Records("dotnet");
        Assert.Equal(["test", "test", "run"], Commands(records));
        Assert.Contains("tests/UI/Lumyte.UI.Controls.Tests", Arguments(records[0]));
        Assert.Contains("tests/UI/Lumyte.UI.TextEditing.Tests", Arguments(records[1]));
        Assert.Contains("features/ui/tabs.md#workflow", Arguments(records[2]));
    }

    /// <summary>The tabs native gate retains both strict warning switches and serialized publication.</summary>
    /// <returns>The asynchronous assertion.</returns>
    [Fact]
    [Trait("Execution", "Integration")]
    public async Task TabsAotGateUsesStrictPublishAsync()
    {
        using var fixture = new BuildFixture();
        fixture.Environment["LUMYTE_TEST_DOTNET_FAIL_COMMAND"] = "publish";
        fixture.Environment["LUMYTE_TEST_DOTNET_EXIT"] = "23";
        BuildFixture.ProcessResult result = await fixture.RunAsync("Test", "--suite", "ui", "--feature", "tabs", "--aot", "--dotnet-path", fixture.DotnetTool);
        Assert.NotEqual(0, result.ExitCode);
        JsonElement publish = Assert.Single(fixture.Records("dotnet"));
        Assert.Contains("samples/Lumyte.Documentation.Runner", Arguments(publish));
        Assert.Contains("-p:LumyteSamplePlatform=Aot", Arguments(publish));
        Assert.Contains("-p:PublishAot=true", Arguments(publish));
        Assert.Contains("-p:ILLinkTreatWarningsAsErrors=true", Arguments(publish));
        Assert.Contains("-p:IlcTreatWarningsAsErrors=true", Arguments(publish));
        Assert.Contains("-m:1", Arguments(publish));
    }

    /// <summary>The layout gate invokes the built core suite and the font-free public sample.</summary>
    /// <returns>The asynchronous process assertion.</returns>
    [Fact]
    [Trait("Execution", "Integration")]
    public async Task LayoutGateUsesCoreTestsAndPublicSampleAsync()
    {
        using var fixture = new BuildFixture();
        BuildFixture.ProcessResult result = await fixture.RunAsync("Test", "--suite", "ui", "--feature", "layout", "--dotnet-path", fixture.DotnetTool, "--no-build");
        AssertSuccess(result);
        JsonElement[] records = fixture.Records("dotnet");
        Assert.Equal(["test", "run"], Commands(records));
        Assert.Contains("tests/UI/Lumyte.UI.Tests", Arguments(records[0]));
        Assert.Contains("features/ui/layout.md#workflow", Arguments(records[1]));
        Assert.Contains("--no-build", Arguments(records[1]));
        Assert.Contains("--no-restore", Arguments(records[0]));
    }

    /// <summary>The scroll gate invokes both suites and the public sample.</summary>
    /// <returns>The asynchronous assertion.</returns>
    [Fact]
    [Trait("Execution", "Integration")]
    public async Task ScrollGateUsesCoreControlsAndPublicSampleAsync()
    {
        using var fixture = new BuildFixture();
        BuildFixture.ProcessResult result = await fixture.RunAsync("Test", "--suite", "ui", "--feature", "scroll", "--dotnet-path", fixture.DotnetTool, "--no-build");
        AssertSuccess(result);
        JsonElement[] records = fixture.Records("dotnet");
        Assert.Equal(["test", "test", "run"], Commands(records));
        Assert.Contains("tests/UI/Lumyte.UI.Tests", Arguments(records[0]));
        Assert.Contains("tests/UI/Lumyte.UI.Controls.Tests", Arguments(records[1]));
        Assert.Contains("features/ui/scroll.md#workflow", Arguments(records[2]));
    }

    /// <summary>The scroll native gate publishes with both strict warning switches.</summary>
    /// <returns>The asynchronous assertion.</returns>
    [Fact]
    [Trait("Execution", "Integration")]
    public async Task ScrollAotGateUsesStrictPublishAsync()
    {
        using var fixture = new BuildFixture();
        fixture.Environment["LUMYTE_TEST_DOTNET_FAIL_COMMAND"] = "publish";
        fixture.Environment["LUMYTE_TEST_DOTNET_EXIT"] = "23";
        BuildFixture.ProcessResult result = await fixture.RunAsync("Test", "--suite", "ui", "--feature", "scroll", "--aot", "--dotnet-path", fixture.DotnetTool);
        Assert.NotEqual(0, result.ExitCode);
        JsonElement publish = Assert.Single(fixture.Records("dotnet"));
        Assert.Contains("samples/Lumyte.Documentation.Runner", Arguments(publish));
        Assert.Contains("-p:LumyteSamplePlatform=Aot", Arguments(publish));
        Assert.Contains("-p:PublishAot=true", Arguments(publish));
        Assert.Contains("-p:ILLinkTreatWarningsAsErrors=true", Arguments(publish));
        Assert.Contains("-p:IlcTreatWarningsAsErrors=true", Arguments(publish));
    }

    /// <summary>The numeric gate runs actual control, editor and automation suites plus the public sample.</summary>
    /// <returns>The asynchronous assertion.</returns>
    [Fact]
    [Trait("Execution", "Integration")]
    public async Task NumericGateUsesActualEditorAndPublicSampleAsync()
    {
        using var fixture = new BuildFixture();
        BuildFixture.ProcessResult result = await fixture.RunAsync("Test", "--suite", "ui", "--feature", "numeric", "--dotnet-path", fixture.DotnetTool, "--no-build");
        AssertSuccess(result);
        JsonElement[] records = fixture.Records("dotnet");
        Assert.Equal(["test", "test", "test", "run"], Commands(records));
        Assert.Contains("tests/UI/Lumyte.UI.Controls.Tests", Arguments(records[0]));
        Assert.Contains("tests/UI/Lumyte.UI.TextEditing.Tests", Arguments(records[1]));
        Assert.Contains("tests/UI/Lumyte.UI.Automation.Tests", Arguments(records[2]));
        Assert.Contains("features/ui/numeric.md#workflow", Arguments(records[3]));
    }

    /// <summary>The numeric native gate enforces both trimming and compiler warnings.</summary>
    /// <returns>The asynchronous assertion.</returns>
    [Fact]
    [Trait("Execution", "Integration")]
    public async Task NumericAotGateUsesStrictPublishAsync()
    {
        using var fixture = new BuildFixture();
        fixture.Environment["LUMYTE_TEST_DOTNET_FAIL_COMMAND"] = "publish";
        fixture.Environment["LUMYTE_TEST_DOTNET_EXIT"] = "23";
        BuildFixture.ProcessResult result = await fixture.RunAsync("Test", "--suite", "ui", "--feature", "numeric", "--aot", "--dotnet-path", fixture.DotnetTool);
        Assert.NotEqual(0, result.ExitCode);
        JsonElement publish = Assert.Single(fixture.Records("dotnet"));
        Assert.Contains("samples/Lumyte.Documentation.Runner", Arguments(publish));
        Assert.Contains("-p:LumyteSamplePlatform=Aot", Arguments(publish));
        Assert.Contains("-p:PublishAot=true", Arguments(publish));
        Assert.Contains("-p:ILLinkTreatWarningsAsErrors=true", Arguments(publish));
        Assert.Contains("-p:IlcTreatWarningsAsErrors=true", Arguments(publish));
    }

    /// <summary>The collection native gate enforces trimming and compiler warnings.</summary>
    /// <returns>The asynchronous assertion.</returns>
    [Fact]
    [Trait("Execution", "Integration")]
    public async Task CollectionsAotGateUsesStrictPublishAsync()
    {
        using var fixture = new BuildFixture();
        fixture.Environment["LUMYTE_TEST_DOTNET_FAIL_COMMAND"] = "publish";
        fixture.Environment["LUMYTE_TEST_DOTNET_EXIT"] = "23";
        BuildFixture.ProcessResult result = await fixture.RunAsync("Test", "--suite", "ui", "--feature", "collections", "--aot", "--dotnet-path", fixture.DotnetTool);
        Assert.NotEqual(0, result.ExitCode);
        JsonElement publish = Assert.Single(fixture.Records("dotnet"));
        Assert.Contains("samples/Lumyte.Documentation.Runner", Arguments(publish));
        Assert.Contains("-p:LumyteSamplePlatform=Aot", Arguments(publish));
        Assert.Contains("-p:PublishAot=true", Arguments(publish));
        Assert.Contains("-p:ILLinkTreatWarningsAsErrors=true", Arguments(publish));
        Assert.Contains("-p:IlcTreatWarningsAsErrors=true", Arguments(publish));
    }

    /// <summary>Compilation restores once, preserves path boundaries and uses the requested application configuration.</summary>
    /// <returns>The asynchronous process assertion.</returns>
    [Fact]
    [Trait("Execution", "Integration")]
    public async Task CompileRestoresThenBuildsTheRequestedProjectAsync()
    {
        using var fixture = new BuildFixture();
        BuildFixture.ProcessResult result = await fixture.RunAsync("Compile", "--dotnet-path", fixture.DotnetTool, "--project", fixture.Project, "--configuration", "Debug");
        AssertSuccess(result);
        JsonElement[] records = fixture.Records("dotnet");
        Assert.Equal(["restore", "build"], Commands(records));
        Assert.All(records, record => Assert.Contains(fixture.Project, Arguments(record)));
        string[] build = Arguments(records[1]);
        Assert.Equal("Debug", Value(build, "--configuration"));
        Assert.Contains("--no-restore", build);
        string assembly = File.ReadAllText(Path.Combine(AppContext.BaseDirectory, "runner-path.txt")).Trim();
        Assert.All(records, record => Assert.Equal(assembly, record.GetProperty("environment").GetProperty("LUMYTE_BUILD_ASSEMBLY").GetString()));
    }

    /// <summary>Tests depend on the explicit restore/build targets and suppress their own implicit work.</summary>
    /// <returns>The asynchronous process assertion.</returns>
    /// <param name="target">The direct or grouped test entry point.</param>
    [Theory]
    [InlineData("Test")]
    [Trait("Execution", "Integration")]
    public async Task TestRunsOnlyAfterTheExplicitBuildAsync(string target)
    {
        using var fixture = new BuildFixture();
        BuildFixture.ProcessResult result = await fixture.RunAsync(target, "--dotnet-path", fixture.DotnetTool, "--project", fixture.Project);
        AssertSuccess(result);
        JsonElement[] records = fixture.Records("dotnet");
        Assert.Equal(["restore", "build", "test"], Commands(records));
        string[] test = Arguments(records[^1]);
        Assert.Contains(fixture.Project, test);
        Assert.Equal("Release", Value(test, "--configuration"));
        Assert.Contains("--no-build", test);
        Assert.Contains("--no-restore", test);
    }

    /// <summary>A failed compile cannot continue into the test process.</summary>
    /// <returns>The asynchronous failure assertion.</returns>
    [Fact]
    [Trait("Execution", "Integration")]
    public async Task BuildFailureStopsDependentTestsAsync()
    {
        using var fixture = new BuildFixture();
        fixture.Environment["LUMYTE_TEST_DOTNET_FAIL_COMMAND"] = "build";
        fixture.Environment["LUMYTE_TEST_DOTNET_EXIT"] = "23";
        BuildFixture.ProcessResult result = await fixture.RunAsync("Test", "--dotnet-path", fixture.DotnetTool, "--project", fixture.Project);
        Assert.NotEqual(0, result.ExitCode);
        Assert.Contains("23", result.Output + result.Error, StringComparison.Ordinal);
        Assert.Equal(["restore", "build"], Commands(fixture.Records("dotnet")));
    }

    /// <summary>No-build mode uses staged test outputs without restoring or compiling the project.</summary>
    /// <returns>The asynchronous reuse assertion.</returns>
    [Fact]
    [Trait("Execution", "Integration")]
    public async Task NoBuildRunsOnlyTheTestProcessAsync()
    {
        using var fixture = new BuildFixture();
        BuildFixture.ProcessResult result = await fixture.RunAsync("Test", "--dotnet-path", fixture.DotnetTool, "--project", fixture.Project, "--no-build");
        AssertSuccess(result);
        JsonElement test = Assert.Single(fixture.Records("dotnet"));
        Assert.Equal("test", Arguments(test)[0]);
        Assert.Contains("--no-build", Arguments(test));
        Assert.Contains("--no-restore", Arguments(test));
    }

    /// <summary>No-restore mode still compiles while avoiding a redundant restore target.</summary>
    /// <returns>The asynchronous reuse assertion.</returns>
    [Fact]
    [Trait("Execution", "Integration")]
    public async Task NoRestoreStillBuildsTheRequestedProjectAsync()
    {
        using var fixture = new BuildFixture();
        BuildFixture.ProcessResult result = await fixture.RunAsync("Compile", "--dotnet-path", fixture.DotnetTool, "--project", fixture.Project, "--no-restore");
        AssertSuccess(result);
        JsonElement build = Assert.Single(fixture.Records("dotnet"));
        Assert.Equal("build", Arguments(build)[0]);
        Assert.Contains("--no-restore", Arguments(build));
    }

    /// <summary>Publish keeps the selected project, runtime and Unicode output as separate arguments.</summary>
    /// <returns>The asynchronous publication assertion.</returns>
    [Fact]
    [Trait("Execution", "Integration")]
    public async Task PublishForwardsRuntimeAndOutputAsync()
    {
        using var fixture = new BuildFixture();
        BuildFixture.ProcessResult result = await fixture.RunAsync("Publish", "--dotnet-path", fixture.DotnetTool, "--project", fixture.Project, "--runtime", "linux-x64");
        AssertSuccess(result);
        JsonElement publish = Assert.Single(fixture.Records("dotnet"), record => Arguments(record)[0] == "publish");
        string[] arguments = Arguments(publish);
        Assert.Contains(fixture.Project, arguments);
        Assert.Equal("linux-x64", Value(arguments, "--runtime"));
        Assert.Equal(fixture.Output, Value(arguments, "--output"));
        Assert.Contains("-m:1", arguments);
    }

    /// <summary>Pack selects the requested project and reuses the explicit compile target's output.</summary>
    /// <returns>The asynchronous package assertion.</returns>
    [Fact]
    [Trait("Execution", "Integration")]
    public async Task PackUsesTheRequestedProjectWithoutImplicitBuildAsync()
    {
        using var fixture = new BuildFixture();
        BuildFixture.ProcessResult result = await fixture.RunAsync("Distribution", "--distribution-output", "packages", "--dotnet-path", fixture.DotnetTool, "--project", fixture.Project);
        AssertSuccess(result);
        JsonElement pack = Assert.Single(fixture.Records("dotnet"), record => Arguments(record)[0] == "pack");
        string[] arguments = Arguments(pack);
        Assert.Contains(fixture.Project, arguments);
        Assert.Contains("--no-build", arguments);
        Assert.Contains("--no-restore", arguments);
        Assert.Equal(fixture.Output, Value(arguments, "--output"));
    }

    /// <summary>Default packaging evaluates source project packability in one MSBuild process, excluding intermediate projects.</summary>
    /// <returns>The asynchronous project-discovery assertion.</returns>
    [Fact]
    [Trait("Execution", "Integration")]
    public async Task PackDiscoversOnlyPackableSourceProjectsAsync()
    {
        using var fixture = new BuildFixture();
        string source = Path.Combine(fixture.Root, "src");
        Directory.CreateDirectory(Path.Combine(source, "obj"));
        string packable = Path.Combine(source, "Packable.csproj");
        File.WriteAllText(packable, File.ReadAllText(fixture.Project));
        File.WriteAllText(Path.Combine(source, "Unpackable.csproj"), "<Project><PropertyGroup><IsPackable>false</IsPackable></PropertyGroup></Project>");
        File.WriteAllText(Path.Combine(source, "Lumyte.Graphics.Text.Parley.csproj"), File.ReadAllText(fixture.Project));
        File.WriteAllText(Path.Combine(source, "obj", "Intermediate.csproj"), File.ReadAllText(fixture.Project));
        BuildFixture.ProcessResult result = await fixture.RunAsync("Distribution", "--distribution-output", "packages", "--dotnet-path", fixture.DotnetTool, "--no-build", "--skip-parley-package");
        AssertSuccess(result);
        JsonElement[] records = fixture.Records("dotnet");
        JsonElement pack = Assert.Single(records);
        Assert.Equal("msbuild", Arguments(pack)[0]);
        Assert.Contains("-p:NoBuild=true", Arguments(pack));
        var traversal = XDocument.Load(Arguments(pack)[1]);
        string[] projects = traversal.Descendants("PackageProject").Select(element => element.Attribute("Include")!.Value).ToArray();
        Assert.Equal(2, projects.Length);
        Assert.Contains(packable, projects);
        Assert.DoesNotContain(projects, path => path.EndsWith("Intermediate.csproj", StringComparison.Ordinal));
        Assert.Equal("Pack", Assert.Single(traversal.Descendants("MSBuild")).Attribute("Targets")!.Value);
    }

    /// <summary>Explicit package opt-out avoids invoking dotnet pack for the native Parley package.</summary>
    /// <returns>The asynchronous package-selection assertion.</returns>
    [Fact]
    [Trait("Execution", "Integration")]
    public async Task SkipParleyPackageDoesNotInvokePackAsync()
    {
        using var fixture = new BuildFixture();
        string project = Path.Combine(fixture.Root, "Lumyte.Graphics.Text.Parley.csproj");
        File.WriteAllText(project, File.ReadAllText(fixture.Project));
        BuildFixture.ProcessResult result = await fixture.RunAsync("Distribution", "--distribution-output", "packages", "--dotnet-path", fixture.DotnetTool, "--project", project, "--no-build", "--skip-parley-package");
        AssertSuccess(result);
        Assert.False(Directory.Exists(fixture.Log));
    }

    /// <summary>Explicit Wgpu package deferral leaves the missing-RID release gate intact.</summary>
    /// <returns>The asynchronous package-selection assertion.</returns>
    [Fact]
    [Trait("Execution", "Integration")]
    public async Task SkipWgpuPackageDoesNotInvokePackAsync()
    {
        using var fixture = new BuildFixture();
        string project = Path.Combine(fixture.Root, "Lumyte.Graphics.Wgpu.csproj");
        File.WriteAllText(project, File.ReadAllText(fixture.Project));
        BuildFixture.ProcessResult result = await fixture.RunAsync("Distribution", "--distribution-output", "packages", "--dotnet-path", fixture.DotnetTool, "--project", project, "--no-build", "--skip-wgpu-package");
        AssertSuccess(result);
        Assert.False(Directory.Exists(fixture.Log));
    }

    /// <summary>A failure in the packaging traversal fails the build runner.</summary>
    /// <returns>The asynchronous failure assertion.</returns>
    [Fact]
    [Trait("Execution", "Integration")]
    public async Task BatchPackFailureIsPropagatedAsync()
    {
        using var fixture = new BuildFixture();
        string source = Path.Combine(fixture.Root, "src");
        Directory.CreateDirectory(source);
        File.Copy(fixture.Project, Path.Combine(source, "Packable.csproj"));
        fixture.Environment["LUMYTE_TEST_DOTNET_FAIL_COMMAND"] = "msbuild";
        fixture.Environment["LUMYTE_TEST_DOTNET_EXIT"] = "23";
        BuildFixture.ProcessResult result = await fixture.RunAsync("Distribution", "--distribution-output", "packages", "--dotnet-path", fixture.DotnetTool, "--no-build");
        Assert.NotEqual(0, result.ExitCode);
        Assert.Contains("23", result.Output + result.Error, StringComparison.Ordinal);
        Assert.Single(fixture.Records("dotnet"));
    }

    /// <summary>Host selection keeps new shared projects and removes only foreign platform projects.</summary>
    /// <returns>The asynchronous solution-selection assertion.</returns>
    [Fact]
    [Trait("Execution", "Integration")]
    public async Task HostSolutionPreservesSharedProjectsAndBuildMetadataAsync()
    {
        using var fixture = new BuildFixture();
        const string Solution = """
            <Solution>
              <Folder Name="/src/">
                <Project Path="src/Lumyte.Platform.Linux.csproj" />
                <Project Path="src/Lumyte.Platform.Windows.csproj" />
                <Project Path="src/Lumyte.Graphics.Direct3D12.csproj" />
                <Project Path="src/New.Shared.csproj" />
                <Project Path="build/_build.csproj"><Build Project="false" /></Project>
              </Folder>
            </Solution>
            """;
        File.WriteAllText(fixture.Solution, Solution);
        BuildFixture.ProcessResult result = await fixture.RunAsync("Compile", "--dotnet-path", fixture.DotnetTool, "--host-only");
        AssertSuccess(result);
        JsonElement[] records = fixture.Records("dotnet");
        Assert.Equal(["restore", "build"], Commands(records));
        string solution = Arguments(records[0])[1];
        Assert.All(records, record => Assert.Contains(solution, Arguments(record)));
        var document = XDocument.Load(solution);
        string[] paths = document.Descendants("Project").Select(project => project.Attribute("Path")!.Value).ToArray();
        Assert.All(paths, path => Assert.True(Path.IsPathFullyQualified(path)));
        Assert.Contains(Path.Combine(fixture.Root, "src", "New.Shared.csproj"), paths);
        Assert.Equal(OperatingSystem.IsLinux(), paths.Any(path => path.EndsWith("Lumyte.Platform.Linux.csproj", StringComparison.Ordinal)));
        Assert.Equal(OperatingSystem.IsWindows(), paths.Any(path => path.EndsWith("Lumyte.Platform.Windows.csproj", StringComparison.Ordinal)));
        Assert.Equal(OperatingSystem.IsWindows(), paths.Any(path => path.EndsWith("Lumyte.Graphics.Direct3D12.csproj", StringComparison.Ordinal)));
        Assert.Equal("false", Assert.Single(document.Descendants("Build")).Attribute("Project")!.Value);
    }

    /// <summary>Default host packaging cannot select an unbuilt foreign platform project.</summary>
    /// <returns>The asynchronous package-selection assertion.</returns>
    [Fact]
    [Trait("Execution", "Integration")]
    public async Task HostPackExcludesForeignPlatformProjectsAsync()
    {
        using var fixture = new BuildFixture();
        string source = Path.Combine(fixture.Root, "src");
        Directory.CreateDirectory(source);
        foreach (string name in new[] { "Lumyte.Platform.Linux", "Lumyte.Platform.Windows", "New.Shared" })
        {
            File.Copy(fixture.Project, Path.Combine(source, name + ".csproj"));
        }

        BuildFixture.ProcessResult result = await fixture.RunAsync("Distribution", "--distribution-output", "packages", "--dotnet-path", fixture.DotnetTool, "--host-only", "--no-build");
        AssertSuccess(result);
        JsonElement pack = Assert.Single(fixture.Records("dotnet"));
        var traversal = XDocument.Load(Arguments(pack)[1]);
        string[] packed = traversal.Descendants("PackageProject").Select(element => Path.GetFileNameWithoutExtension(element.Attribute("Include")!.Value)).ToArray();
        Assert.Contains("New.Shared", packed);
        Assert.Equal(OperatingSystem.IsLinux(), packed.Contains("Lumyte.Platform.Linux", StringComparer.Ordinal));
        Assert.Equal(OperatingSystem.IsWindows(), packed.Contains("Lumyte.Platform.Windows", StringComparer.Ordinal));
    }

    /// <summary>Formatting resolves generators from the same configuration as the compiled solution.</summary>
    /// <param name="configuration">The configuration whose build outputs are reused.</param>
    /// <returns>The asynchronous format-configuration assertion.</returns>
    [Theory]
    [InlineData("Release")]
    [InlineData("Debug")]
    [Trait("Execution", "Integration")]
    public async Task CheckFormatUsesTheSelectedConfigurationAsync(string configuration)
    {
        using var fixture = new BuildFixture();
        BuildFixture.ProcessResult result = await fixture.RunAsync("Quality", "--quality-scope", "managed", "--dotnet-path", fixture.DotnetTool, "--project", fixture.Project, "--configuration", configuration);
        AssertSuccess(result);
        JsonElement format = Assert.Single(fixture.Records("dotnet"));
        Assert.Equal("format", Arguments(format)[0]);
        Assert.Equal(configuration, format.GetProperty("environment").GetProperty("Configuration").GetString());
        Assert.Contains("--no-restore", Arguments(format));
    }

    private static string[] Commands(JsonElement[] records) => records.Select(record => Arguments(record)[0]).ToArray();

    private static string[] Arguments(JsonElement record) => record.GetProperty("arguments").EnumerateArray().Select(value => value.GetString()!).ToArray();

    private static string Value(string[] arguments, string option)
    {
        int index = Array.IndexOf(arguments, option);
        Assert.True(index >= 0 && index + 1 < arguments.Length, "Missing argument: " + option);
        return arguments[index + 1];
    }

    private static void AssertSuccess(BuildFixture.ProcessResult result)
        => Assert.True(result.ExitCode == 0, result.Output + "\n" + result.Error);
}
