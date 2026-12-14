using Xunit;

namespace Lumyte.Virtualization.Tests;

/// <summary>Checks the common list and grid selection, paging and range contracts.</summary>
public sealed class VirtualLayoutTests
{
    /// <summary>Both axes select the same indices and respect the cross-axis boundary.</summary>
    /// <param name="axis">The list axis.</param>
    [Theory]
    [InlineData(VirtualAxis.Horizontal)]
    [InlineData(VirtualAxis.Vertical)]
    public void ListPagesRespectHalfOpenBounds(VirtualAxis axis)
    {
        var list = new VirtualListLayout<int>(100, 12.5, 60, i => 1000 + i, axis, i => 10 + i);
        VirtualBounds visible = axis == VirtualAxis.Vertical ? new(0, 12.5, 60, 25) : new(12.5, 0, 25, 60);
        VirtualBounds offAxis = axis == VirtualAxis.Vertical ? visible with { X = 60 } : visible with { Y = 60 };
        VirtualQueryPage<int> first = list.Query(visible, 1, null);
        Assert.Equal(1001, Assert.Single(first.Items).Key);
        Assert.NotNull(first.Continuation);
        VirtualQueryPage<int> second = list.Query(visible, 4, first.Continuation);
        VirtualItem<int> item = Assert.Single(second.Items);
        Assert.Equal(1002, item.Key);
        Assert.Equal(12, item.Revision);
        Assert.Equal(2, item.Order);
        Assert.Equal(axis == VirtualAxis.Vertical ? (0L, 2L) : (2L, 0L), list.GetAddress(item));
        Assert.Equal(axis == VirtualAxis.Vertical ? new(0, 25, 60, 12.5) : new VirtualBounds(25, 0, 12.5, 60), item.Bounds);
        Assert.Null(second.Continuation);
        Assert.Empty(list.Query(offAxis, 4, null).Items);
        list.Invalidate();
        Assert.Throws<ArgumentException>(() => list.Query(visible, 4, first.Continuation));
    }

    /// <summary>Even a huge world only looks up the page requested, preserving global order between rows.</summary>
    [Fact]
    public void GridVisitsOnlyRequestedCells()
    {
        int lookups = 0;
        const int Size = 1 << 24;
        var layout = new VirtualGridLayout<(int X, int Y)>(Size, Size, 2, 3, (x, y) =>
        {
            lookups++;
            return (x, y);
        });
        var visible = new VirtualBounds(3, 3000000, 5, 6);
        VirtualQueryPage<(int X, int Y)> page = layout.Query(visible, 4, null);
        Assert.Equal(4, lookups);
        Assert.Equal([(1, 1000000), (2, 1000000), (3, 1000000), (1, 1000001)], page.Items.Select(item => item.Key));
        Assert.Equal((1000001L * Size) + 1, page.Items[^1].Order);
        Assert.Equal((1L, 1000001L), layout.GetAddress(page.Items[^1]));
        Assert.NotNull(page.Continuation);
        VirtualQueryPage<(int X, int Y)> last = layout.Query(visible, 4, page.Continuation);
        Assert.Equal([(2, 1000001), (3, 1000001)], last.Items.Select(item => item.Key));
        Assert.Equal(6, lookups);
        Assert.Null(last.Continuation);
    }

    /// <summary>Pages never cross generations, layouts or viewport queries.</summary>
    [Fact]
    public void GridRevisionsInvalidateCursors()
    {
        long revision = 1;
        var grid = new VirtualGridLayout<int>(4, 4, 1, 1, (x, y) => x + (4 * y), (_, y) => y + revision);
        var other = new VirtualGridLayout<int>(4, 4, 1, 1, (x, y) => x + (4 * y));
        var bounds = new VirtualBounds(-3, 3, 8, 10);
        VirtualQueryPage<int> page = grid.Query(bounds, 1, null);
        Assert.Equal(4, Assert.Single(page.Items).Revision);
        Assert.Throws<ArgumentException>(() => other.Query(bounds, 1, page.Continuation));
        Assert.Throws<ArgumentException>(() => grid.Query(bounds with { X = 1 }, 1, page.Continuation));
        revision++;
        grid.Invalidate();
        Assert.Throws<ArgumentException>(() => grid.Query(bounds, 1, page.Continuation));
        Assert.Equal(5, Assert.Single(grid.Query(bounds, 1, null).Items).Revision);
    }

    /// <summary>Overscan is measured in whole items and clamped before indexing.</summary>
    [Fact]
    public void SharedItemRangesClampAtBothEnds()
    {
        Assert.Equal((0, 0), VirtualIndexRange.Calculate(100, 10, 10, 0, 3));
        Assert.Equal((0, 3), VirtualIndexRange.Calculate(100, 10, -10, 20, 2));
        Assert.Equal((0, 4), VirtualIndexRange.Calculate(100, 10, 0.5, 10, 2));
        Assert.Equal((97, 100), VirtualIndexRange.Calculate(100, 10, 990, 30, 2));
        Assert.Equal((0, int.MaxValue), VirtualIndexRange.Calculate(int.MaxValue, 1, 3, 2, int.MaxValue));
        Assert.Throws<ArgumentOutOfRangeException>(() => VirtualIndexRange.Calculate(1, double.NaN, 0, 1));
        Assert.Throws<ArgumentOutOfRangeException>(() => VirtualIndexRange.Calculate(1, 1, 0, 1, -1));
    }

    /// <summary>Margins use the visible rectangle as their common reference and support one axis.</summary>
    [Fact]
    public void ScrollMarginsAreIndependentAndNested()
    {
        var visible = new VirtualBounds(10, 20, 30, 40);
        VirtualView grid = new VirtualScrollRanges(1, 2, 3, 4).CreateView(visible);
        Assert.Equal(new(9, 18, 32, 44), grid.Preload);
        Assert.Equal(new(7, 16, 36, 48), grid.Retention);
        Assert.Equal(new(10, 17, 30, 46), VirtualScrollRanges.ForList(1, 3).CreateView(visible).Retention);
        Assert.Equal(new(9, 20, 32, 40), VirtualScrollRanges.ForList(1, 3, VirtualAxis.Horizontal).CreateView(visible).Preload);
        VirtualBounds empty = visible with { Width = 0 };
        Assert.Equal(new(empty, empty, empty), new VirtualScrollRanges(2, 3, 4, 5).CreateView(empty));
        Assert.Throws<ArgumentException>(() => new VirtualScrollRanges(2, 0, 1, 0).CreateView(visible));
        Assert.Throws<ArgumentException>(() => new VirtualScrollRanges(0, 0, 1, double.NaN).CreateView(visible));
    }
}
