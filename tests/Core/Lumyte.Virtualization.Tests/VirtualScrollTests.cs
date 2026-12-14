using Xunit;

namespace Lumyte.Virtualization.Tests;

/// <summary>Exercises per-item CPU commands, asynchronous rendering and result reuse.</summary>
public sealed class VirtualScrollTests
{
    /// <summary>One-use commands may retire before the rendered image is displaced.</summary>
    /// <returns>The image lifetime and command rebuild checks.</returns>
    [Fact]
    public async Task DiscardedCommandsRebuildOnlyAfterImageEvictionAsync()
    {
        var source = new Source();
        await using VirtualScroll<int, Asset, Asset> scroll = source.Create(columns: 1, rows: 1);
        scroll.Update(View(0, 0, 1, 1), [Request(0)]);
        Advance(scroll);
        scroll.DiscardCommands(0);
        Advance(scroll);
        Assert.Equal(1, Assert.Single(source.Commands).Disposals);
        Assert.True(scroll.TryGetResult(Request(0), out Asset? original));
        Assert.Equal(0, original.Disposals);
        scroll.Update(View(1, 0, 1, 1), [Request(1)]);
        Advance(scroll);
        Assert.Equal(1, original.Disposals);
        scroll.Update(View(0, 0, 1, 1), [Request(0)]);
        Advance(scroll);
        Assert.Equal([0, 1, 0], source.Commands.Select(command => command.Key));
        Assert.True(scroll.TryGetResult(Request(0), out Asset? restored));
        Assert.NotSame(original, restored);
    }

    /// <summary>Inspecting a preloaded item must not change which image is evicted next.</summary>
    /// <returns>The completed inspection.</returns>
    [Fact]
    public async Task InspectingResultStatePreservesEvictionOrderAsync()
    {
        var source = new Source();
        await using VirtualScroll<int, Asset, Asset> scroll = source.Create(columns: 1, rows: 5, bytes: 24);
        var layout = new VirtualListLayout<int>(100, 1, 1, i => i, VirtualAxis.Vertical);
        scroll.Update(VirtualScrollRanges.ForList(2, 2).CreateView(new(0, 10, 1, 1)), layout, layout.GetAddress);
        for (int step = 0; step < 16 && scroll.ResultCount < 3; step++)
        {
            await scroll.AdvanceAsync(TimeSpan.FromSeconds(1));
        }

        Assert.Equal(3, scroll.ResultCount);
        int oldest = source.Images[1].Key;
        int newer = source.Images[2].Key;
        Assert.Equal(VirtualItemState.Ready, scroll.GetState(oldest));
        for (int step = 0; step < 16 && scroll.OutstandingCount > 1; step++)
        {
            await scroll.AdvanceAsync(TimeSpan.FromSeconds(1));
        }

        Assert.Equal(VirtualItemState.BudgetLimited, scroll.GetState(oldest));
        Assert.Equal(VirtualItemState.Ready, scroll.GetState(newer));
    }

    /// <summary>The visible item leads both stages, then preloaded neighbors are ready when scrolled into view.</summary>
    /// <param name="axis">The list orientation.</param>
    /// <returns>Completion after owned images and commands are released.</returns>
    [Theory]
    [InlineData(VirtualAxis.Vertical)]
    [InlineData(VirtualAxis.Horizontal)]
    public async Task ListPreparesVisibleBeforeNeighborsAsync(VirtualAxis axis)
    {
        var source = new Source();
        await using VirtualScroll<int, Asset, Asset> scroll = source.Create(columns: axis == VirtualAxis.Horizontal ? 3 : 1, rows: axis == VirtualAxis.Vertical ? 3 : 1);
        var layout = new VirtualListLayout<int>(10000, 1, 1, i => i, axis);
        var ranges = VirtualScrollRanges.ForList(1, 2, axis);
        VirtualBounds first = axis == VirtualAxis.Vertical ? new(0, 10, 1, 1) : new(10, 0, 1, 1);
        scroll.Update(ranges.CreateView(first), layout, layout.GetAddress);
        Assert.Equal(10, Assert.Single(scroll.Visible).Item.Key);
        Assert.Equal(VirtualItemState.Pending, scroll.GetState(10));
        Assert.Null(scroll.GetState(8));
        Advance(scroll);
        Assert.Equal([10, 9, 11], source.Commands.Select(c => c.Key));
        Assert.Equal([10, 9, 11], source.Images.Select(c => c.Key));
        Assert.Equal(3, scroll.ResultCount);

        VirtualBounds next = axis == VirtualAxis.Vertical ? first with { Y = 11 } : first with { X = 11 };
        scroll.Update(ranges.CreateView(next), layout, layout.GetAddress);
        Assert.True(scroll.TryGetResult(Assert.Single(scroll.Visible), out Asset? image));
        Assert.Same(source.Images[2], image);
        Advance(scroll);
        Assert.Equal(4, scroll.Renders);
        Assert.Equal(4, scroll.CommandBuilds);
        Assert.Equal(1, source.Images[1].Disposals);
        Assert.Equal(0, image.Disposals);
    }

    /// <summary>Two-dimensional movement reuses all overlapping images and keeps the original cells for a return trip.</summary>
    /// <returns>Completion after cleanup.</returns>
    [Fact]
    public async Task GridReusesBothAxesEvenAfterCommandEvictionAsync()
    {
        var source = new Source();
        await using VirtualScroll<int, Asset, Asset> scroll = source.Create(cpu: 4);
        var layout = new VirtualGridLayout<int>(100, 100, 1, 1, (x, y) => x + (100 * y));
        VirtualView first = View(1, 1, 2, 2);
        scroll.Update(first, layout, layout.GetAddress);
        Advance(scroll);
        Assert.Equal(4, scroll.Renders);
        scroll.Update(View(2, 2, 2, 2), layout, layout.GetAddress);
        Advance(scroll);
        Assert.Equal(7, scroll.Renders);
        Assert.Equal(4, scroll.CommandBytes);
        Assert.Equal(3, source.Commands.Sum(c => c.Disposals));
        Assert.Equal(7, scroll.ResultCount);
        scroll.Update(first, layout, layout.GetAddress);
        Assert.All(scroll.Visible, item => Assert.True(scroll.TryGetResult(item, out _)));
        Advance(scroll);
        Assert.Equal(7, scroll.CommandBuilds);
        Assert.Equal(7, scroll.Renders);
    }

    /// <summary>Applications can feed individual arrivals, independently ordering preparation and painting.</summary>
    /// <returns>Completion after cleanup.</returns>
    [Fact]
    public async Task ExplicitArrivalsRespectPainterOrderAndIgnoreUnrequestedItemsAsync()
    {
        var source = new Source();
        await using VirtualScroll<int, Asset, Asset> scroll = source.Create();
        VirtualView view = View(0, 0, 2, 1);
        scroll.Update(view, [Request(1), Request(2)]);
        Advance(scroll);
        Assert.Equal(1, Assert.Single(scroll.Visible).Item.Key);
        Assert.Null(scroll.GetState(2));
        scroll.Update(view, [Request(1), Request(0)]);
        Assert.Equal([0, 1], scroll.Visible.Select(r => r.Item.Key));
        Assert.Equal(VirtualItemState.Pending, scroll.GetState(0));
        Assert.Equal(VirtualItemState.Ready, scroll.GetState(1));
        Advance(scroll);
        Assert.Equal([1, 0], source.Images.Select(image => image.Key));
        Assert.Throws<ArgumentException>(() => scroll.Update(view, [Request(1), Request(1)]));
        Assert.Throws<ArgumentException>(() => scroll.Update(view, [Request(0), Request(1) with { Column = 0 }]));
        Assert.All(scroll.Visible, item => Assert.True(scroll.TryGetResult(item, out _)));
    }

    /// <summary>Finishing an image frees space for the next visible item's commands.</summary>
    /// <returns>Completion after cleanup.</returns>
    [Fact]
    public async Task OneCommandBudgetCanProduceMultipleVisibleImagesAsync()
    {
        var source = new Source();
        await using VirtualScroll<int, Asset, Asset> scroll = source.Create(cpu: 1);
        scroll.Update(View(0, 0, 2, 1), [Request(0), Request(1)]);
        Advance(scroll);
        Assert.Equal(2, scroll.ResultCount);
        Assert.Equal(2, scroll.CommandBuilds);
        Assert.Equal(1, scroll.CommandBytes);
        Assert.Equal(1, source.Commands[0].Disposals);
        Assert.All(scroll.Visible, item => Assert.True(scroll.TryGetResult(item, out _)));
    }

    /// <summary>Superseding a rendering request cancels publication but keeps its commands pinned until completion.</summary>
    /// <returns>Completion after cleanup.</returns>
    [Fact]
    public async Task StaleRenderCannotReplaceNewRevisionAsync()
    {
        var source = new Source();
        await using VirtualScroll<int, Asset, Asset> scroll = source.Create();
        var held = new TaskCompletionSource<(Asset Result, long Bytes)>();
        var late = new Asset(0);
        source.Next = new(held.Task);
        VirtualView view = View(0, 0, 1, 1);
        try
        {
            scroll.Update(view, [Request(0)]);
            Advance(scroll);
            Assert.True(scroll.IsRendering);
            Assert.False(scroll.TryGetResult(Request(0), out _));
            scroll.Update(view, [Request(0, 1)]);
            Advance(scroll);
            Assert.True(source.LastToken.IsCancellationRequested);
            Assert.Equal(0, source.Commands[0].Disposals);
            Assert.Equal(VirtualItemState.Pending, scroll.GetState(0));
        }
        finally
        {
            held.SetResult((late, 8));
        }

        Advance(scroll);
        Assert.Equal(1, late.Disposals);
        Assert.Equal(1, source.Commands[0].Disposals);
        Assert.False(scroll.TryGetResult(Request(0), out _));
        Assert.True(scroll.TryGetResult(Request(0, 1), out Asset? image));
        Assert.Same(Assert.Single(source.Images), image);
        Assert.Equal(2, scroll.Renders);
    }

    /// <summary>Renderer failures remain observable without a busy retry loop, and retries reuse valid commands.</summary>
    /// <returns>Completion after cleanup.</returns>
    [Fact]
    public async Task FailedRenderRetriesWithoutRegeneratingCommandsAsync()
    {
        var source = new Source();
        var error = new InvalidOperationException("injected renderer failure");
        source.Next = ValueTask.FromException<(Asset Result, long Bytes)>(error);
        await using VirtualScroll<int, Asset, Asset> scroll = source.Create();
        scroll.Update(View(0, 0, 1, 1), [Request(0)]);
        Advance(scroll);
        Assert.Equal(VirtualItemState.Failed, scroll.GetState(0));
        Assert.Same(error, scroll.GetError(0));
        Assert.Equal(1, scroll.Renders);
        scroll.Retry(0);
        Advance(scroll);
        Assert.Null(scroll.GetError(0));
        Assert.Equal(VirtualItemState.Ready, scroll.GetState(0));
        Assert.Equal(2, scroll.Renders);
        Assert.Equal(1, scroll.CommandBuilds);
    }

    /// <summary>A failed item cannot pin the only command slot and starve another visible item.</summary>
    /// <returns>Completion after cleanup.</returns>
    [Fact]
    public async Task FailedRenderFreesCommandCapacityAsync()
    {
        var source = new Source { Next = ValueTask.FromException<(Asset, long)>(new IOException()) };
        await using VirtualScroll<int, Asset, Asset> scroll = source.Create(cpu: 1);
        scroll.Update(View(0, 0, 2, 1), [Request(0), Request(1)]);
        Advance(scroll);
        Assert.Equal(VirtualItemState.Failed, scroll.GetState(0));
        Assert.Equal(VirtualItemState.Ready, scroll.GetState(1));
        Assert.Equal(2, scroll.VisibleRenders);
        scroll.Retry(0);
        Advance(scroll);
        Assert.Equal(VirtualItemState.Ready, scroll.GetState(0));
        Assert.Equal(3, scroll.VisibleRenders);
    }

    /// <summary>Rejected result ownership is returned without evicting a visible image.</summary>
    /// <returns>Completion after cleanup.</returns>
    [Fact]
    public async Task ResultBudgetProtectsVisibleImagesAsync()
    {
        var source = new Source();
        await using VirtualScroll<int, Asset, Asset> scroll = source.Create(bytes: 8);
        scroll.Update(View(0, 0, 2, 1), [Request(0), Request(1)]);
        Advance(scroll);
        Assert.Equal(VirtualItemState.Ready, scroll.GetState(0));
        Assert.Equal(VirtualItemState.BudgetLimited, scroll.GetState(1));
        Assert.Equal(1, source.Images[1].Disposals);
        Assert.Equal(8, scroll.ResultBytes);
        Assert.Equal(2, scroll.Renders);
        scroll.Update(View(1, 0, 1, 1), [Request(1)]);
        Advance(scroll);
        Assert.Equal(VirtualItemState.Ready, scroll.GetState(1));
        Assert.Equal(1, source.Images[0].Disposals);
        Assert.Equal(2, scroll.CommandBuilds);
    }

    /// <summary>Displaced preloads stay out of the queue until retry or new demand.</summary>
    /// <returns>Completion after cleanup.</returns>
    [Fact]
    public async Task DisplacedPreloadCanBeRetriedWithoutRepeatingCommandsAsync()
    {
        var source = new Source();
        await using VirtualScroll<int, Asset, Asset> scroll = source.Create(bytes: 16);
        var ranges = VirtualScrollRanges.ForList(1, 1, VirtualAxis.Horizontal);
        scroll.Update(ranges.CreateView(new(1, 0, 1, 1)), [Request(0), Request(1), Request(2)]);
        Advance(scroll);
        Assert.Equal(3, scroll.Renders);
        Assert.Equal(1, scroll.VisibleRenders);
        Assert.Equal(0, scroll.OutstandingCount);
        Assert.Equal(VirtualItemState.BudgetLimited, scroll.GetState(0));
        Assert.Equal(VirtualItemState.Ready, scroll.GetState(1));
        Assert.Equal(VirtualItemState.Ready, scroll.GetState(2));
        scroll.Retry(0);
        Assert.Equal(1, scroll.OutstandingCount);
        Advance(scroll);
        Assert.Equal(VirtualItemState.Ready, scroll.GetState(0));
        Assert.Equal(VirtualItemState.Ready, scroll.GetState(1));
        Assert.Equal(3, scroll.CommandBuilds);
        Assert.Equal(4, scroll.Renders);
    }

    /// <summary>Stopping a producer for a transition preserves the last usable images until explicit disposal.</summary>
    /// <returns>Completion after cleanup.</returns>
    [Fact]
    public async Task StoppedScrollKeepsTransitionImagesAsync()
    {
        var source = new Source();
        VirtualScroll<int, Asset, Asset> scroll = source.Create();
        scroll.Update(View(0, 0, 1, 1), [Request(0)]);
        Advance(scroll);
        await scroll.StopAsync();
        Assert.Equal(0, scroll.CommandBytes);
        Assert.Equal(8, scroll.ResultBytes);
        Assert.True(scroll.TryGetResult(Request(0), out Asset? image));
        Assert.Equal(0, image.Disposals);
        Assert.Throws<ObjectDisposedException>(() => scroll.Update(View(1, 0, 1, 1), [Request(1)]));
        await scroll.DisposeAsync();
        Assert.Equal(1, image.Disposals);
    }

    /// <summary>Disposal drains a noncooperative result producer before releasing its pin and the retained images.</summary>
    /// <returns>Completion of asynchronous disposal.</returns>
    [Fact]
    public async Task DisposeDrainsRenderingAndReturnsEveryOwnerOnceAsync()
    {
        var source = new Source();
        VirtualScroll<int, Asset, Asset> scroll = source.Create();
        scroll.Update(View(0, 0, 1, 1), [Request(0)]);
        Advance(scroll);
        var held = new TaskCompletionSource<(Asset Result, long Bytes)>();
        var late = new Asset(1);
        source.Next = new(held.Task);
        scroll.Update(View(1, 0, 1, 1), [Request(1)]);
        Advance(scroll);
        Task drain = scroll.DisposeAsync().AsTask();
        try
        {
            Assert.False(drain.IsCompleted);
            Assert.True(source.LastToken.IsCancellationRequested);
            Assert.Equal(0, source.Commands[1].Disposals);
            Assert.Equal(0, source.Images[0].Disposals);
        }
        finally
        {
            held.SetResult((late, 8));
            await drain;
        }

        await scroll.DisposeAsync();
        Assert.Equal(1, late.Disposals);
        Assert.All(source.Commands.Concat(source.Images), asset => Assert.Equal(1, asset.Disposals));
        Assert.Equal(0, scroll.CommandBytes);
        Assert.Equal(0, scroll.ResultBytes);
        Assert.Equal(0, scroll.ReservedBytes);
    }

    /// <summary>Moving within a window reuses its snapshot. Equal paint keys preserve caller order across sorted pages.</summary>
    /// <returns>Completion of command preparation and result cleanup.</returns>
    [Fact]
    public async Task WarmPansReuseStableVisibleOrderAcrossPagesAsync()
    {
        const int Count = 70;
        var source = new Source();
        await using VirtualScroll<int, Asset, Asset> scroll = source.Create(columns: Count, rows: 1, cpu: Count, bytes: Count * 8);
        VirtualScrollItem<int>[] requests = Enumerable.Range(0, Count).Reverse().Select(key =>
        {
            VirtualScrollItem<int> request = Request(key);
            return request with { Item = request.Item with { Order = key % 2 } };
        }).ToArray();
        VirtualView first = View(0, 0, Count, 1);
        VirtualView second = default(VirtualScrollRanges).CreateView(new(0.125, 0, Count - 0.25, 1));
        scroll.Update(first, requests);
        for (int i = 0; i < Count && scroll.ResultCount != Count; i++)
        {
            Advance(scroll);
        }

        Assert.Equal(Count, scroll.ResultCount);
        IReadOnlyList<VirtualScrollItem<int>> snapshot = scroll.Visible;
        VirtualScrollItem<int>[] expected = requests.OrderBy(item => item.Item.Order).ToArray();
        Assert.Equal(expected, snapshot);
        scroll.Update(second, requests);
        Advance(scroll);
        Assert.Same(snapshot, scroll.Visible);

        Array.Reverse(requests);
        scroll.Update(first, requests);
        Advance(scroll);
        Assert.Equal(expected, snapshot);
        Assert.Equal(requests.OrderBy(item => item.Item.Order), scroll.Visible);
        Assert.Equal(Count, scroll.CommandBuilds);
        Assert.Equal(Count, scroll.Renders);
        Assert.Equal(0, scroll.ActiveBuilds);
    }

    /// <summary>A failed result stays failed through panning and becomes eligible when its source revision changes.</summary>
    /// <returns>The retry and cleanup checks.</returns>
    [Fact]
    public async Task RenderErrorIsBoundToOneRevisionAsync()
    {
        var failure = new IOException();
        var source = new Source { Next = ValueTask.FromException<(Asset, long)>(failure) };
        await using VirtualScroll<int, Asset, Asset> scroll = source.Create();
        scroll.Update(View(0, 0, 1, 1), [Request(0)]);
        Advance(scroll);
        scroll.Update(View(0, 0, 2, 1), [Request(1), Request(0)]);
        Advance(scroll);
        Assert.Same(failure, scroll.GetError(0));
        Assert.Equal(2, scroll.Renders);

        scroll.Update(View(0, 0, 2, 1), [Request(0, 1), Request(1)]);
        Advance(scroll);
        Assert.Null(scroll.GetError(0));
        Assert.Equal(VirtualItemState.Ready, scroll.GetState(0));
        Assert.Equal(3, scroll.Renders);
    }

    private static VirtualView View(int x, int y, int width, int height) => default(VirtualScrollRanges).CreateView(new(x, y, width, height));

    private static VirtualScrollItem<int> Request(int key, long revision = 0) => new(new(key, revision, new(key, 0, 1, 1), key), key, 0);

    private static void Advance(VirtualScroll<int, Asset, Asset> scroll)
    {
        for (int i = 0; i < 16; i++)
        {
            scroll.AdvanceAsync(TimeSpan.FromSeconds(1)).GetAwaiter().GetResult();
        }
    }

    private sealed class Asset(int key) : IDisposable
    {
        internal int Key { get; } = key;

        internal int Disposals { get; private set; }

        public void Dispose() => Disposals++;
    }

    private sealed class Source : IVirtualContentSource<int, Asset>
    {
        internal List<Asset> Commands { get; } = [];

        internal List<Asset> Images { get; } = [];

        internal CancellationToken LastToken { get; private set; }

        internal ValueTask<(Asset Result, long Bytes)>? Next { get; set; }

        public long EstimateCpuBytes(VirtualItem<int> item) => 1;

        public ValueTask<VirtualContent<Asset>> PrepareAsync(VirtualItem<int> item, VirtualBuildContext context, CancellationToken cancellationToken)
        {
            var command = new Asset(item.Key);
            Commands.Add(command);
            return new(new VirtualContent<Asset>(command, 1, command));
        }

        internal VirtualScroll<int, Asset, Asset> Create(int columns = 3, int rows = 3, long cpu = 100, long bytes = 100)
            => new(this, new() { MaxConcurrentBuilds = 1, MaxCpuBytes = cpu }, columns, rows, bytes, RenderAsync);

        private ValueTask<(Asset Result, long Bytes)> RenderAsync(VirtualItem<int> item, Asset command, CancellationToken token)
        {
            Assert.Equal(0, command.Disposals);
            Assert.Equal(item.Key, command.Key);
            LastToken = token;
            if (Next is { } pending)
            {
                Next = null;
                return pending;
            }

            var image = new Asset(item.Key);
            Images.Add(image);
            return new((image, 8));
        }
    }
}
