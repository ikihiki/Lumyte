using Xunit;
using static Lumyte.Animation.ComposeAnimation;

namespace Lumyte.Animation.Tests;

/// <summary>Checks shared source graphs reuse evaluations within each independent sample.</summary>
public sealed partial class AnimationSourceEvaluationTests
{
    /// <summary>Checks concurrent calls cannot observe cached values or dictionary mutations from one another.</summary>
    [Trait("Execution", "Integration")]
    [Fact]
    public void ParallelSamplesUseIndependentContexts()
    {
        var source = new CountingSource(time =>
        {
            Thread.SpinWait(100);
            return time.Ticks;
        });
        Definitions.Source<float> shared = Sampled<float>(source);
        IAnimationSource<float> graph = Blend(from: shared, to: shared, weight: Constant(0.5f), interpolator: AnimationInterpolators.Float).Build();

        System.Threading.Tasks.Parallel.For(0, 2048, i => Assert.Equal(i % 11, graph.Sample(Ticks(i % 11))));
        Assert.Equal(2048, source.Calls);
    }
}
