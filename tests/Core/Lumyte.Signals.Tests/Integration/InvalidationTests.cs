using Xunit;

namespace Lumyte.Signals.Tests;

/// <summary>Exercises invalidation paths after replacing traversal allocations with mutation stamps.</summary>
public sealed partial class InvalidationTests
{
    /// <summary>Checks mutation stamps remain distinct when writers move between threads.</summary>
    /// <returns>The asynchronous verification.</returns>
    [Trait("Execution", "Integration")]
    [Fact]
    public async Task DifferentThreadsKeepDistinctStampsAsync()
    {
        var source = Signal.Create(0);
        var seen = new List<int>();
        using SignalEffect effect = Signal.Effect(() => seen.Add(source.Value));
        await Task.Run(() => source.Value = 1);
        ulong first = effect.Revision;
        await Task.Run(() => source.Value = 2);
        Assert.True(effect.Revision > first);
        Assert.Equal([0, 1, 2], seen);
    }
}
