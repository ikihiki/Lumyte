using Xunit;

namespace Lumyte.Graphics.Direct3D12.Tests;

/// <summary>Isolates the process-wide opt-in diagnostic from other native tests.</summary>
[CollectionDefinition("D3D12 GPU timing", DisableParallelization = true)]
public sealed class GpuTimingCollection
{
}
