using Xunit;

namespace Lumyte.Virtualization.Tests;

/// <summary>Exercises visibility, cache ownership, stale producers and hard admission limits.</summary>
public sealed class VirtualViewportTests
{
    /// <summary>Moving a placement and leaving then returning reuse its immutable content.</summary>
    [Fact]
    public void MovingAndReturningReuseContent()
    {
        var layout = new Layout([Item("a", 0)]);
        var source = new Source();
        using VirtualViewport<string, string> viewport = Create(layout, source);
        viewport.Update(View(0));
        Advance(viewport);
        source.Complete(0);
        Advance(viewport);
        layout.Items = [Item("a", 1)];
        layout.Generation++;
        viewport.Update(View(1));
        Advance(viewport);
        using (VirtualVisibleSnapshot<string, string> snapshot = viewport.AcquireVisible())
        {
            Assert.True(snapshot.IsComplete);
            Assert.Equal(1, Assert.Single(snapshot.Items).Item.Bounds.X);
        }

        viewport.Update(View(5));
        Advance(viewport);
        viewport.Update(View(1));
        Advance(viewport);
        Assert.True(viewport.TryGetReady("a", out string? value));
        Assert.Equal("a", value);
        Assert.Equal(1, viewport.Builds);
    }

    /// <summary>Nearby preparation does not add offscreen items to the visible snapshot.</summary>
    [Fact]
    public void PreloadIsPreparedButNotDrawn()
    {
        var layout = new Layout([Item("a", 0), Item("b", 1)]);
        var source = new Source();
        using VirtualViewport<string, string> viewport = Create(layout, source);
        viewport.Update(new(new(0, 0, 1, 1), new(0, 0, 2, 1), new(-1, -1, 4, 3)));
        Advance(viewport);
        Assert.Single(source.Requests);
        source.Complete(0);
        Advance(viewport);
        Assert.Equal(2, source.Requests.Count);
        source.Complete(1);
        Advance(viewport);
        using VirtualVisibleSnapshot<string, string> snapshot = viewport.AcquireVisible();
        Assert.Equal("a", Assert.Single(snapshot.Items).Value);
        Assert.True(viewport.TryGetReady("b", out _));
    }

    /// <summary>Growing a preload in steps cannot consume the allowance for newly visible work.</summary>
    [Fact]
    public void PreloadGrowthRespectsVisibleHeadroom()
    {
        var source = new Source();
        using VirtualViewport<string, string> viewport = Create(new([Item("a", 0), Item("b", 1)]), source);
        viewport.Update(new(new(0, 0, 1, 1), new(0, 0, 2, 1), new(0, 0, 2, 1)));
        Assert.True(viewport.Advance(TimeSpan.FromSeconds(1)));
        source.Complete(0);
        Advance(viewport);
        VirtualBuildContext context = source.Requests[1].Context;
        context.EnsureReservation(30);
        context.EnsureReservation(20);
        Assert.True(context.TryReserveAdditional(15));
        Assert.Equal(45, context.ReservationBytes);
        Assert.False(context.TryReserveAdditional(1));
        source.Complete(1);
        Advance(viewport);
        Assert.Equal(0, viewport.ReservedBytes);
        Assert.False(context.TryReserveAdditional(1));
        Assert.False(viewport.Advance(TimeSpan.FromSeconds(1)));
    }

    /// <summary>Denied growth remembers its required charge and can retry automatically on visibility.</summary>
    [Fact]
    public void BudgetLimitedPreloadRetriesOnceWhenVisible()
    {
        var source = new Source { RequiredBytes = key => key == "b" ? 46 : 10 };
        using VirtualViewport<string, string> viewport = Create(new([Item("a", 0), Item("b", 1)]), source);
        viewport.Update(new(new(0, 0, 1, 1), new(0, 0, 2, 1), new(0, 0, 2, 1)));
        Advance(viewport);
        source.Complete(0);
        Advance(viewport);
        for (int step = 0; step < 10; step++)
        {
            Advance(viewport);
        }

        Assert.Equal(VirtualItemState.BudgetLimited, viewport.GetState("b"));
        Assert.Equal(2, viewport.Builds);
        Assert.Equal(0, viewport.ReservedBytes);
        viewport.Update(View(1));
        Advance(viewport);
        Assert.Equal(46, viewport.ReservedBytes);
        Assert.Equal(3, viewport.Builds);
        source.Complete(1);
        Advance(viewport);
        Assert.Equal(VirtualItemState.Ready, viewport.GetState("b"));
        Assert.Equal(0, viewport.ReservedBytes);
    }

    /// <summary>A content revision replaces a running request and disposes its late result.</summary>
    [Fact]
    public void LateOldRevisionCannotPublish()
    {
        var layout = new Layout([Item("a", 0)]);
        var source = new Source();
        using VirtualViewport<string, string> viewport = Create(layout, source);
        viewport.Update(View(0));
        Advance(viewport);
        layout.Items = [Item("a", 0) with { Revision = 1 }];
        layout.Generation++;
        viewport.Update(View(0));
        Advance(viewport);
        Assert.True(source.Requests[0].Token.IsCancellationRequested);
        source.Complete(0);
        source.Complete(1);
        Advance(viewport);
        Assert.Equal(1, source.Disposals);
        Assert.Equal(1, viewport.Publications);
        Assert.Equal(10, viewport.CpuBytes);
    }

    /// <summary>CPU rejection is explicit and does not repeatedly execute a producer.</summary>
    [Fact]
    public void BudgetRejectionIsNotPending()
    {
        var source = new Source { Estimate = 101 };
        using VirtualViewport<string, string> viewport = Create(new([Item("a", 0)]), source);
        viewport.Update(View(0));
        Advance(viewport);
        Advance(viewport);
        using VirtualVisibleSnapshot<string, string> snapshot = viewport.AcquireVisible();
        Assert.Equal(VirtualItemState.BudgetLimited, Assert.Single(snapshot.Items).State);
        Assert.False(snapshot.IsComplete);
        Assert.Empty(source.Requests);
    }

    /// <summary>Byte pressure cannot retire empty queued descriptors and then start detached producers.</summary>
    [Fact]
    public void BytePressureKeepsQueuedDescriptorsAndReservationsConsistent()
    {
        var source = new Source { Estimate = 90 };
        using VirtualViewport<string, string> viewport = Create(new([Item("a", 0), Item("b", 1), Item("c", 2)]), source);
        viewport.Update(new(new(0, 0, 1, 1), new(0, 0, 3, 1), new(0, 0, 3, 1)));
        Advance(viewport);
        viewport.Update(new(new(0, 0, 2, 1), new(0, 0, 3, 1), new(0, 0, 3, 1)));
        for (int step = 0; step < 20; step++)
        {
            Advance(viewport);
        }

        Assert.Single(source.Requests);
        Assert.Equal(90, viewport.ReservedBytes);
        Assert.Equal(1, viewport.ActiveBuilds);
        Assert.Equal(0, viewport.Evictions);
        source.Complete(0);
        Advance(viewport);
        source.Complete(1);
        Advance(viewport);
        Assert.Equal(0, viewport.ReservedBytes);
    }

    /// <summary>Snapshot pins survive retirement, and metadata overflow stays unresolved.</summary>
    [Fact]
    public void PinnedSnapshotBlocksEvictionUntilReleased()
    {
        var source = new Source();
        using VirtualViewport<string, string> viewport = Create(new([Item("a", 0), Item("b", 2)]), source, entries: 1);
        viewport.Update(View(0));
        Advance(viewport);
        source.Complete(0);
        Advance(viewport);
        VirtualVisibleSnapshot<string, string> pinned = viewport.AcquireVisible();
        viewport.Update(View(2));
        Advance(viewport);
        using (VirtualVisibleSnapshot<string, string> blocked = viewport.AcquireVisible())
        {
            Assert.False(blocked.IsComplete);
            Assert.NotEmpty(blocked.UnresolvedBounds);
        }

        Assert.Equal("a", Assert.Single(pinned.Items).Value);
        Assert.Equal(0, source.Disposals);
        pinned.Dispose();
        Advance(viewport);
        Assert.Equal(1, source.Disposals);
        Assert.Equal(2, source.Requests.Count);
    }

    /// <summary>Failure stays terminal until explicit retry and then can recover.</summary>
    [Fact]
    public void FailureRequiresExplicitRetry()
    {
        var source = new Source();
        using VirtualViewport<string, string> viewport = Create(new([Item("a", 0)]), source);
        viewport.Update(View(0));
        Advance(viewport);
        source.Requests[0].Completion.SetException(new IOException("injected"));
        Advance(viewport);
        Advance(viewport);
        Assert.Equal(VirtualItemState.Failed, viewport.GetState("a"));
        Assert.Equal(1, viewport.Builds);
        viewport.Retry("a");
        Advance(viewport);
        source.Complete(1);
        Advance(viewport);
        Assert.Equal(VirtualItemState.Ready, viewport.GetState("a"));
    }

    /// <summary>Cancelling an advancement preserves a producer still shared by current demand.</summary>
    [Fact]
    public void SliceCancellationPreservesWork()
    {
        var source = new Source();
        using VirtualViewport<string, string> viewport = Create(new([Item("a", 0)]), source);
        viewport.Update(View(0));
        Advance(viewport);
        using var cancellation = new CancellationTokenSource();
        cancellation.Cancel();
        Assert.Throws<OperationCanceledException>(() => viewport.AdvanceAsync(TimeSpan.FromSeconds(1), cancellation.Token));
        Assert.False(source.Requests[0].Token.IsCancellationRequested);
        source.Complete(0);
        Advance(viewport);
        Assert.Equal(VirtualItemState.Ready, viewport.GetState("a"));
    }

    /// <summary>Disposal waits for a cancellation-ignoring producer and reclaims its late result.</summary>
    /// <returns>The drain verification.</returns>
    [Fact]
    public async Task DisposalDrainsLateResultsAsync()
    {
        var source = new Source();
        VirtualViewport<string, string> viewport = Create(new([Item("a", 0)]), source);
        viewport.Update(View(0));
        Advance(viewport);
        Task drain = viewport.DisposeAsync().AsTask();
        Assert.False(drain.IsCompleted);
        Assert.True(source.Requests[0].Token.IsCancellationRequested);
        source.Complete(0);
        await drain;
        Assert.Equal(1, source.Disposals);
        Assert.Equal(0, viewport.ReservedBytes);
        Assert.Equal(0, viewport.CpuBytes);
    }

    /// <summary>Additional reservations are bounded and released at publication.</summary>
    [Fact]
    public void ReservationGrowthIsAccounted()
    {
        var source = new Source();
        using VirtualViewport<string, string> viewport = Create(new([Item("a", 0)]), source);
        viewport.Update(View(0));
        Advance(viewport);
        VirtualBuildContext context = source.Requests[0].Context;
        Assert.True(context.TryReserveAdditional(30));
        Assert.Equal(40, viewport.ReservedBytes);
        Assert.False(context.TryReserveAdditional(61));
        source.Complete(0);
        Advance(viewport);
        Assert.Equal(0, viewport.ReservedBytes);
        Assert.Equal(10, viewport.CpuBytes);
    }

    /// <summary>Shared owners are charged once and remain charged until all snapshot pins return.</summary>
    [Fact]
    public void SharedOwnersStayChargedUntilLastPinReturns()
    {
        var source = new Source();
        using var viewport = new VirtualViewport<string, string>(
            new Layout([Item("a", 0), Item("b", 1)]),
            source,
            new VirtualCacheOptions { MaxCpuBytes = 100, MaxEntries = 4, MaxConcurrentBuilds = 2 },
            new SharedAccounting());
        viewport.Update(new(new(0, 0, 2, 1), new(0, 0, 2, 1), new(0, 0, 2, 1)));
        Advance(viewport);
        source.Complete(0);
        source.Complete(1);
        Advance(viewport);
        Assert.Equal(10, viewport.CpuBytes);
        VirtualVisibleSnapshot<string, string> pinned = viewport.AcquireVisible();
        viewport.Remove("a");
        viewport.Remove("b");
        Assert.Equal(10, viewport.CpuBytes);
        Assert.Equal(0, source.Disposals);
        pinned.Dispose();
        Assert.Equal(0, viewport.CpuBytes);
        Assert.Equal(2, source.Disposals);
    }

    /// <summary>A source reservation violation is terminal and does not rebuild each frame.</summary>
    [Fact]
    public void InvalidSourceChargeFailsOnce()
    {
        var source = new Source { Estimate = 5 };
        using VirtualViewport<string, string> viewport = Create(new([Item("a", 0)]), source);
        viewport.Update(View(0));
        Advance(viewport);
        source.Complete(0);
        Advance(viewport);
        Advance(viewport);
        Assert.Equal(VirtualItemState.Failed, viewport.GetState("a"));
        Assert.Equal(1, viewport.Builds);
        Assert.Equal(1, source.Disposals);
        Assert.Equal(0, viewport.ReservedBytes);
    }

    /// <summary>Availability callbacks cannot recursively advance the same owner.</summary>
    [Fact]
    public void ChangedCannotReenterAdvancement()
    {
        var source = new Source();
        using VirtualViewport<string, string> viewport = Create(new([Item("a", 0)]), source);
        viewport.Changed += () => Assert.Throws<InvalidOperationException>(() => Advance(viewport));
        viewport.Update(View(0));
        Advance(viewport);
        Assert.Single(source.Requests);
        source.Complete(0);
        Advance(viewport);
    }

    /// <summary>A broken accounting provider cannot silently exceed the reserved CPU budget.</summary>
    [Fact]
    public void AccountingViolationReclaimsResult()
    {
        var source = new Source();
        using var viewport = new VirtualViewport<string, string>(
            new Layout([Item("a", 0)]),
            source,
            new VirtualCacheOptions { MaxCpuBytes = 100 },
            new SharedAccounting { Charge = 20 });
        viewport.Update(View(0));
        Advance(viewport);
        source.Complete(0);
        Advance(viewport);
        Assert.Equal(0, viewport.CpuBytes);
        Assert.Equal(VirtualItemState.Failed, viewport.GetState("a"));
        Assert.Equal(1, source.Disposals);
    }

    /// <summary>Finite nested bounds are checked before accepted demand is changed.</summary>
    [Fact]
    public void InvalidViewPreservesAcceptedDemand()
    {
        var source = new Source();
        using VirtualViewport<string, string> viewport = Create(new([Item("a", 0)]), source);
        viewport.Update(View(0));
        Advance(viewport);
        Assert.Throws<ArgumentException>(() => viewport.Update(new(new(0, 0, 2, 2), new(0, 0, 1, 1), new(0, 0, 1, 1))));
        using VirtualVisibleSnapshot<string, string> snapshot = viewport.AcquireVisible();
        Assert.Single(snapshot.Items);
    }

    private static VirtualItem<string> Item(string key, double x) => new(key, 0, new(x, 0, 1, 1), 0);

    private static VirtualView View(double x) => new(new(x, 0, 1, 1), new(x, 0, 1, 1), new(x - 10, -10, 21, 21));

    private static VirtualViewport<string, string> Create(Layout layout, Source source, int entries = 16)
        => new(layout, source, new() { MaxCpuBytes = 100, MaxEntries = entries, MaxConcurrentBuilds = 2 });

    private static void Advance(VirtualViewport<string, string> viewport) => viewport.AdvanceAsync(TimeSpan.FromSeconds(1)).GetAwaiter().GetResult();

    private sealed class Layout(IReadOnlyList<VirtualItem<string>> items) : IVirtualLayout<string>
    {
        public long Generation { get; set; }

        internal IReadOnlyList<VirtualItem<string>> Items { get; set; } = items;

        public VirtualQueryPage<string> Query(VirtualBounds bounds, int maximumItems, object? continuation)
        {
            VirtualItem<string>[] matches = Items.Where(item => item.Bounds.Intersects(bounds)).ToArray();
            int offset = continuation is int next ? next : 0;
            VirtualItem<string>[] page = matches.Skip(offset).Take(maximumItems).ToArray();
            return new(page, offset + page.Length < matches.Length ? offset + page.Length : null);
        }
    }

    private sealed class Source : IVirtualContentSource<string, string>
    {
        internal List<Request> Requests { get; } = [];

        internal long Estimate { get; init; } = 10;

        internal Func<string, long>? RequiredBytes { get; init; }

        internal int Disposals { get; set; }

        public long EstimateCpuBytes(VirtualItem<string> item) => Estimate;

        public ValueTask<VirtualContent<string>> PrepareAsync(VirtualItem<string> item, VirtualBuildContext context, CancellationToken cancellationToken)
        {
            if (RequiredBytes is { } required)
            {
                context.EnsureReservation(required(item.Key));
            }

            var request = new Request(item.Key, context, cancellationToken);
            Requests.Add(request);
            return new(request.Completion.Task);
        }

        internal void Complete(int index)
        {
            Request request = Requests[index];
            request.Completion.SetResult(new(request.Key, 10, new Owner(this)));
        }

        private sealed class Owner(Source source) : IDisposable
        {
            public void Dispose() => source.Disposals++;
        }
    }

    private sealed record Request(string Key, VirtualBuildContext Context, CancellationToken Token)
    {
        internal TaskCompletionSource<VirtualContent<string>> Completion { get; } = new();
    }

    private sealed class SharedAccounting : IVirtualContentAccounting<string>
    {
        private int _registrations;

        public long CpuBytes => _registrations == 0 ? 0 : Charge;

        internal long Charge { get; init; } = 10;

        public void Add(string value) => _registrations++;

        public void Remove(string value) => _registrations--;
    }
}
