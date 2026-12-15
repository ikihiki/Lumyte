using Xunit;

namespace Lumyte.Graphics.Direct3D12.Tests;

/// <summary>Checks timestamp readback only after completion without changing transfer results.</summary>
[Collection("D3D12 GPU timing")]
[Trait("Execution", "Integration")]
public sealed partial class GpuTimingTests
{
}
