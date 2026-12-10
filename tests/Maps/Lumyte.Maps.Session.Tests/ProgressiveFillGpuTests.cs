using System.Numerics;
using Lumyte.Graphics.Abstractions;
using Lumyte.Graphics.Drawing2D;
using Lumyte.Graphics.Wgpu;
using Lumyte.Mathematics.Colors;
using Xunit;

namespace Lumyte.Maps.Session.Tests;

/// <summary>Checks publication, moving-view fallback and shared transient GPU targets.</summary>
public sealed class ProgressiveFillGpuTests
{
    /// <summary>CPU plans and GPU data remain paired while invisible and return without preparation or upload.</summary>
    /// <returns>The retained-resource and exact pixel checks.</returns>
    [MapGpuFact]
    [Trait("Execution", "Gpu")]
    public async Task CpuAndGpuAssetsSurviveLeavingTheVisibleSetAsync()
    {
        using var device = WgpuDevice.Create();
        using var renderer = new ProgressiveFillRenderer2D(device, SmallTarget());
        Path2D path = FillExperimentScenes2D.Hole(false);
        DrawList2D original = CacheDrawing("tile", Vector2.Zero, path);
        ProgressiveFillFrame2D initial = await ReadyAsync(renderer, original);
        long cpu = initial.CpuResidentBytes, gpu = initial.ResidentBytes, builds = initial.PreparationBuilds;
        Assert.True(cpu > 0);
        Assert.True(gpu > 0);
        ProgressiveFillFrame2D hidden = await renderer.RenderAsync(new([]), true);
        Assert.True(hidden.Complete);
        Assert.Equal(0, hidden.VisibleGroups);
        Assert.Equal(cpu, hidden.CpuResidentBytes);
        Assert.Equal(gpu, hidden.ResidentBytes);
        Assert.Equal(1, hidden.CachedAssets);
        ProgressiveFillFrame2D returned = await renderer.RenderAsync(original, true);
        Assert.True(returned.Complete);
        Assert.Equal(builds, returned.PreparationBuilds);
        Assert.Equal(0, returned.PublishedGroups);
        Assert.Equal(0, returned.UploadBytes);
        Assert.Equal(initial.TotalUploadBytes, returned.TotalUploadBytes);
        Assert.True(returned.CacheHits > initial.CacheHits);
        Assert.Equal(initial.Pixels, returned.Pixels);
        renderer.Dispose();
        Assert.Equal(0, renderer.CpuResidentBytes);
        Assert.Equal(0, renderer.CachedAssets);
    }

    /// <summary>Two exact view variants of one logical tile remain available across view changes.</summary>
    /// <returns>The variant reuse and exact pixel checks.</returns>
    [MapGpuFact]
    [Trait("Execution", "Gpu")]
    public async Task PreviousViewVariantReturnsWithoutPreparationAsync()
    {
        using var device = WgpuDevice.Create();
        using var renderer = new ProgressiveFillRenderer2D(device, SmallTarget());
        Path2D path = FillExperimentScenes2D.Hole(false);
        DrawList2D original = CacheDrawing("tile", Vector2.Zero, path);
        ProgressiveFillFrame2D expected = await ReadyAsync(renderer, original);
        await ReadyAsync(renderer, CacheDrawing("tile", new(3.125f, -1.375f), path));
        ProgressiveFillFrame2D hidden = await renderer.RenderAsync(new([]));
        long builds = hidden.PreparationBuilds;
        long uploaded = hidden.TotalUploadBytes;
        ProgressiveFillFrame2D returned = await renderer.RenderAsync(original, true);
        Assert.True(returned.Complete);
        Assert.Equal(2, returned.CachedAssets);
        Assert.Equal(builds, returned.PreparationBuilds);
        Assert.Equal(0, returned.UploadBytes);
        Assert.Equal(uploaded, returned.TotalUploadBytes);
        Assert.Equal(expected.Pixels, returned.Pixels);
        DrawList2D recolored = new(original.DirectCommands.Select(command => command is FillPathCommand2D fill
            ? fill with { Paint = PaintGraph2D.Solid(new SRgba<float>(1, 0, 0, .75f)) } : command));
        ProgressiveFillFrame2D changed = await ReadyAsync(renderer, recolored);
        Assert.True(changed.PreparationBuilds > builds);
        Assert.False(changed.Pixels.AsSpan().SequenceEqual(expected.Pixels));
        returned = await renderer.RenderAsync(original, true);
        Assert.True(returned.Complete);
        Assert.Equal(changed.PreparationBuilds, returned.PreparationBuilds);
        Assert.Equal(changed.TotalUploadBytes, returned.TotalUploadBytes);
        Assert.Equal(expected.Pixels, returned.Pixels);
    }

    /// <summary>Re-recorded input and prepared-content wrappers do not invalidate equivalent execution data.</summary>
    /// <returns>The semantic input reuse and clip invalidation checks.</returns>
    [MapGpuFact]
    [Trait("Execution", "Gpu")]
    public async Task EquivalentCpuRecordingsReuseTheGpuAssetAsync()
    {
        using var device = WgpuDevice.Create();
        using var renderer = new ProgressiveFillRenderer2D(device, SmallTarget());
        DrawList2D original = CacheDrawing("tile", Vector2.Zero, FillExperimentScenes2D.Hole(false));
        ProgressiveFillFrame2D expected = await ReadyAsync(renderer, original);
        var wrapped = new Canvas2D();
        wrapped.Begin();
        wrapped.SetPreparationGroup("tile", Matrix3x2.Identity);
        wrapped.DrawContent(DrawingContentCompiler2D.Precompute(original, new()));
        ProgressiveFillFrame2D frame = await renderer.RenderAsync(wrapped.End(), true);
        Assert.True(frame.Complete);
        Assert.Equal(expected.PreparationBuilds, frame.PreparationBuilds);
        Assert.Equal(expected.TotalUploadBytes, frame.TotalUploadBytes);
        Assert.Equal(expected.Pixels, frame.Pixels);
        DrawList2D rerecorded = CacheDrawing("tile", Vector2.Zero, FillExperimentScenes2D.Hole(false));
        frame = await renderer.RenderAsync(rerecorded, true);
        Assert.True(frame.Complete);
        Assert.Equal(expected.PreparationBuilds, frame.PreparationBuilds);
        Assert.Equal(expected.TotalUploadBytes, frame.TotalUploadBytes);
        Assert.Equal(expected.Pixels, frame.Pixels);
        var clipped = new Canvas2D();
        clipped.Begin();
        clipped.SetPreparationGroup("tile", Matrix3x2.Identity);
        clipped.ClipRect(new(0, 0, 80, 128));
        clipped.DrawContent(original);
        frame = await ReadyAsync(renderer, clipped.End());
        Assert.True(frame.PreparationBuilds > expected.PreparationBuilds);
        Assert.False(frame.Pixels.AsSpan().SequenceEqual(expected.Pixels));
    }

    /// <summary>CPU, GPU and entry pressure evict an entire asset and release both preparation domains.</summary>
    /// <returns>The three bounded eviction cases.</returns>
    [MapGpuFact]
    [Trait("Execution", "Gpu")]
    public async Task BudgetPressureEvictsCpuAndGpuTogetherAsync()
    {
        using var device = WgpuDevice.Create();
        Path2D path = FillExperimentScenes2D.Hole(false);
        DrawList2D first = CacheDrawing("first", Vector2.Zero, path);
        DrawList2D second = CacheDrawing("second", Vector2.Zero, path);
        long cpu, gpu;
        using (var probe = new ProgressiveFillRenderer2D(device, SmallTarget()))
        {
            ProgressiveFillFrame2D frame = await ReadyAsync(probe, first);
            cpu = frame.CpuResidentBytes;
            gpu = frame.ResidentBytes;
        }

        for (int mode = 0; mode < 3; mode++)
        {
            long cpuLimit = mode == 0 ? cpu * 3 / 2 : 1024L * 1024 * 1024;
            long gpuLimit = mode == 1 ? gpu * 3 / 2 : 1024L * 1024 * 1024;
            using var renderer = new ProgressiveFillRenderer2D(device, SmallTarget(), maxResidentBytes: gpuLimit, maxCpuResidentBytes: cpuLimit, maxCachedAssets: mode == 2 ? 1 : 16);
            await ReadyAsync(renderer, first);
            await renderer.RenderAsync(new([]));
            ProgressiveFillFrame2D frame = await ReadyAsync(renderer, second);
            Assert.True(frame.CacheEvictions > 0);
            Assert.Equal(1, frame.CachedAssets);
            Assert.InRange(frame.CpuResidentBytes, 1, cpuLimit);
            Assert.InRange(frame.ResidentBytes, 1, gpuLimit);
            long builds = frame.PreparationBuilds;
            await renderer.RenderAsync(new([]));
            frame = await ReadyAsync(renderer, first);
            Assert.True(frame.PreparationBuilds > builds);
        }
    }

    /// <summary>Invisible in-flight preparation resumes instead of being cancelled when the tile returns.</summary>
    /// <returns>The retained task and publication checks.</returns>
    [MapGpuFact]
    [Trait("Execution", "Gpu")]
    public async Task InFlightAssetsSurviveLeavingTheVisibleSetAsync()
    {
        using var device = WgpuDevice.Create();
        using var renderer = new ProgressiveFillRenderer2D(device, SmallTarget(), preparationMilliseconds: .01, publicationsPerFrame: 1);
        DrawList2D drawing = CacheDrawing("tile", Vector2.Zero, FillExperimentScenes2D.Hole(false), 5);
        ProgressiveFillFrame2D frame = await renderer.RenderAsync(drawing);
        Assert.Equal(1, frame.CachedPreparingAssets);
        long builds = frame.PreparationBuilds;
        frame = await renderer.RenderAsync(new([]));
        Assert.True(frame.Complete);
        Assert.Equal(0, frame.DiscardedGroups);
        frame = await ReadyAsync(renderer, drawing);
        Assert.Equal(builds, frame.PreparationBuilds);
        Assert.Equal(0, frame.DiscardedGroups);
    }

    /// <summary>Reprojecting a deferred tile outside the target must not record an empty scissor.</summary>
    /// <returns>The offscreen and returning-view GPU checks.</returns>
    [MapGpuFact]
    [Trait("Execution", "Gpu")]
    public async Task OffscreenDeferredGroupsCanReturnWithoutCrashingAsync()
    {
        using var device = WgpuDevice.Create();
        var target = new DrawingTargetInfo2D { Description = new() { Width = 160, Height = 128, Format = TextureFormat.Rgba8Srgb, Usage = TextureUsage.RenderAttachment } };
        using var progressive = new ProgressiveFillRenderer2D(device, target, preparationMilliseconds: 1, publicationsPerFrame: 1);
        DrawList2D initial = Drawing(Vector2.Zero, false);
        ProgressiveFillFrame2D frame = await progressive.RenderAsync(initial);
        for (int attempt = 0; !frame.Complete && attempt < 500; attempt++)
        {
            frame = await progressive.RenderAsync(initial);
        }

        Assert.True(frame.Complete);
        byte[] expected = (await progressive.RenderAsync(initial, true)).Pixels;
        Vector2[] outside = [new(4096, 2048), new(-4096, -2048), new(160, 0), new(-160, 0), new(0, 128), new(0, -128)];
        for (int index = 0; index < 24; index++)
        {
            Vector2 offset = outside[index % outside.Length];
            frame = await progressive.RenderAsync(Drawing(offset, true), true);
            Assert.Null(frame.Error);
            Assert.Equal(0, frame.VisibleGroups);
            Assert.Equal(0, frame.FallbackGroups);
            Assert.All(frame.Pixels.Where((_, at) => at % 4 != 3), channel => Assert.Equal(0, channel));
            frame = await progressive.RenderAsync(initial, true);
            Assert.True(frame.Complete);
            Assert.Equal(expected, frame.Pixels);
        }

        DrawList2D Drawing(Vector2 offset, bool deferred)
        {
            var canvas = new Canvas2D();
            canvas.Begin();
            canvas.ClipRect(new(offset.X, offset.Y, 160, 128));
            canvas.SetPreparationGroup("moving-tile", Matrix3x2.CreateTranslation(offset));
            if (deferred)
            {
                canvas.DeferPreparationGroup();
            }
            else
            {
                Path2D hole = FillExperimentScenes2D.Hole(false);
                canvas.FillPath(hole, new SRgba<float>(0, 1, 0, 1));
                canvas.StrokePath(hole, new SRgba<float>(1, 1, 1, 1), new() { Width = 2 });
            }

            return canvas.End();
        }
    }

    /// <summary>Independent units become visible over multiple frames and converge to the exact ordered result.</summary>
    /// <returns>Actual GPU comparisons before and after a view update.</returns>
    [MapGpuFact]
    [Trait("Execution", "Gpu")]
    public async Task ProgressiveGroupsConvergeAndReprojectAsync()
    {
        using var device = WgpuDevice.Create();
        var target = new DrawingTargetInfo2D { Description = new() { Width = 160, Height = 128, Format = TextureFormat.Rgba8Srgb, Usage = TextureUsage.RenderAttachment } };
        using var baseline = new FillMethodRenderer2D(device, target, FillMethod2D.GpuScanline);
        using var progressive = new ProgressiveFillRenderer2D(device, target, preparationMilliseconds: .1, publicationsPerFrame: 1);
        Path2D path = FillExperimentScenes2D.Hole(false);
        DrawList2D first = Drawing(Vector2.Zero);
        bool partial = false;
        ProgressiveFillFrame2D frame = await progressive.RenderAsync(first);
        for (int index = 0; !frame.Complete && index < 500; index++)
        {
            partial |= frame.VisibleGroups > 0 && frame.PendingGroups > 0;
            Assert.Null(frame.Error);
            frame = await progressive.RenderAsync(first);
        }

        Assert.True(frame.Complete);
        Assert.True(partial);
        Assert.Equal((await baseline.RenderAsync(first)).Pixels, (await progressive.RenderAsync(first, true)).Pixels);
        DrawList2D moved = Drawing(new(3.125f, -1.375f));
        frame = await progressive.RenderAsync(moved);
        Assert.True(frame.FallbackGroups > 0);
        Assert.Equal(3, frame.VisibleGroups);
        for (int index = 0; !frame.Complete && index < 500; index++)
        {
            Assert.Null(frame.Error);
            frame = await progressive.RenderAsync(moved);
        }

        Assert.True(frame.Complete);
        Assert.Equal((await baseline.RenderAsync(moved)).Pixels, (await progressive.RenderAsync(moved, true)).Pixels);

        var deferred = new Canvas2D();
        deferred.Begin();
        for (int index = 0; index < 3; index++)
        {
            deferred.SetPreparationGroup(index, Matrix3x2.CreateTranslation(9, 3));
            deferred.DeferPreparationGroup();
        }

        frame = await progressive.RenderAsync(deferred.End());
        Assert.Equal(3, frame.VisibleGroups);
        Assert.Equal(3, frame.FallbackGroups);
        Assert.Equal(3, frame.PendingGroups);
        Assert.False(frame.Complete);

        // Display removal retains paired CPU/GPU assets; only cache eviction or disposal releases them.
        await progressive.RenderAsync(Drawing(new(100, 100)));
        frame = await progressive.RenderAsync(new([]));
        Assert.True(frame.Complete);
        Assert.Equal(0, frame.VisibleGroups);
        Assert.True(frame.ResidentBytes > 0);
        Assert.True(frame.CpuResidentBytes > 0);
        Assert.True(frame.CachedAssets > 0);

        DrawList2D Drawing(Vector2 offset)
        {
            var canvas = new Canvas2D();
            canvas.Begin();
            for (int index = 0; index < 3; index++)
            {
                canvas.Save();
                canvas.SetPreparationGroup(index, Matrix3x2.CreateTranslation(offset));
                canvas.Translate(offset);
                canvas.FillPath(path, new SRgba<float>(index == 0 ? 1 : 0, index == 1 ? 1 : 0, index == 2 ? 1 : 0, .3f));
                canvas.StrokePath(path, new SRgba<float>(1, 1, 1, .2f), new() { Width = 2, Join = LineJoin2D.Round });
                canvas.Restore();
            }

            return canvas.End();
        }
    }

    private static DrawingTargetInfo2D SmallTarget() => new() { Description = new() { Width = 160, Height = 128, Format = TextureFormat.Rgba8Srgb, Usage = TextureUsage.RenderAttachment } };

    private static DrawList2D CacheDrawing(object key, Vector2 offset, Path2D path, int count = 1)
    {
        var canvas = new Canvas2D();
        canvas.Begin();
        canvas.ClipRect(new(0, 0, 160, 128));
        canvas.SetPreparationGroup(key, Matrix3x2.CreateTranslation(offset));
        canvas.Translate(offset);
        for (int index = 0; index < count; index++)
        {
            canvas.FillPath(path, new SRgba<float>(0, 1, 0, .75f));
            canvas.StrokePath(path, new SRgba<float>(1, 1, 1, .5f), new() { Width = 2 });
        }

        return canvas.End();
    }

    private static async Task<ProgressiveFillFrame2D> ReadyAsync(ProgressiveFillRenderer2D renderer, DrawList2D drawing)
    {
        ProgressiveFillFrame2D frame = await renderer.RenderAsync(drawing, true);
        for (int attempt = 0; !frame.Complete && attempt < 1000; attempt++)
        {
            Assert.Null(frame.Error);
            frame = await renderer.RenderAsync(drawing, true);
        }

        Assert.True(frame.Complete, frame.Error);
        return frame;
    }
}
