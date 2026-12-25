using System.Diagnostics;
using System.Text.Json;
using System.Text.Json.Nodes;
using System.Xml.Linq;
using Xunit;

namespace Lumyte.Build.Tests;

/// <summary>Checks evaluated Parley import inactivity without native compilation or provisioning.</summary>
public sealed class LegacyNativeInactiveImportTests
{
    private const string NativeImport = "build/Targets/ParleyNative.targets";
    private static string Repository
    {
        get
        {
            string? directory = AppContext.BaseDirectory;
            while (directory is not null && !File.Exists(Path.Combine(directory, "build/_build.csproj"))) { directory = Path.GetDirectoryName(directory); }
            return directory ?? throw new DirectoryNotFoundException("Run isolated test artifacts beneath the repository.");
        }
    }
    private static string Dotnet => Environment.GetEnvironmentVariable("DOTNET_HOST_PATH")
        ?? Path.GetFullPath(Path.Combine(System.Runtime.InteropServices.RuntimeEnvironment.GetRuntimeDirectory(), "..", "..", "..", OperatingSystem.IsWindows() ? "dotnet.exe" : "dotnet"));
    private static string[] Inactive(JsonElement evaluation) => LegacyNativeInactiveImports.Get(evaluation).ToArray();
    private static JsonElement Evaluation(string rid, string browser, string enabled = "true", bool imported = true) => JsonSerializer.SerializeToElement(new
    {
        Properties = new Dictionary<string, string>
        {
            ["RuntimeIdentifier"] = rid,
            ["LumyteParleyBrowser"] = browser,
            ["LumyteBuildParleyNative"] = enabled,
            ["MSBuildAllProjects"] = imported ? Path.Combine(Repository, NativeImport) : "",
        },
    });

    /// <summary>Only the browser guards that disable both native items and execution waive this import.</summary>
    [Theory]
    [InlineData("browser-wasm", "", true)]
    [InlineData("BROWSER-WASM", "", true)]
    [InlineData("", "true", true)]
    [InlineData("linux-x64", "TRUE", true)]
    [InlineData("linux-x64", "", false)]
    [InlineData("", "false", false)]
    public void BrowserConditionsMirrorMsbuildStringComparison(string rid, string browser, bool inactive) =>
        Assert.Equal(inactive, Inactive(Evaluation(rid, browser)).Contains(NativeImport));

    /// <summary>Disabled compilation is not proof of coverage for opaque desktop native assets.</summary>
    [Fact]
    public void DisabledProducerAndAbsentImportAreNotWaived()
    {
        Assert.Empty(Inactive(Evaluation("linux-x64", "", "false")));
        Assert.Empty(Inactive(Evaluation("browser-wasm", "", imported: false)));
    }

    /// <summary>Browser inactivity is specific to Parley native, not unrelated active imports.</summary>
    [Fact]
    public void BrowserInactivityDoesNotWaiveOtherLegacyImports()
    {
        string[] inactive = Inactive(Evaluation("browser-wasm", "true"));
        Assert.Equal([NativeImport], inactive);
        Assert.DoesNotContain("build/Targets/WgpuNative.targets", inactive);
        Assert.DoesNotContain("build/Targets/UsvgNative.targets", inactive);
        Assert.DoesNotContain("build/Targets/ParleyBrowser.targets", inactive);
    }

    /// <summary>Enriched immutable-snapshot paths produce only the known repository-relative declaration.</summary>
    [Fact]
    public void SnapshotEvaluationReturnsRepositoryRelativeImport()
    {
        JsonNode evaluation = JsonNode.Parse(Evaluation("browser-wasm", "").GetRawText())!;
        evaluation["Properties"]!["MSBuildAllProjects"] = Path.Combine(Path.GetTempPath(), "immutable-snapshot", NativeImport);
        Assert.Equal([NativeImport], Inactive(JsonSerializer.SerializeToElement(evaluation)));
    }

    /// <summary>Real target evaluation disables native None items only under browser conditions.</summary>
    [Theory]
    [InlineData("browser-wasm", "", "true", 0, true)]
    [InlineData("", "true", "true", 0, true)]
    [InlineData("", "", "true", 2, false)]
    [InlineData("", "", "false", 2, false)]
    public async Task RealTargetMetadataAgreesWithInactiveDeclarationAsync(string rid, string browser, string enabled, int items, bool inactive)
    {
        string root = Path.Combine(Path.GetTempPath(), "parley-import-" + Guid.NewGuid().ToString("N"));
        Directory.CreateDirectory(root);
        try
        {
            string project = Path.Combine(root, "fixture.proj");
            new XDocument(new XElement("Project",
                new XElement("PropertyGroup", new XElement("RuntimeIdentifier", rid), new XElement("LumyteParleyBrowser", browser), new XElement("LumyteBuildParleyNative", enabled)),
                new XElement("Import", new XAttribute("Project", Path.Combine(Repository, NativeImport))))).Save(project);
            var start = new ProcessStartInfo(Dotnet) { WorkingDirectory = root, UseShellExecute = false, RedirectStandardOutput = true, RedirectStandardError = true };
            foreach (string argument in new[] { "msbuild", project, "-nologo", "-getProperty:RuntimeIdentifier,LumyteParleyBrowser,LumyteBuildParleyNative,MSBuildAllProjects", "-getItem:None" }) { start.ArgumentList.Add(argument); }
            using Process process = Process.Start(start)!;
            Task<string> stdout = process.StandardOutput.ReadToEndAsync(), stderr = process.StandardError.ReadToEndAsync();
            await process.WaitForExitAsync();
            Assert.True(process.ExitCode == 0, await stderr);
            JsonNode data = JsonNode.Parse(await stdout)!;
            Assert.Equal(items, data["Items"]!["None"]!.AsArray().Count);
            // Match the planner's enrichment: this fixture's actual Import is known and evaluated.
            data["Properties"]!["MSBuildAllProjects"] = Path.Combine(Repository, NativeImport);
            Assert.Equal(inactive, Inactive(JsonSerializer.SerializeToElement(data)).Contains(NativeImport));
        }
        finally { Directory.Delete(root, true); }
    }
}
