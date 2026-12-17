using Lumyte.Graphics.Text;
using Xunit;

namespace Lumyte.Maps.Session.Tests;

/// <summary>Checks instance batching against the original ordered scalar packet draws.</summary>
public sealed partial class SceneRasterizationGpuTests
{
    /// <summary>Multiple atlas pages, translucent halos, clips and fractional placement preserve exact pixels.</summary>
    /// <returns>The device readback and reduced draw-count assertions.</returns>
    [Trait("GpuBackend", "Direct3D12")]
    [MapGpuFact(requiresDirect3D12: true)]
    [Trait("Execution", "Gpu")]
    public async Task InstancedPacketsMatchScalarDrawsAsync()
    {
        await ComparePacketQualityAsync(TextRenderingQuality2D.High, 2);
        await ComparePacketQualityAsync(TextRenderingQuality2D.Fast, 4);
    }
}
