using System.Xml.Linq;
using Xunit;

namespace Lumyte.Build.Tests;

/// <summary>Checks that prepared legacy adapters skip producers but never validation or package projection.</summary>
public sealed class LegacyNativeTargetsTests
{
    /// <summary>Browser linking and all pinned Wasm features remain in the consumer declaration.</summary>
    [Fact]
    public void BrowserConsumerKeepsNativeFileAndFeatureContract()
    {
        var document = XDocument.Load(Path.Combine(FindRoot(), "native/lumyte_text_parley/Browser.Build.targets"));
        Assert.Single(document.Descendants("LumyteNativeOutput"), output => (string?)output.Attribute("Usage") == "Link");
        Assert.Equal(5, document.Descendants("WasmOptConfigurationFlags").Count());
        Assert.Contains(document.Descendants("LumyteCargoBuild"), build => build.Element("BuildStd")?.Value == "std;panic_abort");
    }

    /// <summary>Cache preparation must not bypass provenance or the six-RID package requirement.</summary>
    [Fact]
    public void WgpuValidationIsNeverGuardedByProducerPreparedMarker()
    {
        var document = XDocument.Load(Path.Combine(FindRoot(), "src/Graphics/Lumyte.Graphics.Wgpu/Native.Build.targets"));
        XElement validation = Assert.Single(document.Descendants("Target"), e => (string?)e.Attribute("Name") == "ValidateLumyteWgpuNative");
        Assert.Contains(validation.Descendants("Exec"), e => ((string?)e.Attribute("Command"))?.Contains("--verify", StringComparison.Ordinal) == true);
        Assert.DoesNotContain("AdapterPrepared", validation.ToString(), StringComparison.Ordinal);
        Assert.Equal(6, document.Descendants("_LumyteWgpuPackageBinary").Count());
    }

    private static string FindRoot()
    {
        string? path = AppContext.BaseDirectory;
        while (path is not null)
        {
            if (File.Exists(Path.Combine(path, "native/lumyte_text_parley/Native.Build.targets")))
            {
                return path;
            }
            path = Path.GetDirectoryName(path);
        }
        throw new DirectoryNotFoundException("Repository native target fixtures are unavailable.");
    }
}
