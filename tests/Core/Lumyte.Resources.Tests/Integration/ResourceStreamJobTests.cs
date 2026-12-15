using Lumyte.Execution;
using Xunit;

namespace Lumyte.Resources.Tests;

/// <summary>Verifies that streaming uses the configured CPU jobs and cooperative host.</summary>
public sealed partial class ResourceStreamJobTests
{
    /// <summary>Multiple streaming decoders share the configured ThreadPool CPU concurrency limit.</summary>
    [Trait("Execution", "Integration")]
    [Fact]
    public void ThreadPoolDecodersShareCpuConcurrencyLimit()
    {
        using Host host = new(mode: CpuExecutionMode.ThreadPool, state: new State { DecodeMilliseconds = 3 });
        using ResourceReference<Factory> reference = host.Complete(host.Manager.RetainAsync(_key).AsTask());
        Task<ResourceStreamSession<int>>[] opening = [host.OpenAsync(), host.OpenAsync(), host.OpenAsync()];
        ResourceStreamSession<int>[] sessions = host.Complete(Task.WhenAll(opening));
        foreach (ResourceStreamSession<int> session in sessions)
        {
            host.Track(session);
        }

        int[][] values = [new int[4], new int[4], new int[4]];
        for (int iteration = 0; iteration < 12; iteration++)
        {
            var reads = new Task<int>[sessions.Length];
            for (int index = 0; index < sessions.Length; index++)
            {
                reads[index] = sessions[index].ReadAsync(values[index]).AsTask();
            }

            Assert.All(host.Complete(Task.WhenAll(reads)), count => Assert.Equal(4, count));
        }

        Assert.Equal(1, host.State.MaximumDecoders);
        Assert.All(host.State.Calls, call => Assert.NotNull(call.Context));
    }
}
