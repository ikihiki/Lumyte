using Xunit;

namespace Lumyte.Maps.Session.Tests;

/// <summary>Checks optional GPU region timing against real command completion.</summary>
public sealed partial class SceneRasterizationGpuTests
{
    /// <summary>Whole-buffer and region timing are nonnegative, partition the same interval and publish once.</summary>
    /// <returns>The completed timestamp assertions.</returns>
    [Trait("GpuBackend", "Direct3D12")]
    [MapGpuFact(requiresDirect3D12: true)]
    [Trait("Execution", "Gpu")]
    public async Task GpuTimingRegionsPartitionCompletedCommandsAsync()
    {
        await CheckGpuTimingAsync(false);
        await CheckGpuTimingAsync(true);
        await CheckGpuTimingAsync(true, true);
    }
}
