using Lumyte.Graphics.Abstractions;
using Xunit;

namespace Lumyte.Graphics.Tests;

/// <summary>Checks the common capability contract against actual backend devices.</summary>
public sealed partial class DeviceCapsTests
{
    /// <summary>Checks a native wgpu device through the common interface.</summary>
    [Trait("Execution", "Gpu")]
    [Trait("GpuContract", "Common")]
    [GpuFact]
    public void ContractReportsStableCapabilities()
    {
        using IDisposable deviceOwner = GpuContractDevice.Create(out IGraphicDevice device);
        AssertCapabilities(device);
    }
}
