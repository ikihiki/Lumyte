using System.Text.Json.Nodes;
using Xunit;

namespace Lumyte.Build.Tests;

/// <summary>Checks Core category selection and argument boundaries without timing thresholds.</summary>
public sealed class BenchmarkCatalogTests
{
    /// <summary>Only real target-specific project roots participate in selection.</summary>
    [Fact]
    public void DiscoversTargetProjectsAndRejectsMissingSelection()
    {
        string root = Path.Combine(Path.GetTempPath(), "Core catalog " + Guid.NewGuid().ToString("N"));
        try
        {
            AddProject(root, "Lumyte.Signals");
            AddProject(root, "Lumyte.Mathematics");
            Directory.CreateDirectory(Path.Combine(root, "benchmarks", "Core", "Shared"));
            Directory.CreateDirectory(Path.Combine(root, "benchmarks", "Core", "Missing.Benchmark"));
            string[] all = BenchmarkCatalog.SelectProjects(root, "*");
            Assert.Equal(2, all.Length);
            Assert.EndsWith("Lumyte.Mathematics.Benchmark.csproj", all[0], StringComparison.Ordinal);
            Assert.Single(BenchmarkCatalog.SelectProjects(root, "Lumyte.Signals"));
            Assert.Single(BenchmarkCatalog.SelectProjects(root, "Lumyte.Signals.Benchmark"));
            Assert.Throws<ArgumentException>(() => BenchmarkCatalog.SelectProjects(root, "NoSuchProject"));
        }
        finally
        {
            Directory.Delete(root, recursive: true);
        }
    }

    /// <summary>Each target resolves its logical project area without treating filenames as categories.</summary>
    [Fact]
    public void AnimationSelectionDoesNotIncludeCoreProjects()
    {
        string root = Path.Combine(Path.GetTempPath(), "Animation catalog " + Guid.NewGuid().ToString("N"));
        try
        {
            AddProject(root, "Lumyte.Core");
            string directory = Path.Combine(root, "benchmarks", "Animation", "Lumyte.Animation.Benchmark");
            Directory.CreateDirectory(directory);
            string project = Path.Combine(directory, "Lumyte.Animation.Benchmark.csproj");
            File.WriteAllText(project, "<Project />");
            Assert.Equal(new[] { project }, BenchmarkCatalog.SelectProjects(root, "*", "Animation"));
            Assert.Single(BenchmarkCatalog.SelectProjects(root, "*", "Core"));
            Assert.Throws<ArgumentException>(() => BenchmarkCatalog.SelectProjects(root, "*", "../Core"));
        }
        finally
        {
            Directory.Delete(root, recursive: true);
        }
    }

    /// <summary>Map workloads remain in supported Graphics executable families, not an unsupported Maps area.</summary>
    [Fact]
    public void GraphicsMapFamiliesSelectCpuAndIntegratedExecutablesSeparately()
    {
        string root = Path.Combine(Path.GetTempPath(), "maps catalog " + Guid.NewGuid().ToString("N"));
        try
        {
            foreach (string name in new[] { "Lumyte.Graphics.Benchmark", "Lumyte.Graphics.Drawing2D.Benchmark" })
            {
                string directory = Path.Combine(root, "benchmarks", "Graphics", name);
                Directory.CreateDirectory(directory);
                File.WriteAllText(Path.Combine(directory, name + ".csproj"), "<Project />");
            }

            Assert.EndsWith("Lumyte.Graphics.Drawing2D.Benchmark.csproj", Assert.Single(BenchmarkCatalog.SelectProjects(root, "*", "Graphics", false)), StringComparison.Ordinal);
            Assert.EndsWith("Lumyte.Graphics.Benchmark.csproj", Assert.Single(BenchmarkCatalog.SelectProjects(root, "*", "Graphics", true)), StringComparison.Ordinal);
            Assert.Throws<ArgumentException>(() => BenchmarkCatalog.SelectProjects(root, "*", "Maps"));
        }
        finally
        {
            Directory.Delete(root, recursive: true);
        }
    }

    /// <summary>Known modes are explicit rather than implicit fallback settings.</summary>
    /// <param name="mode">The requested mode.</param>
    [Theory]
    [InlineData("screen")]
    [InlineData("compare")]
    [InlineData("diagnose")]
    public void ModesAreExplicit(string mode) => Assert.Equal(mode, BenchmarkCatalog.NormalizeMode(mode));

    /// <summary>Unknown, removed and missing modes cannot silently become a timing run.</summary>
    /// <param name="mode">The invalid mode.</param>
    [Theory]
    [InlineData("screening-typo")]
    [InlineData("verify")]
    [InlineData("")]
    public void UnknownModeIsRejected(string mode) => Assert.Throws<ArgumentException>(() => BenchmarkCatalog.NormalizeMode(mode));

    /// <summary>Paths and filters remain distinct process arguments.</summary>
    [Fact]
    public void ArgumentsPreserveUnicodePathsAndFamilyFilters()
    {
        string binary = "target with spaces/日本語.dll";
        string output = "output 日本語";
        Assert.Equal([binary, "--catalog"], BenchmarkCatalog.Arguments(binary, null, "*", null, output, true));
        Assert.Throws<ArgumentException>(() => BenchmarkCatalog.Arguments(binary, "verify", "*", null, output, false));
        Assert.Throws<ArgumentNullException>(() => BenchmarkCatalog.Arguments(binary, null, "*", null, output, false));
        Assert.Equal(
            [binary, "--mode", "screen", "--filter", "*Updated*", "--artifacts", output, "--anyCategories", "Screening"],
            BenchmarkCatalog.Arguments(binary, "screen", "*Updated*", "Screening", output, false));
        Assert.Throws<ArgumentException>(() => BenchmarkCatalog.Arguments(binary, "compare", string.Empty, null, output, false));
    }

    /// <summary>Compiled categories select cases across unrelated project, file and type names.</summary>
    [Fact]
    public void MetadataSelectsAcrossProjectsWithoutNameInference()
    {
        JsonObject first = BenchmarkCatalog.ParseCatalog("""
            {"SchemaVersion":1,"Assembly":{"Name":"Vector.Benchmark","Location":"/shapes/Fixtures.dll"},
             "Modes":["screen","compare","diagnose"],"Cases":[
              {"Type":"Unrelated.Subject","Method":"Run","Categories":["Core","shared"],"Modes":["screen"]},
              {"Type":"shared.NamedClass","Method":"Other","Categories":["Other"],"Modes":["screen"]}]}
            """);
        JsonObject second = BenchmarkCatalog.ParseCatalog("""
            {"SchemaVersion":1,"Assembly":{"Name":"CompletelyDifferent.Benchmark","Location":"/elsewhere/Inputs.dll"},
             "Modes":["screen","compare","diagnose"],"Cases":[
              {"Type":"Another.Namespace.Fixture","Method":"Work","Categories":["shared"],"Modes":["screen","diagnose"]}]}
            """);
        JsonArray[] selections = [BenchmarkCatalog.SelectCases(first, "screen", "shared"), BenchmarkCatalog.SelectCases(second, "screen", "shared")];
        Assert.All(selections, cases => Assert.Single(cases));
        BenchmarkCatalog.RequireSelectedCases(selections, "shared", "screen");
        BenchmarkCatalog.RequireSelectedCases([new JsonArray(), selections[1]], "shared", "screen");
        Assert.Equal("Unrelated.Subject", selections[0][0]!["Type"]!.GetValue<string>());
        Assert.Equal(2, first["Cases"]!.AsArray().Count);
        Assert.Empty(BenchmarkCatalog.SelectCases(first, "screen", "Vector"));
        Assert.Empty(BenchmarkCatalog.SelectCases(first, "screen", "Shared"));
        Assert.Empty(BenchmarkCatalog.SelectCases(first, "screen", "Core,shared"));
        Assert.Throws<ArgumentException>(() => BenchmarkCatalog.RequireSelectedCases(
            [BenchmarkCatalog.SelectCases(first, "screen", "missing"), BenchmarkCatalog.SelectCases(second, "screen", "missing")], "missing", "screen"));
    }

    /// <summary>Case modes, not category spelling, determine measurement eligibility.</summary>
    [Fact]
    public void DiagnosticCasesRequireEligibleMode()
    {
        JsonObject catalog = BenchmarkCatalog.ParseCatalog("""
            {"SchemaVersion":1,"Modes":["screen","compare","diagnose"],"Cases":[
              {"Type":"RegularLookingType","Categories":["diagnostic-only","subject"],"Modes":["diagnose"]}]}
            """);
        Assert.Empty(BenchmarkCatalog.SelectCases(catalog, "screen", "subject"));
        Assert.Empty(BenchmarkCatalog.SelectCases(catalog, "compare", "subject"));
        Assert.Single(BenchmarkCatalog.SelectCases(catalog, null, "subject"));
        Assert.Single(BenchmarkCatalog.SelectCases(catalog, "diagnose", "subject"));
        Assert.Throws<ArgumentException>(() => BenchmarkCatalog.RequireSelectedCases(
            [BenchmarkCatalog.SelectCases(catalog, "screen", "subject")], "subject", "screen"));
    }

    /// <summary>Malformed compiled metadata cannot silently become an empty selection.</summary>
    /// <param name="json">An invalid catalog.</param>
    [Theory]
    [InlineData("[]")]
    [InlineData("{}")]
    [InlineData("{\"SchemaVersion\":1,\"Cases\":[]}")]
    [InlineData("{\"SchemaVersion\":1,\"Modes\":[],\"Cases\":[]}")]
    [InlineData("{\"SchemaVersion\":1,\"Modes\":[\"screen\"],\"Cases\":{}}")]
    [InlineData("{\"SchemaVersion\":1,\"Modes\":\"screen\",\"Cases\":[]}")]
    [InlineData("{\"SchemaVersion\":1,\"Modes\":[\"unknown\"],\"Cases\":[]}")]
    [InlineData("{\"SchemaVersion\":1,\"Modes\":[\"screen\"],\"Cases\":[null]}")]
    [InlineData("{\"SchemaVersion\":1,\"Modes\":[\"screen\"],\"Cases\":[{\"Modes\":[\"screen\"]}]}")]
    [InlineData("{\"SchemaVersion\":1,\"Modes\":[\"screen\"],\"Cases\":[{\"Categories\":[12],\"Modes\":[\"screen\"]}]}")]
    [InlineData("{\"SchemaVersion\":1,\"Modes\":[\"screen\"],\"Cases\":[{\"Categories\":[],\"Modes\":[\"diagnose\"]}]}")]
    public void RejectsMalformedMetadata(string json) => Assert.Throws<ArgumentException>(() => BenchmarkCatalog.ParseCatalog(json));

    /// <summary>Listing includes cases with no measurement purpose without inventing a replacement mode.</summary>
    [Fact]
    public void UntaggedCasesRemainListableWithoutExecution()
    {
        JsonObject catalog = BenchmarkCatalog.ParseCatalog("""
            {"SchemaVersion":1,"Modes":["screen","compare","diagnose"],"Cases":[
              {"Type":"NoPurpose","Categories":["subject"],"Modes":[]}]}
            """);
        Assert.Single(BenchmarkCatalog.SelectCases(catalog, null, "subject"));
        Assert.Empty(BenchmarkCatalog.SelectCases(catalog, "screen", "subject"));
    }

    /// <summary>CPU defaults cannot accidentally select a hardware-integrated executable.</summary>
    [Fact]
    public void GraphicsEntryPointsSelectDisjointProjects()
    {
        string root = Path.Combine(Path.GetTempPath(), "Graphics catalog " + Guid.NewGuid().ToString("N"));
        try
        {
            foreach (string name in new[] { "Lumyte.Graphics", "Lumyte.Graphics.Drawing2D" })
            {
                string directory = Path.Combine(root, "benchmarks", "Graphics", name + ".Benchmark");
                Directory.CreateDirectory(directory);
                File.WriteAllText(Path.Combine(directory, name + ".Benchmark.csproj"), "<Project />");
            }

            string[] cpu = BenchmarkCatalog.SelectProjects(root, "*", "Graphics", integratedGraphics: false);
            string[] gpu = BenchmarkCatalog.SelectProjects(root, "*", "Graphics", integratedGraphics: true);
            Assert.Single(cpu);
            Assert.Single(gpu);
            Assert.EndsWith("Lumyte.Graphics.Drawing2D.Benchmark.csproj", cpu[0], StringComparison.Ordinal);
            Assert.EndsWith("Lumyte.Graphics.Benchmark.csproj", gpu[0], StringComparison.Ordinal);
            Assert.Throws<ArgumentException>(() => BenchmarkCatalog.SelectProjects(root, "Lumyte.Graphics", "Graphics", integratedGraphics: false));
            Assert.Throws<ArgumentException>(() => BenchmarkCatalog.SelectProjects(root, "Lumyte.Graphics.Drawing2D", "Graphics", integratedGraphics: true));
        }
        finally
        {
            Directory.Delete(root, recursive: true);
        }
    }

    /// <summary>CPU UI selection cannot initialize a Desktop or Browser hardware executable.</summary>
    [Fact]
    public void UiEntryPointsSelectDisjointProjects()
    {
        string root = Path.Combine(Path.GetTempPath(), "UI catalog " + Guid.NewGuid().ToString("N"));
        try
        {
            foreach (string name in new[] { "Lumyte.UI", "Lumyte.UI.Application", "Lumyte.UI.Application.Desktop", "Lumyte.UI.Application.Browser" })
            {
                string directory = Path.Combine(root, "benchmarks", "UI", name + ".Benchmark");
                Directory.CreateDirectory(directory);
                File.WriteAllText(Path.Combine(directory, name + ".Benchmark.csproj"), "<Project />");
            }

            string[] cpu = BenchmarkCatalog.SelectProjects(root, "*", "UI", integratedUI: false);
            string[] hardware = BenchmarkCatalog.SelectProjects(root, "*", "UI", integratedUI: true);
            Assert.Equal(2, cpu.Length);
            Assert.Equal(2, hardware.Length);
            Assert.Empty(cpu.Intersect(hardware));
            Assert.Throws<ArgumentException>(() => BenchmarkCatalog.SelectProjects(root, "Lumyte.UI.Application.Desktop", "UI", integratedUI: false));
            Assert.Throws<ArgumentException>(() => BenchmarkCatalog.SelectProjects(root, "Lumyte.UI", "UI", integratedUI: true));
        }
        finally
        {
            Directory.Delete(root, recursive: true);
        }
    }

    /// <summary>Custom native backend assets copied at the output root remain fingerprinted.</summary>
    /// <param name="filename">The platform-specific native payload name.</param>
    [Theory]
    [InlineData("liblumyte_wgpu_native.so")]
    [InlineData("liblumyte_wgpu_native.dylib")]
    public void RootNativeBackendChangesOutputIdentity(string filename)
    {
        string root = Path.Combine(Path.GetTempPath(), "Native output " + Guid.NewGuid().ToString("N"));
        Directory.CreateDirectory(root);
        try
        {
            string file = Path.Combine(root, filename);
            File.WriteAllText(file, "original native");
            string first = BenchmarkCatalog.OutputHash(root);
            File.WriteAllText(file, "changed native");
            Assert.NotEqual(first, BenchmarkCatalog.OutputHash(root));
        }
        finally
        {
            Directory.Delete(root, recursive: true);
        }
    }

    /// <summary>External WASM and browser distributions are part of hardware executable provenance.</summary>
    [Fact]
    public void ExternalBrowserPayloadChangesOutputIdentity()
    {
        string root = Path.Combine(Path.GetTempPath(), "Browser payload " + Guid.NewGuid().ToString("N"));
        try
        {
            string output = Path.Combine(root, "output");
            string wasm = Path.Combine(root, "wwwroot");
            string chrome = Path.Combine(root, "chrome");
            Directory.CreateDirectory(output);
            Directory.CreateDirectory(wasm);
            Directory.CreateDirectory(chrome);
            File.WriteAllText(Path.Combine(output, "Benchmark.dll"), "unchanged entry");
            string payload = Path.Combine(wasm, "application.wasm");
            string dependency = Path.Combine(chrome, "libEGL.so");
            File.WriteAllText(payload, "original wasm");
            File.WriteAllText(dependency, "original native library");
            string managed = BenchmarkCatalog.OutputHash(output);
            string first = BenchmarkCatalog.OutputHash(output, [wasm, chrome]);
            File.WriteAllText(payload, "changed wasm");
            string second = BenchmarkCatalog.OutputHash(output, [wasm, chrome]);
            Assert.NotEqual(first, second);
            File.WriteAllText(dependency, "changed native library");
            Assert.NotEqual(second, BenchmarkCatalog.OutputHash(output, [wasm, chrome]));
            Assert.Equal(managed, BenchmarkCatalog.OutputHash(output));
        }
        finally
        {
            Directory.Delete(root, recursive: true);
        }
    }

    private static void AddProject(string root, string name)
    {
        string directory = Path.Combine(root, "benchmarks", "Core", name + ".Benchmark");
        Directory.CreateDirectory(directory);
        File.WriteAllText(Path.Combine(directory, name + ".Benchmark.csproj"), "<Project />");
    }
}
