using System.Numerics;
using Lumyte.Graphics.Abstractions;
using Lumyte.Graphics.Drawing2D;
using Lumyte.Graphics.Vulkan;
using Lumyte.Graphics.Wgpu;
using Lumyte.Mathematics.Colors;
using Xunit;

namespace Lumyte.Maps.Session.Tests;

/// <summary>Exercises experimental stroke backends against the ordinary shape API.</summary>
public sealed partial class StrokeMethodGpuTests
{
    /// <summary>Coverage union, painter order and retained geometry survive static and translated frames.</summary>
    /// <returns>The actual GPU rendering and pixel comparisons.</returns>
    [Trait("Execution", "Gpu")]
    [Trait("GpuBackend", "Vulkan")]
    [MapGpuFact]
    public async Task ThreeMethodsPreserveCoverageAndReuseAsync()
    {
        using var device = WgpuDevice.Create();
        await VerifyMethodsAsync(device);
        await VerifyMethodsAsync(device, 2);
    }

    /// <summary>The same three paths execute through Vulkan, including actual vertex patch expansion.</summary>
    /// <returns>The actual Vulkan pixel comparisons.</returns>
    [Trait("Execution", "Gpu")]
    [Trait("GpuBackend", "Vulkan")]
    [MapGpuFact]
    public async Task ThreeMethodsPreserveVulkanCoverageAndReuseAsync()
    {
        using var device = VulkanDevice.Create();
        await VerifyMethodsAsync(device);
    }

    /// <summary>Scanline merging preserves a covered interval beginning at viewport column zero.</summary>
    /// <returns>The hardware-rasterized and CPU-strip pixel comparison.</returns>
    [Trait("Execution", "Gpu")]
    [Trait("GpuBackend", "Vulkan")]
    [MapGpuFact]
    public async Task StripsPreserveZeroColumnAsync()
    {
        using var device = WgpuDevice.Create();
        var target = new DrawingTargetInfo2D { Description = new() { Width = 256, Height = 160, Format = TextureFormat.Rgba8Srgb, Usage = TextureUsage.RenderAttachment | TextureUsage.CopySource } };
        var builder = new PathBuilder2D();
        builder.MoveTo(new(-4, 20));
        builder.LineTo(new(200, 20));
        var canvas = new Canvas2D();
        canvas.Begin();
        canvas.StrokePath(builder.Build(), new SRgba<float>(0, 1, 0, 0.5f), new() { Width = 8 });
        DrawList2D drawing = canvas.End();
        using var triangles = new StrokeMethodRenderer2D(device, target, StrokeRenderingMethod2D.CpuTriangles);
        using var strips = new StrokeMethodRenderer2D(device, target, StrokeRenderingMethod2D.SparseStrips);
        Assert.Equal((await triangles.RenderFrameAsync(drawing)).Pixels, (await strips.RenderFrameAsync(drawing)).Pixels);
        var empty = new Canvas2D();
        empty.Begin();
        DrawList2D emptyDrawing = empty.End();
        Assert.Equal((await triangles.RenderFrameAsync(emptyDrawing)).Pixels, (await strips.RenderFrameAsync(emptyDrawing)).Pixels);
        Assert.Equal((await triangles.RenderFrameAsync(drawing)).Pixels, (await strips.RenderFrameAsync(drawing)).Pixels);
    }

    /// <summary>Retained placements update clips and paint, cover entering regions and rebuild beyond their guard.</summary>
    /// <returns>GPU pixel comparisons across incremental updates and invalidation.</returns>
    [Trait("Execution", "Gpu")]
    [Trait("GpuBackend", "Vulkan")]
    [MapGpuFact]
    public async Task RetainedPlacementsUpdateAndInvalidateAsync()
    {
        using var device = WgpuDevice.Create();
        await VerifyPlacementsAsync(device);
    }

    /// <summary>Identical path snapshots reuse placements while geometry and width changes invalidate them.</summary>
    /// <returns>Actual GPU pixels compared to rebuilding the same patches.</returns>
    [Trait("Execution", "Gpu")]
    [Trait("GpuBackend", "Vulkan")]
    [MapGpuFact]
    public async Task EquivalentSnapshotsPreservePatchPlacementsAsync()
    {
        using var device = WgpuDevice.Create();
        var target = new DrawingTargetInfo2D { Description = new() { Width = 256, Height = 160, Format = TextureFormat.Rgba8Srgb, Usage = TextureUsage.RenderAttachment } };
        using var baseline = new StrokeMethodRenderer2D(device, target, StrokeRenderingMethod2D.GpuPatches);
        using var retained = new StrokeMethodRenderer2D(device, target, StrokeRenderingMethod2D.GpuPatches, comparePathContents: true);
        for (int index = 0; index < 4; index++)
        {
            var path = new PathBuilder2D();
            path.MoveTo(new(20, 30));
            path.LineTo(new(100, index == 3 ? 120 : 80));
            path.LineTo(new(200, 30));
            var canvas = new Canvas2D();
            canvas.Begin();
            canvas.Translate(new(index * 0.375f, index * -0.125f));
            canvas.StrokePath(path.Build(), new SRgba<float>(index % 2, 0.5f, 1, 0.5f), new() { Width = index >= 2 ? 9 : 6, Cap = LineCap2D.Round, Join = LineJoin2D.Round });
            DrawList2D source = canvas.End();
            byte[] expected = (await baseline.RenderFrameAsync(source)).Pixels;
            StrokeMethodFrameResult2D actual = await retained.RenderFrameAsync(source);
            Assert.Equal(expected, actual.Pixels);
            Assert.Equal(index == 1, actual.Preparation.ReusedLayout);
        }
    }

    /// <summary>Only active patch records are uploaded after repeated growth, shrinkage and translation.</summary>
    /// <returns>Pixel and transfer-size comparisons with freshly allocated patch buffers.</returns>
    [Trait("Execution", "Gpu")]
    [Trait("GpuBackend", "Vulkan")]
    [MapGpuFact]
    public async Task PatchBuffersTrackActiveRangesAsync()
    {
        using var device = WgpuDevice.Create();
        var target = new DrawingTargetInfo2D { Description = new() { Width = 256, Height = 160, Format = TextureFormat.Rgba8Srgb, Usage = TextureUsage.RenderAttachment | TextureUsage.CopySource } };
        using var retained = new StrokeMethodRenderer2D(device, target, StrokeRenderingMethod2D.GpuPatches);
        var builder = new PathBuilder2D();
        builder.MoveTo(new(16, 24));
        builder.LineTo(new(160, 24));
        builder.LineTo(new(180, 44));
        Path2D path = builder.Build();
        foreach (int count in new[] { 2, 12, 2, 36, 3 })
        {
            // Start the reference at the translated position with no previous buffers.
            using var fresh = new StrokeMethodRenderer2D(device, target, StrokeRenderingMethod2D.GpuPatches);
            StrokeMethodFrameResult2D initial = await retained.RenderFrameAsync(Drawing(count, Vector2.Zero));
            DrawList2D moved = Drawing(count, new(0.5f, 0.25f));
            StrokeMethodFrameResult2D expected = await fresh.RenderFrameAsync(moved);
            StrokeMethodFrameResult2D actual = await retained.RenderFrameAsync(moved);
            Assert.False(initial.Preparation.ReusedLayout);
            Assert.Equal(expected.UploadBytes, initial.UploadBytes);
            Assert.Equal(expected.Primitives, initial.Primitives);
            Assert.True(actual.Preparation.ReusedLayout);
            Assert.Equal(count * 64L, actual.UploadBytes);
            Assert.Equal(expected.Pixels, actual.Pixels);

            // The second stroke covers the first green stroke at the same location.
            int pixel = ((24 * 256) + 75) * 4;
            Assert.Equal(255, actual.Pixels[pixel]);
            Assert.Equal(0, actual.Pixels[pixel + 1]);
        }

        DrawList2D Drawing(int count, Vector2 offset)
        {
            var canvas = new Canvas2D();
            canvas.Begin();
            canvas.Translate(offset);
            for (int i = 0; i < count; i++)
            {
                if (i > 1)
                {
                    canvas.Translate(new(0, 3));
                }

                bool round = i % 3 == 2;
                canvas.StrokePath(path, new SRgba<float>(i % 2, 1 - (i % 2), 0, 1), new()
                {
                    Width = i == 0 ? 8 : 4,
                    Cap = round ? LineCap2D.Round : LineCap2D.Butt,
                    Join = round ? LineJoin2D.Round : LineJoin2D.Bevel,
                });
            }

            return canvas.End();
        }
    }

    /// <summary>A cancelled layout must not be reused as a completed frame for the same source.</summary>
    /// <returns>The resumed preparation and pixel comparison.</returns>
    [Trait("Execution", "Gpu")]
    [Trait("GpuBackend", "Vulkan")]
    [MapGpuFact]
    public async Task CancelledPatchLayoutCanRetrySameSourceAsync()
    {
        using var device = WgpuDevice.Create();
        var target = new DrawingTargetInfo2D { Description = new() { Width = 128, Height = 64, Format = TextureFormat.Rgba8Srgb, Usage = TextureUsage.RenderAttachment | TextureUsage.CopySource } };
        using var retained = new StrokeMethodRenderer2D(device, target, StrokeRenderingMethod2D.GpuPatches);
        var builder = new PathBuilder2D();
        builder.MoveTo(new(12, 24));
        builder.LineTo(new(96, 24));
        var canvas = new Canvas2D();
        canvas.Begin();
        canvas.StrokePath(builder.Build(), new SRgba<float>(1, 0, 0, 1), new() { Width = 8, Cap = LineCap2D.Round });
        DrawList2D source = canvas.End();

        // Step past geometry generation and stop at the first layout checkpoint.
        using var budget = new DrawingPreparationBudget2D();
        budget.BeginSlice(0);
        Task preparation = retained.PrepareAsync(source, preparationBudget: budget);
        await budget.Yielded.WaitAsync(TimeSpan.FromSeconds(10));
        budget.BeginSlice(0);
        await budget.Yielded.WaitAsync(TimeSpan.FromSeconds(10));
        budget.Dispose();
        await Assert.ThrowsAnyAsync<OperationCanceledException>(() => preparation);

        using var fresh = new StrokeMethodRenderer2D(device, target, StrokeRenderingMethod2D.GpuPatches);
        StrokeMethodFrameResult2D expected = await fresh.RenderFrameAsync(source);
        StrokeMethodFrameResult2D actual = await retained.RenderFrameAsync(source);
        Assert.False(actual.Preparation.ReusedLayout);
        Assert.Equal(expected.Pixels, actual.Pixels);
    }
}
