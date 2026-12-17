using Lumyte.Graphics.Abstractions;
using Lumyte.Graphics.Samples;
using Xunit;

namespace Lumyte.Graphics.Tests;

/// <summary>Checks texture allocation and views on actual devices using common APIs.</summary>
public sealed partial class TextureTests
{
    /// <summary>Checks the selected backend's formats, subresource ranges and resource ownership.</summary>
    [Trait("Execution", "Gpu")]
    [Trait("GpuContract", "Common")]
    [GpuFact]
    public void ContractTexturesRetainViewSources()
    {
        using IDisposable deviceOwner = GpuContractDevice.Create(out IGraphicDevice device);
        Assert.Contains("Texture checks passed", TextureExercise.Run(device));
    }
}
