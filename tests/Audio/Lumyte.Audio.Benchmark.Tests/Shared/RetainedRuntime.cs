using Lumyte.Audio.Execution.Benchmark;
using Lumyte.Execution;
using Xunit;

namespace Lumyte.Audio.Benchmark.Tests;

/// <summary>Checks retained runtime ownership with a caller-selected backend.</summary>
public sealed partial class BackendAndExecutionTests
{
    private static void VerifyRetainedRuntime(ExecutionWorkload fixture, OwnerPlacement placement)
    {
        fixture.Placement = placement;
        fixture.Voices = 8;
        int caller = Environment.CurrentManagedThreadId;
        fixture.Setup();
        CountingAudioDevice? counter = fixture.CounterDevice;
        try
        {
            Assert.Equal(placement == OwnerPlacement.Host, fixture.OwnerThreadId == caller);
            for (int wave = 0; wave < 3; wave++)
            {
                int before = counter?.Controls ?? 0;
                Assert.Equal(8, fixture.IndividualControls());
                Assert.Equal(8, fixture.BatchedControls());
                Assert.Equal(501, fixture.ResourceLifecycle());
                if (counter is not null)
                {
                    Assert.Equal(98, counter.Controls - before);
                    Assert.Equal(1, counter.LiveClips);
                    Assert.Equal(8, counter.LiveVoices);
                }
            }
        }
        finally
        {
            fixture.Cleanup();
        }

        if (counter is not null)
        {
            Assert.True(counter.IsDisposed);
            Assert.Equal(0, counter.LiveClips);
            Assert.Equal(0, counter.LiveVoices);
        }
    }
}
