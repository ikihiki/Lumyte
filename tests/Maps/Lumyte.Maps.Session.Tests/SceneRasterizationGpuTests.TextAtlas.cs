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
        IGraphicsSampler sampler = Assert.IsAssignableFrom<IGraphicsSampler>(paints[0].GlyphSampler);
        Assert.All(paints, paint => Assert.Same(sampler, paint.GlyphSampler));

        var single = new GlyphRun2D([run.Glyphs[^1]], run.Paint);
        DrawList2D last = await context.GetDrawingAsync(single, cancellationToken: deadline.Token);
        using (DrawingPacketStore2D.Retain([last]))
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
