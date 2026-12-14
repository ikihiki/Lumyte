using Xunit;

namespace Lumyte.Virtualization.Tests;

/// <summary>Checks absolute identity, ring movement and bounded ownership of prepared results.</summary>
public sealed class VirtualResultRingTests
{
    /// <summary>A signed coordinate wraps both ways and only the colliding cell is replaced.</summary>
    [Fact]
    public void TwoDimensionalMovementRetainsOverlappingCells()
    {
        using var ring = new VirtualResultRing<int, Result>(3, 2, 60);
        var first = new Result();
        var overlap = new Result();
        Assert.True(ring.TryStore(-1, -1, 1, first, 10));
        Assert.True(ring.TryStore(0, -1, 1, overlap, 10));
        Assert.False(ring.TryGet(2, -1, 1, out _));
        Assert.False(ring.TryGet(-1, 1, 1, out _));
        Assert.False(ring.TryGet(-1, -1, 2, out _));

        ring.SetVisibleRange(0, -1, 3, 2);
        var horizontal = new Result();
        Assert.True(ring.TryStore(2, -1, 1, horizontal, 10));
        Assert.Equal(1, first.Disposals);
        Assert.True(ring.TryGet(0, -1, 1, out Result? cached));
        Assert.Same(overlap, cached);

        ring.SetVisibleRange(0, 0, 3, 2);
        Assert.True(ring.TryStore(2, 1, 1, new(), 20));
        Assert.Equal(1, horizontal.Disposals);
        Assert.Equal(0, overlap.Disposals);
        Assert.Equal(2, ring.Count);
        Assert.Equal(30, ring.RetainedBytes);
        ring.SetVisibleRange(-1, -1, 3, 2);
        Assert.True(ring.TryGet(0, -1, 1, out cached));
        Assert.Same(overlap, cached);
    }

    /// <summary>Prefetch cannot overwrite a visible row, while its new revision can replace it.</summary>
    [Fact]
    public void VisibleRowRejectsAliasAndAcceptsNewRevision()
    {
        using var ring = new VirtualResultRing<(string Id, int Revision), Result>(1, 4, 12);
        ring.SetVisibleRange(0, -1, 1, 2);
        var old = new Result();
        using var rejected = new Result();
        Assert.True(ring.TryStore(0, -1, ("row", 1), old, 10));
        Assert.False(ring.TryStore(0, 3, ("next", 1), rejected, 1));
        Assert.Equal(0, rejected.Disposals);
        Assert.Equal(0, old.Disposals);
        var updated = new Result();
        Assert.True(ring.TryStore(0, -1, ("row", 2), updated, 12));
        Assert.Equal(1, old.Disposals);
        Assert.False(ring.Remove(0, -1, ("row", 1)));
        Assert.False(ring.Remove(0, 3, ("row", 2)));
        Assert.True(ring.Remove(0, -1, ("row", 2)));
        Assert.Equal(1, updated.Disposals);
        Assert.Equal(0, ring.Count);
        Assert.Equal(0, ring.RetainedBytes);
    }

    /// <summary>Byte pressure selects the oldest unprotected results, preserving recent hits and visible content.</summary>
    [Fact]
    public void BytePressureHonorsVisibilityAndRecency()
    {
        using var ring = new VirtualResultRing<int, Result>(5, 1, 40);
        ring.SetVisibleRange(0, 0, 1, 1);
        var items = new Result[] { new(), new(), new(), new(), new() };
        for (int x = 0; x < 4; x++)
        {
            Assert.True(ring.TryStore(x, 0, x, items[x], 10));
        }

        Assert.True(ring.TryGet(1, 0, 1, out _));
        Assert.True(ring.TryStore(4, 0, 4, items[4], 20));
        Assert.Equal(new[] { 0, 0, 1, 1, 0 }, items.Select(item => item.Disposals));
        Assert.Equal(3, ring.Count);
        Assert.Equal(40, ring.RetainedBytes);
        ring.Clear();
        Assert.All(items, item => Assert.Equal(1, item.Disposals));
        Assert.Equal(0, ring.RetainedBytes);
    }

    /// <summary>An inadmissible replacement leaves the previous slot and all potential victims intact.</summary>
    [Fact]
    public void RejectedReplacementDoesNotPartiallyEvict()
    {
        using var ring = new VirtualResultRing<int, Result>(3, 1, 100);
        var visible = new Result();
        var victim = new Result();
        var displaced = new Result();
        using var rejected = new Result();
        Assert.True(ring.TryStore(0, 0, 1, visible, 60));
        Assert.True(ring.TryStore(1, 0, 1, victim, 20));
        Assert.True(ring.TryStore(2, 0, 1, displaced, 20));
        ring.SetVisibleRange(0, 0, 1, 1);
        Assert.False(ring.TryStore(5, 0, 1, rejected, 41));
        Assert.False(ring.TryStore(5, 0, 1, rejected, long.MaxValue));
        Assert.Equal(0, visible.Disposals + victim.Disposals + displaced.Disposals + rejected.Disposals);
        Assert.Equal(100, ring.RetainedBytes);
        Assert.Equal(3, ring.Count);
        Assert.True(ring.TryGet(2, 0, 1, out Result? retained));
        Assert.Same(displaced, retained);
    }

    /// <summary>Coordinate and byte calculations preserve signed limits without overflowing.</summary>
    [Fact]
    public void ExtremeCoordinatesAndBudgetsRemainBounded()
    {
        using var ring = new VirtualResultRing<int, Result>(1, 2, long.MaxValue);
        ring.SetVisibleRange(0, long.MaxValue, 1, 2);
        var last = new Result();
        var first = new Result();
        Assert.True(ring.TryStore(0, long.MaxValue, 1, last, long.MaxValue - 1));
        Assert.True(ring.TryStore(0, long.MinValue, 1, first, 1));
        using var replacement = new Result();
        Assert.False(ring.TryStore(0, long.MinValue, 2, replacement, 2));
        Assert.True(ring.TryStore(0, long.MaxValue, 2, new(), long.MaxValue));
        Assert.Equal(1, first.Disposals);
        Assert.Equal(1, last.Disposals);
        Assert.Equal(long.MaxValue, ring.RetainedBytes);
    }

    /// <summary>Invalid parameters and duplicate ownership are rejected, and shutdown releases each result once.</summary>
    [Fact]
    public void LifecyclePreventsDoubleOwnershipAndUseAfterDisposal()
    {
        Assert.Throws<ArgumentOutOfRangeException>(() => new VirtualResultRing<int, Result>(int.MaxValue, 2, 10));
        Assert.Throws<ArgumentOutOfRangeException>(() => new VirtualResultRing<int, Result>(1, 1, 0));
        var ring = new VirtualResultRing<int, Result>(2, 1, 10);
        var item = new Result();
        Assert.Throws<ArgumentOutOfRangeException>(() => ring.SetVisibleRange(0, 0, -1, 1));
        Assert.Throws<ArgumentOutOfRangeException>(() => ring.TryStore(0, 0, 1, item, -1));
        Assert.True(ring.TryStore(0, 0, 1, item, 0));
        Assert.Throws<ArgumentException>(() => ring.TryStore(1, 0, 1, item, 0));
        ring.Dispose();
        ring.Dispose();
        Assert.Equal(1, item.Disposals);
        Assert.Throws<ObjectDisposedException>(() => ring.TryGet(0, 0, 1, out _));
    }

    private sealed class Result : IDisposable
    {
        internal int Disposals { get; private set; }

        public void Dispose() => Disposals++;
    }
}
