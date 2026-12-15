using Xunit;

namespace Lumyte.Core.Benchmark.Tests;

/// <summary>Checks independent execution and composition benchmark consumers.</summary>
public sealed partial class ExecutionCompositionTests
{
    /// <summary>Runs deterministic runtime and compile-time oracles.</summary>
    [Trait("Execution", "Integration")]
    [Fact]
    public void VerifyConsumers()
    {
        Execution.Benchmark.BenchmarkChecks.Verify();
        Composition.Benchmark.BenchmarkChecks.Verify();
        Execution.Generators.Benchmark.BenchmarkChecks.Verify();
        Composition.Generators.Benchmark.BenchmarkChecks.Verify();
    }

    /// <summary>Both producers must run independently of the caller's serial task scheduler.</summary>
    /// <returns>The producer completion assertion.</returns>
    [Trait("Execution", "Integration")]
    [Fact]
    public async Task DedicatedProducersDrainAllCommandsOnSerialSchedulerAsync()
    {
        var scheduler = new ConcurrentExclusiveSchedulerPair(TaskScheduler.Default, maxConcurrencyLevel: 1);
        try
        {
            var benchmark = new Execution.Benchmark.Runtime.LifecycleBenchmarks();
            Task<int> result = Task.Factory.StartNew(benchmark.DedicatedProducers, CancellationToken.None, TaskCreationOptions.None, scheduler.ExclusiveScheduler);
            Assert.Equal(240, await result);
        }
        finally
        {
            scheduler.Complete();
            await scheduler.Completion;
        }
    }
}
