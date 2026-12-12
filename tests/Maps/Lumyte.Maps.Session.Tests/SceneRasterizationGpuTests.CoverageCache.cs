using System.Numerics;
using System.Text.Json;
using Lumyte.Graphics.Abstractions;
using Lumyte.Graphics.Direct3D12;
using Lumyte.Graphics.Drawing2D;
using Lumyte.Graphics.Drawing2D.RenderGraph;
using Lumyte.Graphics.Pipelines;
using Lumyte.Graphics.Wgpu;
using Lumyte.Mathematics.Colors;
using Xunit;

namespace Lumyte.Maps.Session.Tests;

/// <summary>Checks persistent scanline masks against the original scratch renderer.</summary>
public sealed partial class SceneRasterizationGpuTests
{
    /// <summary>Completed masks preserve exact pixels through fractional placement, clipping and ordered strokes.</summary>
    /// <returns>The real-device comparisons and completed dispatch counters.</returns>
    [MapGpuFact]
    [Trait("Execution", "Gpu")]
    public async Task ScanlineCoverageCachePreservesPixelsAndInvalidatesAsync()
    {
        string diagnostic = Path.GetTempFileName();
        string? oldPath = Environment.GetEnvironmentVariable("LUMYTE_SCANLINE_CACHE_DIAGNOSTICS");
        try
        {
            Environment.SetEnvironmentVariable("LUMYTE_SCANLINE_CACHE_DIAGNOSTICS", diagnostic);
            foreach (bool direct in new[] { true, false }.Where(direct => !direct || OperatingSystem.IsWindows()))
            {
                using IDisposable owner = direct ? Direct3D12Device.Create(new() { EnableDebugLayer = true }) : WgpuDevice.Create();
                var device = (IGraphicDevice)owner;
                using var scene = new DrawingScene2D();
                TextureDesc description = new() { Width = 301, Height = 197, Format = TextureFormat.Rgba8Srgb, Usage = TextureUsage.RenderAttachment | TextureUsage.CopySource };
                var canvas = new Canvas2D();
                canvas.Begin();
                canvas.FillPath(CoverageBox(0, 0, 301, 197), new SRgba<float>(0.1f, 0.15f, 0.25f, 1));
                scene.Insert(scene.Root, 0, canvas.End());
                DrawingViewport2D viewport = scene.AddViewport(scene.Root, 1, new(7.25f, 5.5f, 286, 184));
                DrawingNodeId2D node = viewport.Insert(0, CoverageContent(0), new(0, 0, 256, 164));
                viewport.SetWorldOffset(node, new(3.25, 2.75));
                viewport.SetCamera(new(0, 0, 1.25));
                using var expectedResources = new DrawingPipelineResources2D(device);
                using var actualResources = new DrawingPipelineResources2D(device);
                await using var expectedSession = new GraphicsPipelineSession(device, new GraphicsSessionLayoutBuilder().Build(), new());
                await using var actualSession = new GraphicsPipelineSession(device, new GraphicsSessionLayoutBuilder().Build(), new());
                using DrawingRenderer2D expectedRenderer = new DrawingPipelineBuilder2D().Use(DrawingPipelineComponents2D.GpuScanline).Build(expectedSession);
                using DrawingRenderer2D actualRenderer = new DrawingPipelineBuilder2D().Use(DrawingPipelineComponents2D.CreateGpuScanline(64L * 1024 * 1024)).Build(actualSession);

                CoverageDiagnostic cold = await CompareAsync("cold");
                Assert.True(cold.ComputeBatches > 0 && cold.Dispatches > 0);
                Assert.InRange(cold.CachedStrokeBytes, 1, 2 * 1024 * 1024);
                Assert.True(cold.StrokeMaskPasses > 0);
                Assert.Equal(0, cold.StrokeMaskHits);
                Assert.Equal(0, cold.CacheHits);
                Assert.True(cold.CachedBatches > 1, "The stroke must split ordered fill batches.");
                Assert.InRange(cold.MaskBytes, 1, 2 * 1024 * 1024);
                CoverageDiagnostic hot = await CompareAsync("stationary");
                AssertHot(hot);
                Assert.Equal(cold.RetainedBytes, hot.RetainedBytes);
                viewport.SetCamera(new(8.375, 3.125, 1.25));
                CoverageDiagnostic panned = await CompareAsync("fractional pan");
                AssertHot(panned);
                Assert.Equal(cold.CachedStrokeBytes, panned.CachedStrokeBytes);
                Assert.Equal(cold.StrokeMaskPasses, panned.StrokeMaskHits);
                Assert.Equal(0, panned.StrokeMaskPasses);
                viewport.SetBounds(new(11.625f, 8.375f, 274.5f, 177.25f));
                AssertHot(await CompareAsync("viewport clip"));
                viewport.SetCamera(new(10000, 10000, 1.25));
                CoverageDiagnostic hidden = await CompareAsync("offscreen");
                Assert.Equal(hot.RetainedBytes, hidden.RetainedBytes);
                viewport.SetCamera(new(8.375, 3.125, 1.25));
                CoverageDiagnostic revisit = await CompareAsync("revisit");
                AssertHot(revisit);
                Assert.Equal(cold.StrokeMaskPasses, revisit.StrokeMaskHits);
                Assert.Equal(0, revisit.StrokeMaskPasses);

                viewport.SetCamera(new(5.25, 2.125, 1.75));
                Assert.True((await CompareAsync("prepared scale")).Dispatches > 0);
                AssertHot(await CompareAsync("prepared scale hot"));
                viewport.ReplaceContent(node, CoverageContent(0.1f), new(0, 0, 256, 164));
                CoverageDiagnostic replaced = await CompareAsync("content");
                Assert.True(replaced.Dispatches > 0);
                Assert.True(replaced.StrokeMaskPasses > 0);
                Assert.Equal(0, replaced.StrokeMaskHits);
                Path2D geometryClip = CoverageBox(6.375f, 8.125f, 238.625f, 152.875f);
                scene.SetClip(node, geometryClip);
                Assert.True((await CompareAsync("geometry clip")).Dispatches > 0);
                scene.SetClip(node, geometryClip, FillRule2D.EvenOdd);
                Assert.True((await CompareAsync("clip rule")).Dispatches > 0);
                scene.SetTransform(node, Matrix3x2.CreateScale(0.95f, 1));
                Assert.True((await CompareAsync("local geometry")).Dispatches > 0);
                AssertHot(await CompareAsync("local geometry hot"));
                long populated = (await CompareAsync("before remove")).RetainedBytes;
                viewport.Remove(node);
                CoverageDiagnostic removed = await CompareAsync("removed");
                Assert.True(removed.RetainedBytes < populated);
                Assert.Equal(0, removed.CachedStrokeBytes);
                Assert.Equal(1, removed.RetainedAssets);

                // A cache reservation smaller than one mask must use scratch,
                // with the same pixels and no accumulating optional allocation.
                using var fallbackResources = new DrawingPipelineResources2D(device);
                await using var fallbackSession = new GraphicsPipelineSession(device, new GraphicsSessionLayoutBuilder().Build(), new());
                using DrawingRenderer2D fallbackRenderer = new DrawingPipelineBuilder2D().Use(DrawingPipelineComponents2D.CreateGpuScanline(1)).Build(fallbackSession);
                for (int iteration = 0; iteration < 2; iteration++)
                {
                    using IGraphicsTexture target = device.CreateTexture(description);
                    byte[] fallback = await RenderAsync(device, fallbackSession, fallbackRenderer, fallbackResources, scene, target, description);
                    CoverageDiagnostic stats = LastCoverageDiagnostic(diagnostic);
                    Assert.Equal(0, stats.RetainedBytes);
                    Assert.Equal(0, stats.CacheHits);
                    Assert.True(stats.Dispatches > 0);
                    using IGraphicsTexture baseline = device.CreateTexture(description);
                    Assert.Equal(await RenderAsync(device, expectedSession, expectedRenderer, expectedResources, scene, baseline, description), fallback);
                }

                async Task<CoverageDiagnostic> CompareAsync(string stage)
                {
                    using IGraphicsTexture expectedTarget = device.CreateTexture(description);
                    byte[] expected = await RenderAsync(device, expectedSession, expectedRenderer, expectedResources, scene, expectedTarget, description);
                    using IGraphicsTexture actualTarget = device.CreateTexture(description);
                    byte[] actual = await RenderAsync(device, actualSession, actualRenderer, actualResources, scene, actualTarget, description);
                    int mismatch = Enumerable.Range(0, actual.Length).FirstOrDefault(index => actual[index] != expected[index], -1);
                    Assert.True(mismatch < 0, $"direct={direct}, stage={stage}, byte={mismatch}");
                    return LastCoverageDiagnostic(diagnostic);
                }
            }
        }
        finally
        {
            Environment.SetEnvironmentVariable("LUMYTE_SCANLINE_CACHE_DIAGNOSTICS", oldPath);
            File.Delete(diagnostic);
        }

        static void AssertHot(CoverageDiagnostic value)
        {
            Assert.True(value.CacheHits > 0);
            Assert.Equal(0, value.ComputeBatches);
            Assert.Equal(0, value.Dispatches);
        }
    }

    /// <summary>Resident pressure evicts cold CPU assets together with their masks and permits a correct revisit.</summary>
    /// <returns>The completed residency and pixel assertions.</returns>
    [MapGpuFact(requiresDirect3D12: true)]
    [Trait("Execution", "Gpu")]
    public async Task ScanlineCoverageCacheSharesAssetEvictionAsync()
    {
        string diagnostic = Path.GetTempFileName();
        string? oldPath = Environment.GetEnvironmentVariable("LUMYTE_SCANLINE_CACHE_DIAGNOSTICS");
        try
        {
            Environment.SetEnvironmentVariable("LUMYTE_SCANLINE_CACHE_DIAGNOSTICS", diagnostic);
            using var device = Direct3D12Device.Create(new() { EnableDebugLayer = true });
            using var resources = new DrawingPipelineResources2D(device);
            await using var session = new GraphicsPipelineSession(device, new GraphicsSessionLayoutBuilder().Build(), new() { MaxResidentBytes = 83L * 1024 * 1024 });
            using DrawingRenderer2D renderer = new DrawingPipelineBuilder2D().Use(DrawingPipelineComponents2D.CreateGpuScanline(64L * 1024 * 1024)).Build(session);
            using var scene = new DrawingScene2D();
            DrawingViewport2D viewport = scene.AddViewport(scene.Root, 0, new(0, 0, 256, 256));
            var canvas = new Canvas2D();
            canvas.Begin();
            canvas.FillPath(CoverageDenseBox(), new SRgba<float>(1, 0, 0, 1));
            DrawList2D content = canvas.End();
            for (int index = 0; index < 48; index++)
            {
                DrawingNodeId2D node = viewport.Insert(index, content, new(0, 0, 256, 256));
                viewport.SetWorldOffset(node, new(index * 512, 0));
            }

            TextureDesc description = new() { Width = 256, Height = 256, Format = TextureFormat.Rgba8Srgb, Usage = TextureUsage.RenderAttachment | TextureUsage.CopySource };
            CoverageDiagnostic last = default;
            for (int index = 0; index < 48; index++)
            {
                viewport.SetCamera(new(index * 512, 0, 1));
                last = await CheckAsync();
                Assert.InRange(last.RetainedBytes, 0, 64L * 1024 * 1024);
                Assert.Equal(last.CachedBatches * ((256L * 256 * 2) + 24), last.MaskBytes);
                Assert.InRange(last.CachedBatches, 0, last.RetainedAssets);
            }

            Assert.True(last.RetainedAssets < 48, "The small session budget must evict completed offscreen assets.");
            viewport.SetCamera(new(0, 0, 1));
            CoverageDiagnostic revisited = await CheckAsync();
            Assert.True(revisited.ComputeBatches > 0 && revisited.Dispatches > 0, "An evicted asset must regenerate coverage.");

            async Task<CoverageDiagnostic> CheckAsync()
            {
                using IGraphicsTexture target = device.CreateTexture(description);
                byte[] pixels = await RenderAsync(device, session, renderer, resources, scene, target, description);
                for (int index = 0; index < pixels.Length; index += 4)
                {
                    Assert.True(pixels[index] == 255 && pixels[index + 1] == 0 && pixels[index + 2] == 0 && pixels[index + 3] == 255, $"Eviction changed pixel {index / 4}.");
                }

                return LastCoverageDiagnostic(diagnostic);
            }
        }
        finally
        {
            Environment.SetEnvironmentVariable("LUMYTE_SCANLINE_CACHE_DIAGNOSTICS", oldPath);
            File.Delete(diagnostic);
        }
    }

    /// <summary>A recorded mask is reusable only after the owner acknowledges completed submission.</summary>
    /// <returns>The actual dispatch and pixel comparisons around completion.</returns>
    [MapGpuFact(requiresDirect3D12: true)]
    [Trait("Execution", "Gpu")]
    public async Task ScanlineCoverageCacheWaitsForCompletionAsync()
    {
        using var device = Direct3D12Device.Create(new() { EnableDebugLayer = true });
        TextureDesc description = new() { Width = 48, Height = 32, Format = TextureFormat.Rgba8Srgb, Usage = TextureUsage.RenderAttachment | TextureUsage.CopySource };
        using var renderer = new FillMethodRenderer2D(device, new() { Description = description, PixelScale = 1, LoadOp = AttachmentLoadOp.Load }, FillMethod2D.GpuScanline);
        var canvas = new Canvas2D();
        canvas.Begin();
        canvas.FillPath(CoverageBox(1.125f, 2.375f, 46.625f, 29.875f), new SRgba<float>(0.8f, 0.4f, 0.2f, 0.7f));
        await renderer.PrepareSceneAsync(canvas.End());
        renderer.EnableCoverageCache();
        byte[] first = await RecordAsync();
        Assert.True(renderer.CoverageDispatches > 0);
        Assert.Equal(first, await RecordAsync());
        Assert.Equal(0, renderer.CoverageCacheHits);
        Assert.True(renderer.CoverageDispatches > 0);
        renderer.CompleteSceneFrame();
        Assert.Equal(first, await RecordAsync());
        Assert.Equal(1, renderer.CoverageCacheHits);
        Assert.Equal(0, renderer.CoverageDispatches);

        async Task<byte[]> RecordAsync()
        {
            using IGraphicsTexture texture = device.CreateTexture(description);
            using IGraphicsTextureView view = texture.CreateView();
            using IGraphicsCommandBuffer commands = device.CreateCommandBuffer(new());
            commands.Barrier(new TextureBarrierDesc { Texture = texture, Range = new(0, 1, 0, 1), BeforeState = TextureState.Undefined, AfterState = TextureState.ColorAttachment, Before = default, After = new(PipelineStage.ColorOutput, ResourceAccess.ColorWrite) });
            IRenderEncoder clear = commands.BeginRenderPass(new() { ColorAttachments = [new() { View = view, LoadOp = AttachmentLoadOp.Clear, StoreOp = AttachmentStoreOp.Store }] });
            clear.End();
            await renderer.RecordPreparedAsync(commands, view, Matrix3x2.Identity);
            commands.Finish();
            using IGraphicsSubmission submission = device.Queue.Submit([commands]);
            await submission.WaitAsync();
            return await PixelsAsync(device, texture);
        }
    }

    /// <summary>Optional prior-frame masks cannot prevent mandatory preparation of new visible content.</summary>
    /// <returns>The constrained-budget baseline, retry and exact pixel comparisons.</returns>
    [MapGpuFact(requiresDirect3D12: true)]
    [Trait("Execution", "Gpu")]
    public async Task ScanlineCoverageCacheYieldsBudgetToVisibleAssetsAsync()
    {
        string diagnostic = Path.GetTempFileName();
        string? oldPath = Environment.GetEnvironmentVariable("LUMYTE_SCANLINE_CACHE_DIAGNOSTICS");
        try
        {
            Environment.SetEnvironmentVariable("LUMYTE_SCANLINE_CACHE_DIAGNOSTICS", diagnostic);
            using var device = Direct3D12Device.Create(new() { EnableDebugLayer = true });
            byte[] expected = await RenderAsync(0);
            byte[] actual = await RenderAsync(64L * 1024 * 1024);
            Assert.Equal(expected, actual);

            async Task<byte[]> RenderAsync(long cacheBytes)
            {
                using var resources = new DrawingPipelineResources2D(device);
                await using var session = new GraphicsPipelineSession(device, new GraphicsSessionLayoutBuilder().Build(), new() { MaxResidentBytes = 83L * 1024 * 1024 });
                using DrawingRenderer2D renderer = new DrawingPipelineBuilder2D().Use(DrawingPipelineComponents2D.CreateGpuScanline(cacheBytes)).Build(session);
                using var scene = new DrawingScene2D();
                DrawingViewport2D viewport = scene.AddViewport(scene.Root, 0, new(0, 0, 256, 256));
                viewport.Insert(0, Content(16, new(1, 0, 0, 1), dense: true), new(0, 0, 256, 256));
                TextureDesc description = new() { Width = 256, Height = 256, Format = TextureFormat.Rgba8Srgb, Usage = TextureUsage.RenderAttachment | TextureUsage.CopySource };
                using (IGraphicsTexture first = device.CreateTexture(description))
                {
                    await SceneRasterizationGpuTests.RenderAsync(device, session, renderer, resources, scene, first, description);
                    if (cacheBytes != 0)
                    {
                        Assert.True(LastCoverageDiagnostic(diagnostic).MaskBytes > 0);
                    }
                }

                // Both children remain visible. The new commands require more
                // mandatory preparation space than the remaining cached budget.
                viewport.Insert(1, Content(80, new(0, 1, 0, 1)), new(0, 0, 256, 256));
                using IGraphicsTexture second = device.CreateTexture(description);
                byte[] pixels = await SceneRasterizationGpuTests.RenderAsync(device, session, renderer, resources, scene, second, description);
                CoverageDiagnostic final = LastCoverageDiagnostic(diagnostic);
                Assert.Equal(2, final.RetainedAssets);
                if (cacheBytes != 0)
                {
                    using var report = JsonDocument.Parse(File.ReadLines(diagnostic).Last());
                    Assert.Equal(1, report.RootElement.GetProperty("admissionRetries").GetInt32());
                    Assert.Equal(0, final.RetainedBytes);
                }

                return pixels;
            }
        }
        finally
        {
            Environment.SetEnvironmentVariable("LUMYTE_SCANLINE_CACHE_DIAGNOSTICS", oldPath);
            File.Delete(diagnostic);
        }

        static DrawList2D Content(int count, SRgba<float> color, bool dense = false)
        {
            var canvas = new Canvas2D();
            Path2D box = dense ? CoverageDenseBox() : CoverageBox(0, 0, 256, 256);
            canvas.Begin();
            for (int index = 0; index < count; index++)
            {
                canvas.FillPath(box, color);
            }

            return canvas.End();
        }
    }

    private static CoverageDiagnostic LastCoverageDiagnostic(string path)
    {
        using var document = JsonDocument.Parse(File.ReadLines(path).Last());
        JsonElement root = document.RootElement;
        return new(root.GetProperty("cacheHits").GetInt32(), root.GetProperty("computeBatches").GetInt32(), root.GetProperty("dispatches").GetInt32(), root.GetProperty("retainedBytes").GetInt64(), root.GetProperty("maskBytes").GetInt64(), root.GetProperty("cachedBatches").GetInt32(), root.GetProperty("retainedAssets").GetInt32(), root.GetProperty("cachedStrokeBytes").GetInt64(), root.GetProperty("strokeMaskHits").GetInt32(), root.GetProperty("strokeMaskPasses").GetInt32());
    }

    private static DrawList2D CoverageContent(float tint)
    {
        var canvas = new Canvas2D();
        canvas.Begin();
        canvas.ClipRect(new(1.375f, 2.625f, 251.25f, 158.5f));
        var hole = new PathBuilder2D();
        AppendCoverageBox(hole, 4.125f, 4.375f, 251.875f, 158.625f);
        AppendCoverageBox(hole, 31.875f, 31.625f, 160.125f, 128.375f);
        canvas.FillPath(hole.Build(), new SRgba<float>(0.9f, 0.15f + tint, 0.1f, 0.65f), FillRule2D.EvenOdd);
        canvas.FillPath(CoverageBox(24.375f, 16.125f, 220.625f, 141.875f), new SRgba<float>(0.1f, 0.4f, 0.9f, 0.45f));
        var line = new PathBuilder2D();
        line.MoveTo(new(9.125f, 72.375f));
        line.LineTo(new(244.875f, 120.625f));
        canvas.StrokePath(line.Build(), new SRgba<float>(0.95f, 0.85f, 0.1f, 0.8f), new() { Width = 7.5f });
        var crossed = new PathBuilder2D();
        crossed.MoveTo(new(16.125f, 20.375f));
        crossed.LineTo(new(240.875f, 146.625f));
        crossed.LineTo(new(16.125f, 146.625f));
        crossed.LineTo(new(240.875f, 20.375f));
        crossed.Close();
        canvas.FillPath(crossed.Build(), new SRgba<float>(0.15f, 0.8f, 0.25f, 0.35f));
        return canvas.End();
    }

    private static Path2D CoverageDenseBox()
    {
        var path = new PathBuilder2D();
        AppendCoverageBox(path, 0, 0, 256, 256);

        // Opposing coincident edges leave the red rectangle unchanged while
        // conservatively marking every tile as a boundary tile. This keeps
        // the eviction fixture under pressure after constant-tile compression.
        for (int x = 0; x < 256; x += 8)
        {
            path.MoveTo(new(x, 0));
            path.LineTo(new(x, 256));
            path.Close();
        }

        return path.Build();
    }

    private static Path2D CoverageBox(float left, float top, float right, float bottom)
    {
        var path = new PathBuilder2D();
        AppendCoverageBox(path, left, top, right, bottom);
        return path.Build();
    }

    private static void AppendCoverageBox(PathBuilder2D path, float left, float top, float right, float bottom)
    {
        path.MoveTo(new(left, top));
        path.LineTo(new(right, top));
        path.LineTo(new(right, bottom));
        path.LineTo(new(left, bottom));
        path.Close();
    }

    private readonly record struct CoverageDiagnostic(int CacheHits, int ComputeBatches, int Dispatches, long RetainedBytes, long MaskBytes, int CachedBatches, int RetainedAssets, long CachedStrokeBytes, int StrokeMaskHits, int StrokeMaskPasses);
}
