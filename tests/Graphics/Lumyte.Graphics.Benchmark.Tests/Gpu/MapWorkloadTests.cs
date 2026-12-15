using Lumyte.Graphics.Benchmark.Integration;
using Xunit;

namespace Lumyte.Graphics.Benchmark.Tests;

/// <summary>Deterministic map source, recording and completion-safe GPU ownership tests.</summary>
public sealed partial class MapWorkloadTests
{
    /// <summary>Executes the deterministic map workload contract.</summary>
    /// <returns>A <see cref="Task"/> representing the asynchronous operation.</returns>
    [Trait("Execution", "Gpu")]
    [GpuIntegratedBenchmarkTests.IntegrationGpuFact]
    public async Task MapSlotsDrainAndPassIndependentOracleAsync()
    {
        foreach (bool retained in new[] { false, true })
        {
            foreach (bool moving in new[] { false, true })
            {
                foreach (int depth in new[] { 1, 3 })
                {
                    await using var workload = new MapFrameWorkload(retained, moving, depth);
                    for (int repeat = 0; repeat < 2; repeat++)
                    {
                        await workload.RunAsync();
                        Assert.Equal(6, workload.CompletedFrames);
                        Assert.Equal(5, workload.LastCompletedFrame);
                        Assert.Equal(depth, workload.PeakOutstanding);
                        await workload.VerifyLastFrameAsync();
                    }
                }
            }
        }
    }
}
