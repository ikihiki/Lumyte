using System.Numerics;
using Lumyte.Graphics.Abstractions;
using Lumyte.Mathematics.Colors;
using Xunit;

namespace Lumyte.Graphics.Drawing2D.Tests;

/// <summary>Checks viewport-free shared analysis, bounded requests and ordered screen ownership.</summary>
public sealed class SpatialPreparationTests
{
    /// <summary>Independent requests share one analysis, and releasing one request preserves the other.</summary>
    /// <returns>The cooperative preparation and lifetime checks.</returns>
    [Fact]
    public async Task RequestsShareLocalAnalysisAndCancellationDoesNotDestroyItAsync()
    {
        using var queue = new DrawingPreparationQueue2D(new());
        DrawList2D content = Content();
        using DrawingPreparationTicket2D first = queue.Request(content, new());
        using DrawingPreparationTicket2D second = queue.Request(content, new());
        for (int index = 0; second.Progress.ReadyGroups == 0 && index < 1000; index++)
        {
            await queue.AdvanceAsync(.01, false, default);
        }

        Assert.Equal(1, second.Progress.ReadyGroups);
        Assert.Equal(1, queue.Progress.Builds);
        first.Dispose();
        Assert.Equal(1, second.Progress.ReadyGroups);
        Assert.Throws<ObjectDisposedException>(() => first.Progress);
        await Assert.ThrowsAnyAsync<OperationCanceledException>(() => queue.AdvanceAsync(1, false, new CancellationToken(true)).AsTask());
        Assert.Equal(1, second.Progress.ReadyGroups);
        DrawingPreparationQueue2D.Entry entry = Assert.Single(queue.Demand([content]));
        Assert.NotNull(entry.Prepared);
        Assert.Same(content, entry.Prepared.Content);
        Assert.Equal(1, queue.Progress.Builds);
    }

    /// <summary>Pinned requests and zero/invalid settings cannot silently grow an unbounded queue.</summary>
    [Fact]
    public void LimitsAndFrameContractsAreExplicit()
    {
        using var queue = new DrawingPreparationQueue2D(new() { MaxQueuedGroups = 1 });
        using DrawingPreparationTicket2D first = queue.Request(Content(), new());
        Assert.Throws<InvalidOperationException>(() => queue.Request(Content(), new()));
        first.Dispose();
        using DrawingPreparationTicket2D next = queue.Request(Content(), new());
        Assert.Throws<ArgumentOutOfRangeException>(() => new DrawingTilingOptions2D { TileSizePixels = 0 }.Validate());
        Assert.Throws<ArgumentOutOfRangeException>(() => new DrawingPreparationProfile2D { MaximumErrorPixels = float.NaN }.Validate());
        Assert.Throws<ArgumentException>(() => new DrawingFrameOptions2D { ViewTransform = Matrix3x2.CreateScale(0) }.Validate());
        Assert.Throws<ArgumentException>(() => new DrawingFrameOptions2D { Fallback = DrawingFallbackPolicy2D.ReprojectPrevious }.Validate());
        Assert.Throws<ArgumentOutOfRangeException>(() => new DrawingFrameOptions2D { MaximumUploadBytes = 1 }.Validate());
    }

    /// <summary>Common full-screen ranges and sparse tile ranges retain exact painter order without duplicate ownership.</summary>
    [Fact]
    public void ScreenPlansMergeCommonAndLocalRangesInOrder()
    {
        Vector4[] bounds = [new(0, 0, 301, 197), new(10, 10, 90, 60), new(0, 0, 301, 197), new(17, 15, 80, 90)];
        DrawingScreenTilePlan2D plan = Assert.IsType<DrawingScreenTilePlan2D>(DrawingScreenTilePlan2D.Build(bounds, 301, 197, new() { TileSizePixels = 16 }));
        DrawingScreenTilePlan2D.Span[] spans = plan.Spans(0, 4).ToArray();
        foreach (IGrouping<Lumyte.Graphics.Abstractions.ScissorRect, DrawingScreenTilePlan2D.Span> tile in spans.GroupBy(span => span.Scissor))
        {
            uint[] commands = tile.SelectMany(span => Enumerable.Range((int)span.First, (int)span.Count).Select(index => (uint)index)).ToArray();
            Assert.Equal(commands.Order(), commands);
            Assert.Equal(commands.Distinct(), commands);
            Assert.Contains(0u, commands);
            Assert.Contains(2u, commands);
        }

        long owned = spans.Select(span => span.Scissor).Distinct().Sum(scissor => (long)scissor.Width * scissor.Height);
        Assert.Equal(301 * 197, owned);
        Assert.Null(DrawingScreenTilePlan2D.Build(bounds, 301, 197, new() { TileSizePixels = 16, MaxPlanBytes = 128 }));
        Assert.All(plan.Spans(1, 1), span => Assert.Equal(1u, span.First));
    }

    /// <summary>Imported analysis is reused directly, while a larger view requests a separate precision variant.</summary>
    [Fact]
    public void ImportedAnalysisAndViewPrecisionHaveIndependentLifetimes()
    {
        var canvas = new Canvas2D();
        canvas.Begin();
        canvas.ConcatTransform(Matrix3x2.CreateScale(.01f));
        canvas.DrawContent(Content());
        DrawList2D content = canvas.End();
        PrecomputedDrawingContent2D prepared = DrawingContentCompiler2D.Precompute(content, new() { ExpectedMaximumPhysicalScale = 8 });
        using var queue = new DrawingPreparationQueue2D(new());
        using DrawingPreparationTicket2D imported = queue.Import(prepared, new() { MaximumPhysicalScale = 8 });
        DrawingPreparationQueue2D.Entry compatible = Assert.Single(queue.Demand([content], [6]));
        Assert.Same(prepared, compatible.Prepared);
        Assert.Equal(1, imported.Progress.ReadyGroups);
        Assert.Equal(0, imported.Progress.Builds);
        DrawingPreparationQueue2D.Entry larger = Assert.Single(queue.Demand([content], [16]));
        Assert.NotSame(compatible, larger);
        Assert.Null(larger.Prepared);
        Assert.True(larger.Key.Profile.MaximumPhysicalScale >= 16);
        Assert.Equal(1, imported.Progress.ReadyGroups);
    }

    /// <summary>Admission pressure reports a pending progressive frame and an explicit complete-frame failure.</summary>
    /// <returns>The frame-slot and failure-policy checks.</returns>
    [Fact]
    public async Task ProgressiveAdmissionPressureDoesNotLeakFrameSlotsAsync()
    {
        var device = new ProfilingDevice();
        using var renderer = new Renderer2D(device, DrawingCommandRenderers2D.CreateDefault()) { PreparationOptions = new() { MaxGpuBytes = 16 } };
        using var texture = new DispatchTexture();
        using IGraphicsTextureView view = texture.CreateView();
        var canvas = new Canvas2D();
        canvas.Begin();
        canvas.FillRect(new(0, 0, 8, 8), new SRgba<float>(1, 0, 0, 1));
        using var scene = new DrawingScene2D();
        scene.Insert(scene.Root, 0, canvas.End());
        using DrawingSnapshot2D snapshot = scene.CaptureSnapshot();
        var target = new RenderTarget2D { View = view };
        using (PreparedDrawingFrame2D frame = await renderer.PrepareAsync(snapshot, target, new DrawingFrameOptions2D { Availability = DrawingFrameAvailability2D.Progressive, PreparationBudgetMilliseconds = 1000 }))
        {
            Assert.Equal(1, frame.PreparationProgress.PendingGroups);
            Assert.NotNull(frame.PreparationProgress.Error);
        }

        Assert.Equal(0, renderer.RetentionStatistics.ActiveFrames);
        await Assert.ThrowsAsync<DrawingBudgetExceededException2D>(() => renderer.PrepareAsync(snapshot, target, new DrawingFrameOptions2D()).AsTask());
        Assert.Equal(0, renderer.RetentionStatistics.ActiveFrames);
    }

    /// <summary>Unsupported evaluation limits are explicit failed groups in progressive publication.</summary>
    /// <returns>The failed-content and frame-slot checks.</returns>
    [Fact]
    public async Task UnsupportedProgressiveGroupReportsFailureAsync()
    {
        var device = new ProfilingDevice();
        using var renderer = new Renderer2D(device, DrawingCommandRenderers2D.CreateDefault());
        using var texture = new DispatchTexture();
        using IGraphicsTextureView view = texture.CreateView();
        var path = new PathBuilder2D();
        path.MoveTo(new(0, 0));
        path.LineTo(new(8, 0));
        path.LineTo(new(8, 8));
        path.LineTo(new(0, 8));
        path.Close();
        var clip = new ClipElement2D(path.Build(), Matrix3x2.Identity, FillRule2D.NonZero);
        var state = new DrawingState2D(Matrix3x2.Identity, new(Enumerable.Repeat(clip, 4097)));
        var content = new DrawList2D([new FillRectCommand2D(new(0, 0, 8, 8), PaintGraph2D.Solid(new(1, 0, 0, 1)), state)]);
        using var scene = new DrawingScene2D();
        scene.Insert(scene.Root, 0, content);
        using DrawingSnapshot2D snapshot = scene.CaptureSnapshot();
        using PreparedDrawingFrame2D frame = await renderer.PrepareAsync(snapshot, new() { View = view }, new DrawingFrameOptions2D { Availability = DrawingFrameAvailability2D.Progressive, PreparationBudgetMilliseconds = 1000 });
        Assert.Equal(1, frame.PreparationProgress.FailedGroups);
        Assert.Equal(0, frame.PreparationProgress.ReadyGroups);
        Assert.NotNull(frame.PreparationProgress.Error);
        frame.Dispose();
        Assert.Equal(0, renderer.RetentionStatistics.ActiveFrames);
    }

    /// <summary>A changing view precision does not continually cancel the same content's in-flight analysis.</summary>
    /// <returns>Both the older and latest precision jobs complete.</returns>
    [Fact]
    public async Task ChangingViewPrecisionDoesNotStarveAnInFlightContentAsync()
    {
        var canvas = new Canvas2D();
        canvas.Begin();
        for (int index = 0; index < 10000; index++)
        {
            canvas.FillRect(new(index, 0, 1, 1), new SRgba<float>(1, 0, 0, 1));
        }

        DrawList2D content = canvas.End();
        using var queue = new DrawingPreparationQueue2D(new());
        queue.Demand([content], [8]);
        await queue.AdvanceAsync(.000001, false, default);
        Assert.Equal(0, queue.Progress.ReadyGroups);
        queue.Demand([content], [16]);
        await queue.AdvanceAsync(1000, false, default);
        Assert.Equal(2, queue.Progress.Builds);
        Assert.Equal(0, queue.Progress.PendingGroups);
    }

    private static DrawList2D Content()
    {
        var path = new PathBuilder2D();
        path.MoveTo(new(-4000, -3000));
        path.CubicTo(new(200, -500), new(6000, 1500), new(8000, 5000));
        path.LineTo(new(-4000, 5000));
        path.Close();
        var canvas = new Canvas2D();
        canvas.Begin();
        canvas.FillPath(path.Build(), new SRgba<float>(1, 0, 0, .5f));
        return canvas.End();
    }
}
