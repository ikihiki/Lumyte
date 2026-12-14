using System.Numerics;
using Lumyte.Graphics.Abstractions;
using Lumyte.Graphics.Benchmarks.Testing;
using Lumyte.Graphics.Direct3D12;
using Lumyte.Graphics.Drawing2D;
using Lumyte.Graphics.Drawing2D.RenderGraph;
using Lumyte.Graphics.Pipelines;
using Lumyte.Graphics.Text;
using Lumyte.Graphics.Validation;
using Xunit;

namespace Lumyte.Maps.Session.Tests;

/// <summary>Checks whole-block atlas placement and bounded upload submissions.</summary>
public sealed partial class SceneRasterizationGpuTests
{
    /// <summary>Partial rows stay unpublished until complete and reuse staging within the transfer budget.</summary>
    /// <returns>The bounded staging and image assertions.</returns>
    [Fact]
    public async Task TextAtlasSharesPhysicalPagesAndLimitsTransfersAsync()
    {
        using var device = new CpuGraphicsDevice();
        const int TransferLimit = 1057;
        var options = new TextDrawingOptions2D { Quality = TextRenderingQuality2D.Fast, AtlasPageSize = 256, MaxUploadBytesPerFrame = TransferLimit, MaxConcurrentGenerations = 4 };
        await using var context = new TextDrawingContext2D(device, options);
        GlyphRun2D run = CreateAtlasRun();
        using var deadline = new CancellationTokenSource(TimeSpan.FromSeconds(30));
        context.Prepare(run);
        DrawList2D? drawing;
        while (!context.TryGetDrawing(run, out drawing))
        {
            TextDrawingStatistics2D before = context.Statistics;
            await context.AdvanceAsync(deadline.Token);
            TextDrawingStatistics2D after = context.Statistics;
            Assert.InRange(after.UploadedBytes - before.UploadedBytes, 0, TransferLimit);
            Assert.InRange(after.UploadSubmissions - before.UploadSubmissions, 0, 1);
            Assert.Equal(device.Counters.Submissions, after.UploadSubmissions);
            Assert.Equal(device.Counters.Copies, after.UploadCopies);
            if (before.UploadedBytes == after.UploadedBytes)
            {
                await Task.Delay(1, deadline.Token);
            }
        }

        TextDrawingStatistics2D ready = context.Statistics;
        Assert.Equal(1, ready.Pages);
        Assert.Equal(4, ready.CoverageBlocks);
        Assert.Equal(4, ready.Generations);
        Assert.Equal(0, ready.PendingBlocks);
        Assert.Equal(0, ready.Fallbacks);
        Assert.Equal(4L * 128 * 64 * 2, ready.UploadedBytes);
        Assert.True(ready.StagingBytes > 0);
        Assert.True(device.Counters.BufferCreates < ready.UploadSubmissions);
        ImagePattern2D[] patterns = drawing.Commands.Cast<FillRectCommand2D>().Select(command => ((DistanceFieldPaintNode2D)command.Paint.Root).Pattern).ToArray();
        Assert.Equal(4, patterns.Length);
        Assert.Equal(4, patterns.Select(pattern => pattern.Source).Distinct().Count());
        Assert.All(patterns, pattern =>
        {
            Assert.Same(patterns[0].View, pattern.View);
            Assert.Equal(TextureFormat.Rg8Unorm, pattern.View.Info.Format);
        });
        await context.AdvanceAsync(deadline.Token);
        Assert.Equal(ready, context.Statistics);

        // Exactly one block fits. Remaining ranges must use paths without overwriting that block.
        await using var limited = new TextDrawingContext2D(device, options with { MaxGpuBytes = 128 * 64 * 2 });
        DrawList2D mixed = await limited.GetDrawingAsync(run, cancellationToken: deadline.Token);
        Assert.Equal(1, limited.Statistics.Pages);
        Assert.Equal(128 * 64 * 2, limited.Statistics.GpuBytes);
        Assert.Single(mixed.Commands.OfType<FillRectCommand2D>());
        Assert.Equal(3, mixed.Commands.OfType<FillPathCommand2D>().Count());
    }

    /// <summary>Queued runs share uploads even when only one Unicode range can be generated at a time.</summary>
    /// <param name="cpuBudget">Bytes available for generation and retained images.</param>
    /// <param name="transferBudget">Maximum texel bytes per submission.</param>
    /// <param name="submissions">Expected transfers for the four 16 KiB blocks.</param>
    /// <param name="copies">Expected number of full or partial block copies.</param>
    /// <returns>The upload and publication assertions.</returns>
    [Theory]
    [InlineData(64 * 1024 * 1024, 65536, 1, 4)]
    [InlineData((32 * 64 * 64 * 16) + 8192, 65536, 4, 4)]
    [InlineData(64 * 1024 * 1024, 1024, 64, 64)]
    public async Task TextAtlasBatchesPendingRunsWithinBudgetsAsync(int cpuBudget, int transferBudget, int submissions, int copies)
    {
        using var device = new CpuGraphicsDevice();
        await using var context = new TextDrawingContext2D(device, new()
        {
            Quality = TextRenderingQuality2D.Fast,
            MaxConcurrentGenerations = 1,
            MaxCpuBytes = cpuBudget,
            MaxUploadBytesPerFrame = transferBudget,
        });
        GlyphRun2D run = CreateAtlasRun();
        var first = new GlyphRun2D([run.Glyphs[0], run.Glyphs[1]], run.Paint);
        var second = new GlyphRun2D([run.Glyphs[1], run.Glyphs[2], run.Glyphs[3]], run.Paint);
        context.Prepare(first);
        context.Prepare(second);
        using var deadline = new CancellationTokenSource(TimeSpan.FromSeconds(30));
        await context.CompletePendingDrawingsAsync(deadline.Token);

        Assert.True(context.TryGetDrawing(first, out _));
        Assert.True(context.TryGetDrawing(second, out _));
        TextDrawingStatistics2D ready = context.Statistics;
        Assert.Equal(4, ready.Generations);
        Assert.Equal(4, ready.CoverageBlocks);
        Assert.Equal(0, ready.Fallbacks);
        Assert.Equal(65536, ready.UploadedBytes);
        Assert.Equal(submissions, ready.UploadSubmissions);
        Assert.Equal(copies, ready.UploadCopies);
        Assert.Equal(device.Counters.Submissions, ready.UploadSubmissions);
        Assert.Equal(device.Counters.Copies, ready.UploadCopies);
    }

    /// <summary>Free staged pixels to let a second slot progress independently of a slower unrelated run.</summary>
    /// <param name="batch">Whether the caller drains all accepted drawings.</param>
    /// <returns>Completion of the independent run before the blocked source is released.</returns>
    [Theory]
    [InlineData(true)]
    [InlineData(false)]
    public async Task TextAtlasBudgetDoesNotWaitOnUnrelatedWorkerAsync(bool batch)
    {
        using var device = new CpuGraphicsDevice();
        using var gate = new ManualResetEventSlim();
        await using var context = new TextDrawingContext2D(device, new()
        {
            Quality = TextRenderingQuality2D.Fast,
            MaxConcurrentGenerations = 2,
            MaxCpuBytes = (2 * 32 * 64 * 64 * 16) + 8192,
        });
        GlyphRun2D run = CreateAtlasRun();
        var source = new QueuedUnicodeSource(run.Glyphs[0].Shape, gate);
        var blocked = new GlyphRun2D([run.Glyphs[0] with { Unicode = new(source, 64) }], run.Paint);
        using var deadline = new CancellationTokenSource(TimeSpan.FromSeconds(5));
        try
        {
            _ = context.GetDrawing(blocked);
            if (batch)
            {
                context.Prepare(run);
                await context.CompletePendingDrawingsAsync(deadline.Token);
            }
            else
            {
                _ = await context.GetDrawingAsync(run, cancellationToken: deadline.Token);
            }

            Assert.True(context.TryGetDrawing(run, out _));
            Assert.Equal(4, context.Statistics.CoverageBlocks);
            Assert.Equal(1, context.Statistics.PendingBlocks);
        }
        finally
        {
            gate.Set();
        }
    }

    /// <summary>Cancelling a batch wait leaves the worker and queued drawing available for the next wait.</summary>
    /// <returns>The cancellation and resumed publication assertions.</returns>
    [Fact]
    public async Task TextAtlasBatchResumesAfterCancellationAsync()
    {
        using var device = new CpuGraphicsDevice();
        using var gate = new ManualResetEventSlim();
        await using var context = new TextDrawingContext2D(device);
        GlyphRun2D run = CreateAtlasRun();
        var source = new QueuedUnicodeSource(run.Glyphs[0].Shape, gate);
        var blocked = new GlyphRun2D([run.Glyphs[0] with { Unicode = new(source, 64) }], run.Paint);
        using var cancelled = new CancellationTokenSource();
        try
        {
            context.Prepare(blocked);
            Task pending = context.CompletePendingDrawingsAsync(cancelled.Token).AsTask();
            Assert.False(pending.IsCompleted);
            cancelled.Cancel();
            await Assert.ThrowsAnyAsync<OperationCanceledException>(() => pending);
            Assert.False(context.TryGetDrawing(blocked, out _));
            Assert.Equal(1, context.Statistics.PendingBlocks);
        }
        finally
        {
            gate.Set();
        }

        using var deadline = new CancellationTokenSource(TimeSpan.FromSeconds(30));
        await context.CompletePendingDrawingsAsync(deadline.Token);
        Assert.True(context.TryGetDrawing(blocked, out _));
        Assert.Equal(1, source.Calls);
        Assert.Equal(1, context.Statistics.CoverageBlocks);
    }

    /// <summary>Closing sibling pages must keep the shared sampler alive for the last retained packet.</summary>
    /// <returns>The lifetime checks across context and packet release.</returns>
    [Fact]
    public async Task TextAtlasSamplerSurvivesWithLastPageAsync()
    {
        using var raw = new CpuGraphicsDevice();
        using var device = new ValidationDevice(raw);
        await using var context = new TextDrawingContext2D(device, new() { AtlasPageSize = 1 });
        GlyphRun2D run = CreateAtlasRun();
        using var deadline = new CancellationTokenSource(TimeSpan.FromSeconds(30));
        DrawList2D commands = await context.GetDrawingAsync(run, cancellationToken: deadline.Token);
        Assert.Equal(4, context.Statistics.Pages);
        DistanceFieldPaintNode2D[] paints = commands.Commands.Cast<FillRectCommand2D>().Select(command => (DistanceFieldPaintNode2D)command.Paint.Root).ToArray();
        IGraphicsSampler sampler = Assert.IsAssignableFrom<IGraphicsSampler>(paints[0].Sampler);
        Assert.All(paints, paint => Assert.Same(sampler, paint.Sampler));

        var single = new GlyphRun2D([run.Glyphs[^1]], run.Paint);
        using (TextDrawingLease2D last = await context.AcquireDrawingAsync(single, cancellationToken: deadline.Token))
        {
            await context.DisposeAsync();
            Assert.Equal(FilterMode.Linear, sampler.Desc.MagFilter);
        }

        Assert.Throws<ObjectDisposedException>(() => sampler.Desc);
        Assert.Equal(0, raw.Counters.LiveResources);
    }

    /// <summary>Distinct Unicode ranges sample the same pixels from shared and standalone textures.</summary>
    /// <returns>The real-device pixel comparisons for RG coverage and RGBA distance fields.</returns>
    [MapGpuFact(requiresDirect3D12: true)]
    [Trait("Execution", "Gpu")]
    public async Task TextAtlasSourceOffsetsMatchStandalonePagesAsync()
    {
        using var raw = Direct3D12Device.Create(new() { EnableDebugLayer = true });
        using var device = new ValidationDevice(raw);
        using var resources = new DrawingPipelineResources2D(device);
        TextureDesc description = new() { Width = 64, Height = 24, Format = TextureFormat.Rgba8Srgb, Usage = TextureUsage.RenderAttachment | TextureUsage.CopySource };
        GlyphRun2D run = CreateAtlasRun();
        using var deadline = new CancellationTokenSource(TimeSpan.FromSeconds(60));
        foreach (TextRenderingQuality2D quality in new[] { TextRenderingQuality2D.Fast, TextRenderingQuality2D.High })
        {
            byte[] expected = await RenderAtlasAsync(quality, 1);
            byte[] actual = await RenderAtlasAsync(quality, 512);
            Assert.Contains(actual, value => value != 0);
            Assert.Equal(expected, actual);
        }

        async Task<byte[]> RenderAtlasAsync(TextRenderingQuality2D quality, int pageSize)
        {
            await using var context = new TextDrawingContext2D(device, new() { Quality = quality, AtlasPageSize = pageSize, MaxConcurrentGenerations = 4, MaxUploadBytesPerFrame = 8195 });
            DrawList2D commands = await context.GetDrawingAsync(run, cancellationToken: deadline.Token);
            Assert.Equal(4, context.Statistics.Generations);
            Assert.Equal(0, context.Statistics.Fallbacks);
            Assert.Equal(pageSize == 1 ? 4 : 1, context.Statistics.Pages);
            foreach (FillRectCommand2D rectangle in commands.Commands.Cast<FillRectCommand2D>())
            {
                var paint = (DistanceFieldPaintNode2D)rectangle.Paint.Root;
                Assert.Equal(quality == TextRenderingQuality2D.Fast ? TextureFormat.Rg8Unorm : TextureFormat.Rgba8Unorm, paint.Pattern.View.Info.Format);
            }

            using IGraphicsTexture texture = device.CreateTexture(description);
            await using var session = new GraphicsPipelineSession(device, new GraphicsSessionLayoutBuilder().Build(), new());
            using DrawingRenderer2D renderer = new DrawingPipelineBuilder2D().Build(session);
            using var scene = new DrawingScene2D();
            scene.Insert(scene.Root, 0, commands);
            return await RenderAsync(device, session, renderer, resources, scene, texture, description);
        }
    }

    private static GlyphRun2D CreateAtlasRun()
    {
        var shapes = new GlyphShape2D[4];
        for (int i = 0; i < shapes.Length; i++)
        {
            var path = new PathBuilder2D();
            path.MoveTo(new(0, 0));
            path.LineTo(new(6 + i, 0));
            path.LineTo(new(6 + i, 8));
            path.LineTo(new(0, 8));
            path.Close();
            shapes[i] = new(path.Build());
        }

        var source = new AtlasSource(shapes);
        return new(shapes.Select((shape, index) => new GlyphPlacement2D(shape, Matrix3x2.CreateTranslation(2 + (index * 14), 4)) { Unicode = new(source, 64 + (index * 32)) }).ToArray(), PaintGraph2D.Solid(new(1, 1, 1, 1)));
    }

    private sealed class AtlasSource(GlyphShape2D[] shapes) : UnicodeGlyphSource2D
    {
        public override IReadOnlyList<GlyphShape2D?> LoadRange(int firstScalar, int count)
        {
            var result = new GlyphShape2D?[count];
            result[0] = shapes[(firstScalar - 64) / 32];
            return result;
        }
    }
}
