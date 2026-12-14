using Lumyte.Resources.Benchmark.Streaming;
using Xunit;

namespace Lumyte.Core.Benchmark.Tests;

/// <summary>Deterministic contracts for independent runtime workloads and category boundaries.</summary>
public partial class RuntimeWorkloadTests
{
    /// <summary>Every new stream cursor must restart, consume all elements and close before cleanup.</summary>
    /// <param name="length">The finite stream length.</param>
    /// <returns>The asynchronous verification.</returns>
    [Trait("Execution", "Integration")]
    [Theory]
    [InlineData(0)]
    [InlineData(4096)]
    [InlineData(65536)]
    public async Task IndependentStreamsRestartAndCompleteAsync(int length)
    {
        var benchmark = new ResourceStreamBenchmarks { Length = length };
        benchmark.Setup();
        try
        {
            for (int repeat = 0; repeat < 2; repeat++)
            {
                Assert.Equal((long)length * (length - 1) / 2, await benchmark.ReadAllAsync());
                Assert.Equal(length == 0 ? -1 : length / 2, await benchmark.SeekAndReadAsync());
                Assert.Equal((repeat + 1) * 2, benchmark.ReadersOpened);
                Assert.Equal(benchmark.ReadersOpened, benchmark.ReadersClosed);
            }
        }
        finally
        {
            benchmark.Cleanup();
        }
    }
}
