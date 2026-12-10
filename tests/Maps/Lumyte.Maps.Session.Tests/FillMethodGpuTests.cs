using System.Numerics;
using Lumyte.Graphics.Abstractions;
using Lumyte.Graphics.Drawing2D;
using Lumyte.Graphics.Wgpu;
using Lumyte.Mathematics.Colors;
using Xunit;

namespace Lumyte.Maps.Session.Tests;

/// <summary>Checks experimental fill paths against independent per-sample winding.</summary>
public sealed class FillMethodGpuTests
{
    /// <summary>Deferred curve analysis follows the original exact GPU path without dropping content.</summary>
    /// <returns>The actual GPU readback equality checks.</returns>
    [MapGpuFact]
    [Trait("Execution", "Gpu")]
    public async Task DeferredAnalysisMatchesDirectGpuPixelsAsync()
    {
        using var device = WgpuDevice.Create();
        var target = new DrawingTargetInfo2D { Description = new() { Width = 160, Height = 128, Format = TextureFormat.Rgba8Srgb, Usage = TextureUsage.RenderAttachment } };
        var canvas = new Canvas2D();
        canvas.Begin();
        canvas.ConcatTransform(Matrix3x2.CreateScale(.7f) * Matrix3x2.CreateTranslation(-150.375f, -70.125f));
        canvas.FillPath(FillExperimentScenes2D.Curves(), new SRgba<float>(.3f, .6f, 1, .5f), FillRule2D.EvenOdd);
        DrawList2D direct = canvas.End();
        PrecomputedDrawingContent2D prepared = DrawingContentCompiler2D.Precompute(direct, new() { MaxCpuBytes = 4096, ExpectedMaximumPhysicalScale = 4, AllowDeferredGeometry = true });
        Assert.Equal(1, prepared.DeferredPathCount);
        canvas.Begin();
        canvas.DrawContent(prepared);
        using var baseline = new FillMethodRenderer2D(device, target, FillMethod2D.GpuScanline);
        using var actual = new FillMethodRenderer2D(device, target, FillMethod2D.GpuScanline);
        Assert.Equal((await baseline.RenderAsync(direct)).Pixels, (await actual.RenderAsync(canvas.End())).Pixels);
    }

    /// <summary>Live presentation writes the borrowed GPU target without a readback or stale attachment.</summary>
    /// <returns>Readback comparisons across repeated borrowed and owned targets.</returns>
    [MapGpuFact]
    [Trait("Execution", "Gpu")]
    public async Task GpuScanlineDrawsIntoBorrowedLiveTargetAsync()
    {
        using var device = WgpuDevice.Create();
        var description = new TextureDesc { Width = 160, Height = 128, Format = TextureFormat.Rgba8Srgb, Usage = TextureUsage.RenderAttachment | TextureUsage.CopySource };
        using var renderer = new FillMethodRenderer2D(device, new() { Description = description }, FillMethod2D.GpuScanline);
        var canvas = new Canvas2D();
        canvas.Begin();
        canvas.FillPath(FillExperimentScenes2D.Hole(false), new SRgba<float>(0, 0, 1, .5f));
        canvas.DrawLine(new(8, 32), new(145, 32), new SRgba<float>(1, 1, 1, 1), new() { Width = 4 });
        DrawList2D source = canvas.End();
        byte[] expected = (await renderer.RenderAsync(source)).Pixels;
        using IGraphicsTexture texture = device.CreateTexture(description);
        using IGraphicsTextureView view = texture.CreateView();
        uint alignment = device.GetTextureCopyLayout(description.Format).BytesPerRowAlignment;
        uint pitch = (((description.Width * 4) + alignment - 1) / alignment) * alignment;
        using IGraphicsBuffer<byte> readback = device.CreateBuffer<byte>(new() { Count = pitch * description.Height, Usage = BufferUsage.CopyDestination, Memory = MemoryPreference.Readback });
        var color = new BarrierScope(PipelineStage.ColorOutput, ResourceAccess.ColorRead | ResourceAccess.ColorWrite);
        var copy = new BarrierScope(PipelineStage.Copy, ResourceAccess.CopyRead);
        for (int frame = 0; frame < 2; frame++)
        {
            FillMethodFrame2D result = await renderer.RenderToTargetAsync(source, view, new() { Texture = texture, Range = new(0, 1, 0, 1), BeforeState = frame == 0 ? TextureState.Undefined : TextureState.CopySource, AfterState = TextureState.ColorAttachment, Before = frame == 0 ? default : copy, After = color }, new(0, 0, 0, 1));
            Assert.Empty(result.Pixels);
            using IGraphicsCommandBuffer commands = device.CreateCommandBuffer(new());
            commands.Barrier(new TextureBarrierDesc { Texture = texture, Range = new(0, 1, 0, 1), BeforeState = TextureState.ColorAttachment, AfterState = TextureState.CopySource, Before = color, After = copy });
            commands.CopyTextureToBuffer(new() { Texture = texture, Width = description.Width, Height = description.Height }, new() { Buffer = readback.SliceElements(0, readback.Count), BytesPerRow = pitch, RowsPerImage = description.Height });
            commands.Barrier(new BufferBarrierDesc<byte> { Buffer = readback.SliceElements(0, readback.Count), Before = new(PipelineStage.Copy, ResourceAccess.CopyWrite), After = new(PipelineStage.Host, ResourceAccess.HostRead) });
            commands.Finish();
            using IGraphicsSubmission submission = device.Queue.Submit([commands]);
            await submission.WaitAsync();
            await readback.MapAsync();
            byte[] padded = new byte[readback.Count];
            readback.CopyTo(padded);
            readback.Unmap();
            for (int row = 0; row < description.Height; row++)
            {
                Assert.True(expected.AsSpan(row * (int)description.Width * 4, (int)description.Width * 4).SequenceEqual(padded.AsSpan(row * (int)pitch, (int)description.Width * 4)), $"frame {frame}, row {row}");
            }

            Assert.Equal(expected, (await renderer.RenderAsync(source)).Pixels);
        }
    }

    /// <summary>All fill backends consume ordered nested references without losing child commands.</summary>
    /// <returns>GPU comparisons against separately recorded direct content.</returns>
    [MapGpuFact]
    [Trait("Execution", "Gpu")]
    public async Task PrecomputedReferencesMatchDirectFillInputsAsync()
    {
        using var device = WgpuDevice.Create();
        var target = new DrawingTargetInfo2D { Description = new() { Width = 160, Height = 128, Format = TextureFormat.Rgba8Srgb, Usage = TextureUsage.RenderAttachment } };
        Path2D[] paths = [FillExperimentScenes2D.Hole(false), FillExperimentScenes2D.Star(), FillExperimentScenes2D.Curves()];
        Matrix3x2[] transforms = [Matrix3x2.CreateTranslation(8.375f, 5.125f), Matrix3x2.CreateScale(.9f) * Matrix3x2.CreateTranslation(8.25f, -125.125f), Matrix3x2.CreateScale(.7f) * Matrix3x2.CreateTranslation(-150.375f, -70.125f)];
        var direct = new Canvas2D();
        var references = new Canvas2D();
        direct.Begin();
        references.Begin();
        direct.ClipRect(new(4.25f, 3.5f, 148.125f, 119.25f));
        references.ClipRect(new(4.25f, 3.5f, 148.125f, 119.25f));
        for (int index = 0; index < paths.Length; index++)
        {
            var color = new SRgba<float>(index == 0 ? 1 : 0, index == 1 ? 1 : 0, index == 2 ? 1 : 0, .5f);
            var child = new Canvas2D();
            child.Begin();
            child.FillPath(paths[index], color, FillRule2D.EvenOdd);
            PrecomputedDrawingContent2D prepared = DrawingContentCompiler2D.Precompute(child.End(), new() { ExpectedMaximumPhysicalScale = 4 });
            child.Begin();
            child.DrawContent(prepared, transforms[index]);
            references.DrawContent(child.End());
            direct.Save();
            direct.ConcatTransform(transforms[index]);
            direct.FillPath(paths[index], color, FillRule2D.EvenOdd);
            direct.Restore();
        }

        DrawList2D source = references.End();
        using var baseline = new FillMethodRenderer2D(device, target, FillMethod2D.CpuScanline);
        byte[] expected = (await baseline.RenderAsync(direct.End())).Pixels;
        foreach (FillMethod2D method in Enum.GetValues<FillMethod2D>())
        {
            using var renderer = new FillMethodRenderer2D(device, target, method);
            foreach (int repeat in new[] { 0, 1 })
            {
                byte[] pixels = (await renderer.RenderAsync(source)).Pixels;
                for (int channel = 0; channel < pixels.Length; channel++)
                {
                    Assert.True(Math.Abs(Linear(pixels[channel]) - Linear(expected[channel])) <= (1.0 / 16) + .009, $"{method}/{repeat} channel {channel}");
                }
            }
        }
    }

    /// <summary>Holes, orientation, self intersections and direct curves obey both fill rules.</summary>
    /// <returns>Actual GPU readback and comparisons.</returns>
    [MapGpuFact]
    [Trait("Execution", "Gpu")]
    public async Task FillRulesMatchIndependentWindingAsync()
    {
        using var device = WgpuDevice.Create();
        var target = new DrawingTargetInfo2D { Description = new() { Width = 160, Height = 128, Format = TextureFormat.Rgba8Srgb, Usage = TextureUsage.RenderAttachment } };
        foreach (FillMethod2D method in Enum.GetValues<FillMethod2D>())
        {
            using var renderer = new FillMethodRenderer2D(device, target, method);
            foreach ((Path2D path, Matrix3x2 transform) in new[]
            {
                (FillExperimentScenes2D.Hole(false), Matrix3x2.CreateTranslation(8.375f, 5.125f)),
                (FillExperimentScenes2D.Hole(true), Matrix3x2.CreateScale(-0.9f, 0.8f) * Matrix3x2.CreateTranslation(125.25f, 10.5f)),
                (FillExperimentScenes2D.Star(), Matrix3x2.CreateScale(0.9f) * Matrix3x2.CreateTranslation(8.25f, -125.125f)),
                (FillExperimentScenes2D.Curves(), Matrix3x2.CreateScale(0.7f) * Matrix3x2.CreateTranslation(-150.375f, -70.125f)),
            })
            {
                foreach (FillRule2D rule in Enum.GetValues<FillRule2D>())
                {
                    var canvas = new Canvas2D();
                    canvas.Begin();
                    canvas.ClipRect(new(4.25f, 3.5f, 148.125f, 119.25f));
                    canvas.ConcatTransform(transform);
                    canvas.FillPath(path, new SRgba<float>(1, 1, 1, 1), rule);
                    FillMethodFrame2D actual = await renderer.RenderAsync(canvas.End());
                    Vector4[] edges = FillExperimentGeometry2D.Edges(path, transform, precision: 64);
                    for (int y = 0; y < 128; y++)
                    {
                        for (int x = 0; x < 160; x++)
                        {
                            int hits = 0;
                            for (int sample = 0; sample < 16; sample++)
                            {
                                double px = x + (((sample % 4) + 0.5) / 4), py = y + (((sample / 4) + 0.5) / 4);
                                if (px >= 4.25 && px < 152.375 && py >= 3.5 && py < 122.75 && Inside(edges, px, py, rule))
                                {
                                    hits++;
                                }
                            }

                            double value = Linear(actual.Pixels[((y * 160) + x) * 4]);
                            Assert.True(Math.Abs(value - (hits / 16.0)) <= (1.0 / 16) + 0.009, $"{method}/{rule}/{path.Segments.Count}/{transform} pixel {x},{y}: {value} vs {hits}/16");
                        }
                    }
                }
            }
        }
    }

    /// <summary>Fill/patch interleaving preserves translucent painter order while panning and zooming.</summary>
    /// <returns>Actual mixed-scene GPU comparisons.</returns>
    [MapGpuFact]
    [Trait("Execution", "Gpu")]
    public async Task MixedPainterOrderSurvivesTransformsAsync()
    {
        using var device = WgpuDevice.Create();
        var target = new DrawingTargetInfo2D { Description = new() { Width = 320, Height = 240, Format = TextureFormat.Rgba8Srgb, Usage = TextureUsage.RenderAttachment } };
        DrawList2D[] sources = [FillExperimentScenes2D.Create(320, 240, Vector2.Zero), FillExperimentScenes2D.Create(320, 240, new(31.375f, -16.125f), 1.17f), FillExperimentScenes2D.Create(320, 240, new(-170.25f, 80.125f), 0.73f)];
        using var baseline = new FillMethodRenderer2D(device, target, FillMethod2D.CpuScanline);
        var expected = new List<byte[]>();
        foreach (DrawList2D source in sources)
        {
            expected.Add((await baseline.RenderAsync(source)).Pixels);
        }

        foreach (FillMethod2D method in Enum.GetValues<FillMethod2D>())
        {
            using var renderer = new FillMethodRenderer2D(device, target, method);
            foreach (int index in new[] { 0, 0, 1, 2, 0 })
            {
                byte[] pixels = (await renderer.RenderAsync(sources[index])).Pixels;
                for (int channel = 0; channel < pixels.Length; channel++)
                {
                    Assert.True(Math.Abs(Linear(pixels[channel]) - Linear(expected[index][channel])) <= (1.0 / 16) + 0.009, $"{method}/{index} channel {channel}");
                }
            }
        }
    }

    /// <summary>Placement updates preserve painter order, metric width, clipping and style invalidation.</summary>
    /// <returns>Exact GPU pixels compared with resolving every command again.</returns>
    [MapGpuFact]
    [Trait("Execution", "Gpu")]
    public async Task StrokePlacementsMatchResolvedCommandsAsync()
    {
        using var device = WgpuDevice.Create();
        var target = new DrawingTargetInfo2D { Description = new() { Width = 160, Height = 120, Format = TextureFormat.Rgba8Srgb, Usage = TextureUsage.RenderAttachment } };
        using var actual = new FillMethodRenderer2D(device, target, FillMethod2D.GpuScanline);
        using var reference = new FillMethodRenderer2D(device, target, FillMethod2D.GpuScanline, retainRowPlans: false, retainStrokePlacements: false);
        var path = new PathBuilder2D();
        path.MoveTo(new(5, 5));
        path.LineTo(new(60, 45));
        path.LineTo(new(100, 15));
        Path2D line = path.Build();
        DrawList2D? previous = null;
        byte[]? previousPixels = null;
        for (int frame = 0; frame < 7; frame++)
        {
            var child = new Canvas2D();
            child.Begin();
            child.StrokePath(line, new SRgba<float>(frame % 2, .5f, 1, .5f), new() { Width = frame == 3 ? 8 : 4, MetricSpace = StrokeMetricSpace2D.ContentParent, Join = LineJoin2D.Round });
            var canvas = new Canvas2D();
            canvas.Begin();
            canvas.ClipRect(new(2.125f + frame, 1.375f, 130, 100));
            canvas.DrawContent(child.End(), Matrix3x2.CreateScale(frame == 4 ? new Vector2(1.25f, .75f) : new Vector2(1.25f)) * Matrix3x2.CreateTranslation(frame * 2.375f, -frame * 1.125f));
            canvas.FillPath(line, new SRgba<float>(1, .25f, 0, .25f));
            DrawList2D source = canvas.End();
            if (frame == 4)
            {
                // The experimental stroke backend already rejects transformed paint on this fallback.
                await Assert.ThrowsAsync<NotSupportedException>(() => actual.RenderAsync(source));
                await Assert.ThrowsAsync<NotSupportedException>(() => reference.RenderAsync(source));
                Assert.Equal(previousPixels, (await actual.RenderAsync(previous!)).Pixels);
                Assert.Equal(previousPixels, (await reference.RenderAsync(previous!)).Pixels);
                continue;
            }

            FillMethodFrame2D result = await actual.RenderAsync(source);
            Assert.Equal((await reference.RenderAsync(source)).Pixels, result.Pixels);
            previous = source;
            previousPixels = result.Pixels;
            if (frame is 1 or 2 or 6)
            {
                Assert.Equal(1, result.Preparation.StrokePlacementHits);
            }
        }
    }

    /// <summary>Small curves remain stable near large pixel coordinates, and stencil fans cannot leak outside their cover bounds.</summary>
    /// <returns>Actual readbacks after repeatedly reusing the same scratch storage.</returns>
    [MapGpuFact]
    [Trait("Execution", "Gpu")]
    public async Task SmallCurvesAndStencilScratchRemainStableAsync()
    {
        using var device = WgpuDevice.Create();
        var target = new DrawingTargetInfo2D { Description = new() { Width = 160, Height = 1152, Format = TextureFormat.Rgba8Srgb, Usage = TextureUsage.RenderAttachment } };
        Path2D path = FillExperimentScenes2D.Curves();
        var canvas = new Canvas2D();
        canvas.Begin();
        for (int index = 0; index < 24; index++)
        {
            canvas.Save();
            canvas.ConcatTransform(Matrix3x2.CreateScale(0.045f) * Matrix3x2.CreateTranslation(-5.125f + ((index % 8) * 17.375f), 1078.375f + ((index / 8) * 15.125f)));
            canvas.FillPath(path, new SRgba<float>(1, 1, 1, 1), index % 2 == 0 ? FillRule2D.EvenOdd : FillRule2D.NonZero);
            canvas.Restore();
        }

        DrawList2D source = canvas.End();
        using var baseline = new FillMethodRenderer2D(device, target, FillMethod2D.CpuScanline);
        byte[] expected = (await baseline.RenderAsync(source)).Pixels;
        foreach (FillMethod2D method in Enum.GetValues<FillMethod2D>())
        {
            using var renderer = new FillMethodRenderer2D(device, target, method);
            for (int frame = 0; frame < 2; frame++)
            {
                byte[] pixels = (await renderer.RenderAsync(source)).Pixels;
                for (int channel = 0; channel < pixels.Length; channel++)
                {
                    Assert.True(Math.Abs(Linear(pixels[channel]) - Linear(expected[channel])) <= (1.0 / 16) + 0.009, $"{method}/{frame} channel {channel}");
                }
            }
        }
    }

    /// <summary>GPU sorting crosses workgroup-size boundaries and includes crossings left of the clip.</summary>
    /// <returns>Exact GPU comparisons for up to 2048 crossings in a physical row.</returns>
    [MapGpuFact]
    [Trait("Execution", "Gpu")]
    public async Task GpuScanlineSortsLargeRowsAndClipsSpansAsync()
    {
        using var device = WgpuDevice.Create();
        var target = new DrawingTargetInfo2D { Description = new() { Width = 160, Height = 48, Format = TextureFormat.Rgba8Srgb, Usage = TextureUsage.RenderAttachment } };
        using var baseline = new FillMethodRenderer2D(device, target, FillMethod2D.CpuScanline);
        using var renderer = new FillMethodRenderer2D(device, target, FillMethod2D.GpuScanline);
        foreach ((int rectangles, bool overlap) in new[] { (2, false), (130, false), (1024, false), (512, true) })
        {
            foreach (FillRule2D rule in Enum.GetValues<FillRule2D>())
            {
                DrawList2D source = DenseRows(rectangles, rule, overlap);
                byte[] expected = (await baseline.RenderAsync(source)).Pixels;
                Assert.Equal(expected, (await renderer.RenderAsync(source)).Pixels);
                Assert.True(renderer.Candidates > 0);
                Assert.Equal(expected, (await renderer.RenderAsync(source)).Pixels);
            }
        }

        await Assert.ThrowsAsync<NotSupportedException>(() => renderer.RenderAsync(DenseRows(1025, FillRule2D.NonZero)));
    }

    /// <summary>Small rotated strokes use a local stencil fan origin at large screen coordinates.</summary>
    /// <returns>Actual per-sample comparisons of glyph-like thin contours.</returns>
    [MapGpuFact]
    [Trait("Execution", "Gpu")]
    public async Task RotatedThinContoursUseStableLocalFansAsync()
    {
        using var device = WgpuDevice.Create();
        var target = new DrawingTargetInfo2D { Description = new() { Width = 1536, Height = 1152, Format = TextureFormat.Rgba8Srgb, Usage = TextureUsage.RenderAttachment } };
        var path = new PathBuilder2D();
        for (int index = 0; index < 6; index++)
        {
            Rectangle(index * 2, 0, 0.1875f, 14);
            Rectangle(0, index * 2, 14, 0.1875f);
        }

        var canvas = new Canvas2D();
        canvas.Begin();
        canvas.ConcatTransform(Matrix3x2.CreateRotation(0.17320508f) * Matrix3x2.CreateTranslation(1450.125f, 1040.375f));
        canvas.FillPath(path.Build(), new SRgba<float>(1, 1, 1, 1));
        DrawList2D source = canvas.End();
        using var baseline = new FillMethodRenderer2D(device, target, FillMethod2D.CpuScanline);
        byte[] expected = (await baseline.RenderAsync(source)).Pixels;
        foreach (FillMethod2D method in Enum.GetValues<FillMethod2D>())
        {
            using var renderer = new FillMethodRenderer2D(device, target, method);
            byte[] pixels = (await renderer.RenderAsync(source)).Pixels;
            for (int channel = 0; channel < pixels.Length; channel++)
            {
                Assert.True(Math.Abs(Linear(pixels[channel]) - Linear(expected[channel])) <= (1.0 / 16) + 0.009, $"{method} channel {channel}");
            }
        }

        void Rectangle(float x, float y, float width, float height)
        {
            path.MoveTo(new(x, y));
            path.LineTo(new(x + width, y));
            path.LineTo(new(x + width, y + height));
            path.LineTo(new(x, y + height));
            path.Close();
        }
    }

    /// <summary>Atlas rollover and invisible metadata gaps preserve translucent painter order.</summary>
    /// <returns>Actual GPU comparisons across multiple atlas pages.</returns>
    [MapGpuFact]
    [Trait("Execution", "Gpu")]
    public async Task GpuScanlineAtlasRolloverPreservesPainterOrderAsync()
    {
        using var device = WgpuDevice.Create();
        var target = new DrawingTargetInfo2D { Description = new() { Width = 1024, Height = 1024, Format = TextureFormat.Rgba8Srgb, Usage = TextureUsage.RenderAttachment } };
        var canvas = new Canvas2D();
        canvas.Begin();
        for (int index = 0; index < 9; index++)
        {
            var path = new PathBuilder2D();
            path.MoveTo(new(0.125f, 0.375f));
            path.LineTo(new(1023.875f, 0.375f));
            path.LineTo(new(1023.875f, 1023.625f));
            path.LineTo(new(0.125f, 1023.625f));
            path.Close();
            canvas.FillPath(path.Build(), new SRgba<float>(index % 2, (index + 1) % 2, 0.25f, 0.25f));
            canvas.Save();
            canvas.ConcatTransform(Matrix3x2.CreateTranslation(2048, 0));
            canvas.FillPath(path.Build(), new SRgba<float>(1, 1, 1, 1));
            canvas.Restore();
        }

        DrawList2D source = canvas.End();
        using var reference = new FillMethodRenderer2D(device, target, FillMethod2D.GpuScanline, batchScanline: false, retainRowPlans: true);
        byte[] expected = (await reference.RenderAsync(source)).Pixels;
        using var batched = new FillMethodRenderer2D(device, target, FillMethod2D.GpuScanline, retainRowPlans: true);
        for (int frame = 0; frame < 2; frame++)
        {
            byte[] actual = (await batched.RenderAsync(source)).Pixels;
            Assert.Equal(expected, actual);
        }
    }

    /// <summary>Fractional translations reuse geometry while scale, clipping and visibility remain correct.</summary>
    /// <returns>Independent CPU coverage comparisons and actual geometry transfer accounting.</returns>
    [MapGpuFact]
    [Trait("Execution", "Gpu")]
    public async Task GpuScanlineRetainsGeometryAcrossFractionalMotionAsync()
    {
        using var device = WgpuDevice.Create();
        var target = new DrawingTargetInfo2D { Description = new() { Width = 320, Height = 240, Format = TextureFormat.Rgba8Srgb, Usage = TextureUsage.RenderAttachment } };
        Path2D path = FillExperimentScenes2D.Curves();
        using var retained = new FillMethodRenderer2D(device, target, FillMethod2D.GpuScanline, retainRowPlans: true);
        using var directRows = new FillMethodRenderer2D(device, target, FillMethod2D.GpuScanline, retainRowPlans: false);
        using var reference = new FillMethodRenderer2D(device, target, FillMethod2D.CpuScanline);
        Matrix3x2[] transforms =
        [
            Matrix3x2.CreateScale(0.65f) * Matrix3x2.CreateTranslation(-125.375f, -65.125f),
            Matrix3x2.CreateScale(0.65f) * Matrix3x2.CreateTranslation(-124.875f, -66.625f),
            Matrix3x2.CreateScale(0.65f) * Matrix3x2.CreateTranslation(-800, 500),
            Matrix3x2.CreateScale(0.65f) * Matrix3x2.CreateTranslation(-120.125f, -60.875f),
            Matrix3x2.CreateScale(-0.72f, 0.72f) * Matrix3x2.CreateTranslation(300.375f, -90.125f),
        ];
        for (int index = 0; index < transforms.Length; index++)
        {
            var canvas = new Canvas2D();
            canvas.Begin();
            canvas.ClipRect(new(5.125f + index, 4.375f, 300.5f - index, 220.125f));
            canvas.ConcatTransform(transforms[index]);
            canvas.FillPath(new Path2D(path.Segments), new SRgba<float>(0.5f, 0.75f, 1, 0.625f), index % 2 == 0 ? FillRule2D.EvenOdd : FillRule2D.NonZero);
            DrawList2D source = canvas.End();
            byte[] expected = (await reference.RenderAsync(source)).Pixels;
            FillMethodFrame2D actual = await retained.RenderAsync(source);
            FillMethodFrame2D direct = await directRows.RenderAsync(source);
            Assert.Equal(direct.Pixels, actual.Pixels);
            if (index == 1)
            {
                Assert.True(actual.Preparation.RowPlanHits > 0);
                Assert.True(actual.Preparation.FrameUploadBytes < direct.Preparation.FrameUploadBytes);
            }

            for (int channel = 0; channel < expected.Length; channel++)
            {
                Assert.True(Math.Abs(Linear(actual.Pixels[channel]) - Linear(expected[channel])) <= (1.0 / 16) + 0.009, $"frame {index}, channel {channel}");
            }

            Assert.Equal(index == 0 || index == 4 ? 1 : 0, actual.Preparation.GeometryBuilds);
            if (index is 1 or 2 or 3)
            {
                Assert.Equal(0, actual.Preparation.GeometryUploadBytes);
                Assert.Equal(1, actual.Preparation.GeometryHits);
            }
        }
    }

    /// <summary>A conservative retained row may exceed the sorting limit while exact rows remain supported.</summary>
    /// <returns>GPU readback checked against the CPU winding reference.</returns>
    [MapGpuFact]
    [Trait("Execution", "Gpu")]
    public async Task GpuScanlineFallsBackForDenseConservativeRowsAsync()
    {
        var path = new PathBuilder2D();
        for (int band = 0; band < 2; band++)
        {
            for (int index = 0; index < 1024; index++)
            {
                float x = 10.125f + (index * 0.01f), y = 8.125f + (band * 1.25f);
                path.MoveTo(new(x, y));
                path.LineTo(new(x + 0.5f, y));
                path.LineTo(new(x + 0.5f, y + 0.5f));
                path.LineTo(new(x, y + 0.5f));
                path.Close();
            }
        }

        var canvas = new Canvas2D();
        canvas.Begin();
        canvas.FillPath(path.Build(), new SRgba<float>(1, 1, 1, 1));
        DrawList2D source = canvas.End();
        using var device = WgpuDevice.Create();
        var target = new DrawingTargetInfo2D { Description = new() { Width = 64, Height = 32, Format = TextureFormat.Rgba8Srgb, Usage = TextureUsage.RenderAttachment } };
        using var baseline = new FillMethodRenderer2D(device, target, FillMethod2D.CpuScanline);
        using var retained = new FillMethodRenderer2D(device, target, FillMethod2D.GpuScanline, retainRowPlans: true);
        byte[] expected = (await baseline.RenderAsync(source)).Pixels;
        Assert.Equal(expected, (await retained.RenderAsync(source)).Pixels);
    }

    private static DrawList2D DenseRows(int rectangles, FillRule2D rule, bool overlap = false)
    {
        var path = new PathBuilder2D();
        for (int index = 0; index < rectangles; index++)
        {
            float x = overlap ? 12.125f : (rectangles == 2 ? 12.125f : rectangles == 130 ? 0.125f : -32.125f) + (index * 0.125f);
            path.MoveTo(new(x, 4.25f));
            path.LineTo(new(x + 0.09375f, 4.25f));
            path.LineTo(new(x + 0.09375f, 40.75f));
            path.LineTo(new(x, 40.75f));
            path.Close();
        }

        var canvas = new Canvas2D();
        canvas.Begin();
        canvas.ClipRect(new(7.375f, 8.5f, 136.25f, 32));
        canvas.FillPath(path.Build(), new SRgba<float>(1, 1, 1, 1), rule);
        return canvas.End();
    }

    private static bool Inside(Vector4[] edges, double x, double y, FillRule2D rule)
    {
        int winding = 0;
        foreach (Vector4 edge in edges)
        {
            if (((edge.Y <= y && edge.W > y) || (edge.W <= y && edge.Y > y)) && edge.X + ((y - edge.Y) * (edge.Z - edge.X) / (edge.W - edge.Y)) > x)
            {
                winding += edge.W > edge.Y ? 1 : -1;
            }
        }

        return rule == FillRule2D.EvenOdd ? (winding & 1) != 0 : winding != 0;
    }

    private static double Linear(byte value)
    {
        double channel = value / 255.0;
        return channel <= 0.04045 ? channel / 12.92 : Math.Pow((channel + 0.055) / 1.055, 2.4);
    }
}
