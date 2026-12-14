using System.Numerics;
using System.Reflection;
using Lumyte.Graphics.Abstractions;
using Lumyte.Graphics.Drawing2D;
using Xunit;

namespace Lumyte.Graphics.Text.Tests;

/// <summary>Checks packet reuse, publication and cache turnover using CPU-only outlines.</summary>
public sealed class TextDrawingCacheTests
{
    /// <summary>Independent leases protect commands after both caches turn over, then hand off to the scene.</summary>
    /// <returns>The packet ownership checks.</returns>
    [Fact]
    public async Task DrawingLeasesSurvivePublicationAndPacketEvictionAsync()
    {
        await using TextDrawingContext2D text = CreateContext(new() { MaxRecordings = 1, PacketCacheThreshold = 1 });
        var glyph = new GlyphPlacement2D(Shape(), Matrix3x2.Identity);
        var first = new GlyphRun2D([glyph], PaintGraph2D.Solid(new(1, 0, 0, 1)));
        Assert.False(text.TryAcquireDrawing(first, out _));
        await text.AdvanceAsync();
        Assert.Equal(0, text.Statistics.RunBuilds);

        using TextDrawingLease2D original = await text.AcquireDrawingAsync(first);
        Assert.True(text.TryAcquireDrawing(first, out TextDrawingLease2D? acquired));
        using TextDrawingLease2D second = acquired;
        DrawList2D drawing = original.Content;
        Assert.Same(drawing, second.Content);
        _ = await text.GetDrawingAsync(new([glyph], PaintGraph2D.Solid(new(0, 1, 0, 1))));
        _ = await text.GetDrawingAsync(new([glyph], PaintGraph2D.Solid(new(0, 0, 1, 1))));
        Assert.False(text.TryGetDrawing(first, out _));
        original.Dispose();
        Assert.Throws<ObjectDisposedException>(() => original.Content);
        using (var scene = new DrawingScene2D())
        {
            scene.Insert(scene.Root, 0, second.Content);
            second.Dispose();
            scene.Insert(scene.Root, 1, drawing);
        }

        using var later = new DrawingScene2D();
        Assert.Throws<InvalidOperationException>(() => later.Insert(later.Root, 0, drawing));
    }

    /// <summary>Cancellation withdraws only unique requests and releases their queue slots.</summary>
    /// <returns>The shared publication and admission checks.</returns>
    [Fact]
    public async Task CancellingBatchPreservesOtherSubscribersAsync()
    {
        await using TextDrawingContext2D text = CreateContext(new() { MaxRecordings = 2 });
        using TextDrawingBatch2D first = text.BeginPreparationBatch();
        using TextDrawingBatch2D second = text.BeginPreparationBatch();
        var paint = PaintGraph2D.Solid(new(1, 0, 0, 1));
        var glyph = new GlyphPlacement2D(Shape(), Matrix3x2.Identity);
        var abandoned = new GlyphRun2D([glyph], paint);
        var shared = new GlyphRun2D([glyph], paint);
        var next = new GlyphRun2D([glyph], paint);
        Assert.Equal(TextDrawingAdmission2D.Queued, first.Prepare(abandoned));
        Assert.Equal(TextDrawingAdmission2D.Queued, first.Prepare(abandoned));
        Assert.Equal(TextDrawingAdmission2D.Queued, first.Prepare(shared));
        Assert.Equal(TextDrawingAdmission2D.Queued, second.Prepare(shared));
        Assert.Equal(TextDrawingAdmission2D.QueueFull, second.Prepare(next));

        await Assert.ThrowsAnyAsync<OperationCanceledException>(async () => await first.CompleteAsync(new(true)));
        Assert.Equal(TextDrawingAdmission2D.Queued, second.Prepare(next));
        await second.CompleteAsync();
        Assert.Equal(TextDrawingAdmission2D.Ready, second.Prepare(shared));
        Assert.True(text.TryGetDrawing(next, out _));
        Assert.False(text.TryGetDrawing(abandoned, out _));
        Assert.Equal(2, text.Statistics.RunBuilds);
    }

    /// <summary>Completing one batch leaves other requests pending, including requeues of an evicted run.</summary>
    /// <returns>The batch identity checks.</returns>
    [Fact]
    public async Task BatchCompletionIsScopedToOnePublicationAsync()
    {
        await using TextDrawingContext2D text = CreateContext(new() { MaxRecordings = 2 });
        using TextDrawingBatch2D first = text.BeginPreparationBatch();
        using TextDrawingBatch2D second = text.BeginPreparationBatch();
        var paint = PaintGraph2D.Solid(new(1, 0, 0, 1));
        var glyph = new GlyphPlacement2D(Shape(), Matrix3x2.Identity);
        var shared = new GlyphRun2D([glyph], paint);
        var later = new GlyphRun2D([glyph], paint);
        first.Prepare(shared);
        second.Prepare(shared);
        text.Prepare(later);
        await first.CompleteAsync();
        Assert.True(text.TryGetDrawing(shared, out _));
        Assert.False(text.TryGetDrawing(later, out _));
        text.Prepare(new([glyph], paint));
        await text.CompletePendingDrawingsAsync();
        Assert.False(text.TryGetDrawing(shared, out _));
        Assert.True(text.TryGetDrawing(later, out _));

        Assert.Equal(TextDrawingAdmission2D.Queued, first.Prepare(shared));
        await second.CompleteAsync();
        Assert.False(text.TryGetDrawing(shared, out _));
        second.Dispose();
        await first.CompleteAsync();
        Assert.True(text.TryGetDrawing(shared, out _));
        Assert.Throws<ObjectDisposedException>(() => second.Prepare(shared));
    }

    /// <summary>A blocked range in one batch cannot delay a path-only batch on the same context.</summary>
    /// <returns>The isolated wait and shared generation checks.</returns>
    [Fact]
    public async Task ReadyBatchDoesNotAwaitUnrelatedRangeAsync()
    {
        await using TextDrawingContext2D text = CreateContext(new() { Quality = TextRenderingQuality2D.High });
        using TextDrawingBatch2D blocked = text.BeginPreparationBatch();
        using TextDrawingBatch2D ready = text.BeginPreparationBatch();
        using var gate = new ManualResetEventSlim();
        using var timeout = new CancellationTokenSource(TimeSpan.FromSeconds(10));
        var source = new SlowSource(gate);
        var paint = PaintGraph2D.Solid(new(1, 0, 0, 1));
        var glyph = new GlyphPlacement2D(Shape(), Matrix3x2.Identity);
        var slow = new GlyphRun2D([glyph with { Unicode = new(source, 65) }], paint);
        var fast = new GlyphRun2D([glyph], paint);
        try
        {
            blocked.Prepare(slow);
            await source.Started.Task.WaitAsync(timeout.Token);
            ready.Prepare(fast);
            await ready.CompleteAsync(timeout.Token);
            Assert.True(text.TryGetDrawing(fast, out _));
            Assert.False(text.TryGetDrawing(slow, out _));
            blocked.Dispose();
            ready.Prepare(slow);
        }
        finally
        {
            gate.Set();
        }

        await ready.CompleteAsync(timeout.Token);
        Assert.True(text.TryGetDrawing(slow, out _));
        Assert.Equal(1, source.Calls);
    }

    /// <summary>Both bounded caches evict in insertion order after dictionary slots are reused.</summary>
    /// <returns>The asynchronous publications.</returns>
    [Fact]
    public async Task SaturatedCachesRetainTheLatestRunsAsync()
    {
        await using TextDrawingContext2D text = CreateContext(new() { MaxRecordings = 2 });
        var glyph = new GlyphPlacement2D(Shape(), Matrix3x2.Identity);
        var paint = PaintGraph2D.Solid(new(1, 0, 0, 1));
        GlyphRun2D[] runs = [new([glyph], paint), new([glyph], paint), new([glyph], paint), new([glyph], paint)];
        text.Prepare(runs[0]);
        text.Prepare(runs[1]);
        await text.AdvanceAsync();
        Assert.True(text.TryGetDrawing(runs[0], out _));
        Assert.True(text.TryGetDrawing(runs[1], out _));

        DrawList2D third = await text.GetDrawingAsync(runs[2]);
        DrawList2D fourth = await text.GetDrawingAsync(runs[3]);
        Assert.False(text.TryGetDrawing(runs[0], out _));
        Assert.False(text.TryGetDrawing(runs[1], out _));
        Assert.True(text.TryGetDrawing(runs[2], out DrawList2D? retained));
        Assert.Same(third, retained);
        Assert.Same(third, text.GetDrawing(runs[2]));
        Assert.Same(fourth, text.GetDrawing(runs[3]));
        Assert.Equal(4, text.Statistics.RunBuilds);
    }

    /// <summary>Draining an accepted batch respects capacity and resumes after a cancelled wait.</summary>
    /// <returns>The bounded publication checks.</returns>
    [Fact]
    public async Task CompletePendingDrawingsRespectsAdmissionAndCancellationAsync()
    {
        await using TextDrawingContext2D text = CreateContext(new() { MaxRecordings = 2 });
        var glyph = new GlyphPlacement2D(Shape(), Matrix3x2.Identity);
        var paint = PaintGraph2D.Solid(new(1, 0, 0, 1));
        var first = new GlyphRun2D([glyph], paint);
        var second = new GlyphRun2D([glyph], paint);
        var refused = new GlyphRun2D([glyph], paint);
        text.Prepare(first);
        text.Prepare(second);
        text.Prepare(refused);
        using var cancellation = new CancellationTokenSource();
        cancellation.Cancel();
        await Assert.ThrowsAnyAsync<OperationCanceledException>(async () => await text.CompletePendingDrawingsAsync(cancellation.Token));
        Assert.False(text.TryGetDrawing(first, out _));

        await text.CompletePendingDrawingsAsync();
        Assert.True(text.TryGetDrawing(first, out _));
        Assert.True(text.TryGetDrawing(second, out _));
        Assert.False(text.TryGetDrawing(refused, out _));
        Assert.Equal(2, text.Statistics.RunBuilds);
    }

    /// <summary>Equal paints share one packet, and a different fill creates another packet and triggers pruning.</summary>
    /// <returns>The asynchronous publication and disposal.</returns>
    [Fact]
    public async Task PacketKeysDistinguishSolidColorsAndKeepPublishedLeasesAsync()
    {
        await using TextDrawingContext2D text = CreateContext(new() { PacketCacheThreshold = 1 });
        var glyph = new GlyphPlacement2D(Shape(), Matrix3x2.Identity);
        var red = new GlyphRun2D([glyph], PaintGraph2D.Solid(new(1, 0, 0, 1)));
        var equivalent = new GlyphRun2D([glyph], PaintGraph2D.Solid(new(1, 0, 0, 1)));
        var blue = new GlyphRun2D([glyph], PaintGraph2D.Solid(new(0, 0, 1, 1)));
        DrawList2D published = await text.GetDrawingAsync(red);
        _ = text.GetDrawing(equivalent);
        Assert.Same(published, text.GetDrawing(red));
        _ = text.GetDrawing(blue);
        Assert.NotSame(published, text.GetDrawing(red));
        Assert.True(text.TryGetDrawing(red, out DrawList2D? original));
        Assert.Same(published, original);

        using var scene = new DrawingScene2D();
        scene.Insert(scene.Root, 0, published);
    }

    /// <summary>Different halo colors and radii cannot alias an existing outline packet.</summary>
    /// <param name="width">Second halo width.</param>
    /// <param name="red">Red component of the second halo.</param>
    /// <returns>The context cleanup.</returns>
    [Theory]
    [InlineData(3, 1)]
    [InlineData(2, 0)]
    public async Task HaloPacketsDependOnColorAndWidthAsync(float width, float red)
    {
        await using TextDrawingContext2D text = CreateContext(new() { PacketCacheThreshold = 2 });
        var run = new GlyphRun2D([new(Shape(), Matrix3x2.Identity)], PaintGraph2D.Solid(new(1, 1, 1, 1)));
        var initial = new GlyphRunStyle2D { HaloWidth = 2 };
        DrawList2D first = text.GetDrawing(run, style: initial);
        Assert.Same(first, text.GetDrawing(run, style: initial));
        _ = text.GetDrawing(run, style: new() { HaloWidth = width, HaloColor = new(red, 1, 1, 1) });
        Assert.NotSame(first, text.GetDrawing(run, style: initial));
    }

    /// <summary>Failed halo recording leaves no partial canvas or corrupted packet entry for the next call.</summary>
    /// <returns>The context cleanup.</returns>
    [Fact]
    public async Task FailedPacketDoesNotPoisonTheNextRecordingAsync()
    {
        await using TextDrawingContext2D text = CreateContext(new());
        var run = new GlyphRun2D([new(Shape(), Matrix3x2.CreateScale(0.25f))], PaintGraph2D.Solid(new(1, 0, 0, 1)));
        _ = text.GetDrawing(run);
        Assert.Throws<ArgumentOutOfRangeException>(() => text.GetDrawing(run, style: new() { HaloWidth = float.MaxValue }));
        var style = new GlyphRunStyle2D { HaloWidth = 1 };
        DrawList2D valid = text.GetDrawing(run, style: style);
        Assert.Equal(2, valid.Count);
        Assert.Same(valid, text.GetDrawing(run, style: style));
    }

    private static TextDrawingContext2D CreateContext(TextDrawingOptions2D options)
        => new(DispatchProxy.Create<IGraphicDevice, UnusedDeviceProxy>(), options);

    private static GlyphShape2D Shape()
    {
        var builder = new PathBuilder2D();
        builder.MoveTo(Vector2.Zero);
        builder.LineTo(Vector2.UnitX);
        builder.LineTo(Vector2.UnitY);
        builder.Close();
        return new(builder.Build());
    }

    /// <summary>Rejects GPU access during path-only recording.</summary>
    public class UnusedDeviceProxy : DispatchProxy
    {
        /// <inheritdoc/>
        protected override object? Invoke(MethodInfo? targetMethod, object?[]? args) => throw new InvalidOperationException("Unexpected GPU access.");
    }

    private sealed class SlowSource(ManualResetEventSlim gate) : UnicodeGlyphSource2D
    {
        internal TaskCompletionSource Started { get; } = new(TaskCreationOptions.RunContinuationsAsynchronously);

        internal int Calls { get; private set; }

        public override IReadOnlyList<GlyphShape2D?> LoadRange(int firstScalar, int count)
        {
            Calls++;
            Started.TrySetResult();
            gate.Wait(TimeSpan.FromSeconds(15));
            throw new NotSupportedException("Complete the test request using its original outline.");
        }
    }
}
