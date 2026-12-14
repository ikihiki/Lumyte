using System.Numerics;
using Lumyte.Graphics.Direct3D12;
using Lumyte.Graphics.Drawing2D;
using Lumyte.Graphics.Text;
using Xunit;

namespace Lumyte.Maps.Session.Tests;

/// <summary>Checks explicit asynchronous text preparation on the actual GPU device.</summary>
public sealed partial class SceneRasterizationGpuTests
{
    /// <summary>Try never generates, queued ranges survive concurrency limits, and cancellation preserves shared work.</summary>
    /// <returns>The completed CPU generation and GPU upload assertions.</returns>
    [MapGpuFact(requiresDirect3D12: true)]
    [Trait("Execution", "Gpu")]
    public async Task QueuedTextRangesBecomeCompleteCommandsAsync()
    {
        using var device = Direct3D12Device.Create(new() { EnableDebugLayer = true });
        await using var text = new TextDrawingContext2D(device, new() { Quality = TextRenderingQuality2D.High, MaxConcurrentGenerations = 1, MaxCellSize = 32, MaxUploadBytesPerFrame = 1024 });
        var path = new PathBuilder2D();
        path.MoveTo(new(0, 0));
        path.LineTo(new(8, 0));
        path.LineTo(new(8, 8));
        path.LineTo(new(0, 8));
        path.Close();
        var shape = new GlyphShape2D(path.Build());
        using var gate = new ManualResetEventSlim();
        var source = new QueuedUnicodeSource(shape, gate);
        var run = new GlyphRun2D(Enumerable.Range(0, 4).Select(index => new GlyphPlacement2D(shape, Matrix3x2.CreateTranslation(index * 10, 0)) { Unicode = new(source, 64 + (index * 32)) }).ToArray(), PaintGraph2D.Solid(new(1, 1, 1, 1)));
        Assert.False(text.TryGetDrawing(run, out _));
        Assert.Equal(0, text.Statistics.PendingBlocks);
        Assert.Equal(0, text.Statistics.RunBuilds);
        Assert.Equal(0, source.Calls);
        text.Prepare(run);
        text.Prepare(run);
        Assert.Equal(4, text.Statistics.PendingBlocks);
        Assert.False(text.TryGetDrawing(run, out _));
        Assert.Equal(0, text.Statistics.UploadedBytes);
        using var cancelled = new CancellationTokenSource(TimeSpan.FromMilliseconds(20));
        try
        {
            await Assert.ThrowsAnyAsync<OperationCanceledException>(async () => await text.GetDrawingAsync(run, cancellationToken: cancelled.Token));
            Assert.Equal(4, text.Statistics.PendingBlocks);
        }
        finally
        {
            gate.Set();
        }

        using var deadline = new CancellationTokenSource(TimeSpan.FromSeconds(30));
        DrawList2D drawing = await text.GetDrawingAsync(run, cancellationToken: deadline.Token);
        Assert.True(text.TryGetDrawing(run, out DrawList2D? same));
        Assert.Same(drawing, same);
        Assert.Equal(4, text.Statistics.Generations);
        Assert.Equal(4, source.Calls);
        Assert.Equal(0, text.Statistics.PendingBlocks);
        Assert.True(text.Statistics.UploadedBytes > 0);
        Assert.Equal(4, drawing.Commands.OfType<FillRectCommand2D>().Count());
        Assert.All(drawing.Commands.OfType<FillRectCommand2D>(), command => Assert.IsType<DistanceFieldPaintNode2D>(command.Paint.Root));
        long generations = text.Statistics.Generations;
        Assert.Same(drawing, await text.GetDrawingAsync(run));
        Assert.Equal(generations, text.Statistics.Generations);
        var oversized = new GlyphRun2D([new(shape, Matrix3x2.CreateScale(100)) { Unicode = new(source, 192) }], run.Paint);
        Assert.False(text.TryGetDrawing(oversized, out _));
        text.Prepare(oversized);
        Assert.False(text.TryGetDrawing(oversized, out _));
        await text.AdvanceAsync();
        Assert.True(text.TryGetDrawing(oversized, out _));
        Assert.Equal(0, text.Statistics.PendingBlocks);
    }

    /// <summary>Fixed and variable styles only publish complete commands, and keep exact logical layout sizes.</summary>
    /// <returns>The prepared drawing assertions.</returns>
    [MapGpuFact(requiresDirect3D12: true)]
    [Trait("Execution", "Gpu")]
    public async Task StringDrawingStylesDoNotPrepareOnLookupAsync()
    {
        using var device = Direct3D12Device.Create(new());
        await using var context = new TextDrawingContext2D(device, new() { UseDistanceFields = false, PacketCacheThreshold = 1 });
        int shapeCalls = 0;
        var fixedStyle = new FixedSizeTextStyle2D(context, Shape, 12);
        var variableStyle = new VariableSizeTextStyle2D(context, Shape);
        Assert.False(fixedStyle.TryGetDrawing("label", 1, out _));
        Assert.False(variableStyle.TryGetDrawing("label", 13, 1, out _));
        Assert.Equal(0, shapeCalls);

        fixedStyle.Prepare("label");
        variableStyle.Prepare("label", 12.5f);
        Assert.False(fixedStyle.TryGetDrawing("label", 1, out _));
        Assert.False(variableStyle.TryGetDrawing("label", 12.5f, 1, out _));
        Assert.Equal(0, context.Statistics.RunBuilds);

        await context.AdvanceAsync();
        Assert.True(fixedStyle.TryGetDrawing("label", 1, out PreparedText2D fixedText));
        Assert.True(variableStyle.TryGetDrawing("label", 12.5f, 1, out PreparedText2D variableText));
        Assert.Equal(12f, fixedText.AdvanceBounds.Width);
        Assert.Equal(12.5f, variableText.AdvanceBounds.Width);
        Assert.False(variableStyle.TryGetDrawing("label", 12.6f, 1, out _));
        Assert.False(fixedStyle.TryGetDrawing("label", 2, out _));
        Assert.Equal(2, shapeCalls);
        Assert.Same(fixedText.Commands, (await fixedStyle.GetDrawingAsync("label")).Commands);

        PreparedText2D larger = await variableStyle.GetDrawingAsync("label", 12.6f);
        Assert.Equal(12.6f, larger.AdvanceBounds.Width);
        Assert.Equal(3, shapeCalls);
        Assert.True(fixedStyle.TryGetDrawing("label", 1, out PreparedText2D retained));
        Assert.Same(fixedText.Commands, retained.Commands);
        using var scene = new DrawingScene2D();
        scene.Insert(scene.Root, 0, retained.Commands);

        long before = GC.GetAllocatedBytesForCurrentThread();
        bool allReady = true;
        for (int index = 0; index < 100; index++)
        {
            allReady &= fixedStyle.TryGetDrawing("label", 1, out _);
            allReady &= variableStyle.TryGetDrawing("label", 12.6f, 1, out _);
        }

        long allocated = GC.GetAllocatedBytesForCurrentThread() - before;
        Assert.True(allReady);
        Assert.Equal(0, allocated);

        TextLayout2D Shape(string value, float size)
        {
            shapeCalls++;
            var builder = new PathBuilder2D();
            builder.MoveTo(new(0, 0));
            builder.LineTo(new(size, 0));
            builder.LineTo(new(size, size));
            builder.Close();
            var bounds = new Rect2D(0, 0, size, size);
            return TextLayout2D.FromDrawings(value, bounds, bounds, 1, [new TextGeometry2D(builder.Build(), PaintGraph2D.Solid(new(1, 1, 1, 1)))]);
        }
    }

    /// <summary>Checks that small automatic text and fast text use atlas coverage while large automatic text uses MTSDF.</summary>
    /// <returns>The quality selection assertions.</returns>
    [MapGpuFact(requiresDirect3D12: true)]
    [Trait("Execution", "Gpu")]
    public async Task TextQualitySelectsCoverageOrScalableTextAsync()
    {
        using var device = Direct3D12Device.Create(new());
        await using var text = new TextDrawingContext2D(device);
        var path = new PathBuilder2D();
        path.MoveTo(new(0, 0));
        path.LineTo(new(8, 0));
        path.LineTo(new(8, 8));
        path.LineTo(new(0, 8));
        path.Close();
        var shape = new GlyphShape2D(path.Build());
        using var gate = new ManualResetEventSlim(true);
        var source = new QueuedUnicodeSource(shape, gate);
        var run = new GlyphRun2D([new(shape, Matrix3x2.Identity) { Unicode = new(source, 64) }], PaintGraph2D.Solid(new(0, 0, 0, 1)));
        var automatic = new GlyphRunStyle2D { HaloWidth = 1 };
        GlyphRunStyle2D fast = automatic with { Quality = TextRenderingQuality2D.Fast };
        GlyphRunStyle2D high = automatic with { Quality = TextRenderingQuality2D.High };

        Assert.False(text.TryGetDrawing(run, out _, style: automatic));
        DrawList2D small = await text.GetDrawingAsync(run, style: automatic);
        AssertSampling(small, coverage: true);
        Assert.Equal(1, text.Statistics.CoverageBlocks);
        AssertSampling(await text.GetDrawingAsync(run, style: fast), coverage: true);
        AssertSampling(await text.GetDrawingAsync(run, style: high), coverage: false);
        AssertSampling(await text.GetDrawingAsync(run, 4, automatic), coverage: false);
        AssertSampling(await text.GetDrawingAsync(run, 4, fast), coverage: true);
        Assert.Equal(2, text.Statistics.CoverageBlocks);

        static void AssertSampling(DrawList2D drawing, bool coverage)
        {
            DistanceFieldPaintNode2D[] masks = drawing.Commands.Cast<FillRectCommand2D>().Select(command => (DistanceFieldPaintNode2D)command.Paint.Root).ToArray();
            Assert.Equal(2, masks.Length);
            Assert.All(masks, mask => Assert.NotNull(mask.Sampler));
            Assert.All(masks, mask => Assert.True(mask.ImmutableSource));
            Assert.Equal(coverage ? CoverageChannel2D.Green : null, masks[0].CoverageChannel);
            Assert.Equal(coverage ? CoverageChannel2D.Red : null, masks[1].CoverageChannel);
            if (!coverage)
            {
                Assert.Equal(DistanceFieldBoundary2D.TrueDistance, masks[0].Boundary);
                Assert.Equal(DistanceFieldBoundary2D.MultiChannel, masks[1].Boundary);
            }
        }
    }

    private sealed class QueuedUnicodeSource(GlyphShape2D shape, ManualResetEventSlim gate) : UnicodeGlyphSource2D
    {
        private int _calls;

        internal int Calls => Volatile.Read(ref _calls);

        public override IReadOnlyList<GlyphShape2D?> LoadRange(int firstScalar, int count)
        {
            if (!gate.Wait(TimeSpan.FromSeconds(10)))
            {
                throw new InvalidOperationException("Generation gate timed out.");
            }

            Interlocked.Increment(ref _calls);
            var result = new GlyphShape2D?[count];
            result[0] = shape;
            return result;
        }
    }
}
