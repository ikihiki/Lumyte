using System.Xml.Linq;
using Xunit;

namespace Lumyte.Build.Tests;

/// <summary>Checks that prepared legacy adapters skip producers but never validation or package projection.</summary>
public sealed class LegacyNativeTargetsTests
{
    /// <summary>Each legacy producer requires its own prepared marker as well as a plan/skip request.</summary>
    [Theory]
    [InlineData("ParleyNative", "parley")]
    [InlineData("ParleyBrowser", "parley_wasm")]
    [InlineData("UsvgNative", "usvg")]
    [InlineData("WgpuNative", "wgpu")]
    [InlineData("Direct3D12Native", "direct3d12")]
    [InlineData("CefSupervisor", "cef_supervisor")]
    public void SkipRequiresMatchingPreparedProducer(string target, string backend)
    {
        var document = XDocument.Load(Path.Combine(FindRoot(), "build", "Targets", target + ".targets"));
        XElement exec = Assert.Single(document.Descendants("Exec"), e => ((string?)e.Attribute("Command"))?.Contains("--target Native", StringComparison.Ordinal) == true);
        string condition = (string?)exec.Attribute("Condition") ?? "";
        Assert.Contains("LumyteNativeAdapterPrepared_" + backend, condition, StringComparison.Ordinal);
        Assert.Contains("LumytePlanExecution", condition, StringComparison.Ordinal);
        Assert.Contains("LumyteNativeSkip", condition, StringComparison.Ordinal);
        Assert.Contains("and", condition, StringComparison.Ordinal);
    }

    /// <summary>Browser linking and all pinned Wasm features remain in the consumer declaration.</summary>
    [Fact]
    public void BrowserConsumerKeepsNativeFileAndFeatureContract()
    {
        var document = XDocument.Load(Path.Combine(FindRoot(), "build/Targets/ParleyBrowser.targets"));
        Assert.Single(document.Descendants("NativeFileReference"));
        Assert.Equal(5, document.Descendants("WasmOptConfigurationFlags").Count());
        Assert.Contains(document.Descendants("Error"), e => ((string?)e.Attribute("Condition"))?.Contains("_IsToolchainMissing", StringComparison.Ordinal) == true);
    }

    /// <summary>Cache preparation must not bypass provenance or the six-RID package requirement.</summary>
    [Fact]
    public void WgpuValidationIsNeverGuardedByProducerPreparedMarker()
    {
        var document = XDocument.Load(Path.Combine(FindRoot(), "build/Targets/WgpuNative.targets"));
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
            if (File.Exists(Path.Combine(path, "build/Targets/ParleyNative.targets")))
            {
                return path;
            }
            path = Path.GetDirectoryName(path);
        }
        throw new DirectoryNotFoundException("Repository native target fixtures are unavailable.");
    }
}
