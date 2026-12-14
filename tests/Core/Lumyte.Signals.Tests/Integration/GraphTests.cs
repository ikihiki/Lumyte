using Xunit;

namespace Lumyte.Signals.Tests;

/// <summary>Checks independent graph evaluation and observer lifetime without a host or pump.</summary>
public sealed partial class GraphTests
{
    /// <summary>Checks sequential use can move threads without a creator-thread restriction.</summary>
    /// <returns>The verification.</returns>
    [Trait("Execution", "Integration")]
    [Fact]
    public async Task ValuesCanMoveBetweenThreadsWhenOperationsAreSequentialAsync()
    {
        var value = Signal.Create(1);
        Computed<int> doubled = Signal.Computed(() => value.Value * 2);
        Assert.Equal(2, doubled.Value);
        await Task.Run(() => value.Value = 4);
        Assert.Equal(8, doubled.Value);
    }
}
