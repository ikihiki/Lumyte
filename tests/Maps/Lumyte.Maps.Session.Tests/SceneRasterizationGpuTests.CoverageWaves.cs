using System.Numerics;
using System.Text.Json;
using Lumyte.Graphics.Abstractions;
using Lumyte.Graphics.Direct3D12;
using Lumyte.Graphics.Drawing2D;
using Lumyte.Graphics.Drawing2D.RenderGraph;
using Lumyte.Graphics.Pipelines;
using Lumyte.Graphics.Validation;
using Lumyte.Graphics.Wgpu;
using Lumyte.Mathematics.Colors;
using Xunit;

namespace Lumyte.Maps.Session.Tests;

/// <summary>Checks shared generation without changing ordered composition or residency.</summary>
public sealed partial class SceneRasterizationGpuTests
{
    /// <summary>Multiple waves retain painter order and reuse their slots for different assets after completion.</summary>
    /// <returns>Exact pixels and dispatch/budget assertions on Direct3D12 and Wgpu.</returns>
    [MapGpuFact]
    [Trait("Execution", "Gpu")]
    public async Task ScanlineSharedWavesPreserveOrderAndReuseStorageAsync()
    {
        string diagnostic = Path.GetTempFileName();
        string? previous = Environment.GetEnvironmentVariable("LUMYTE_SCANLINE_CACHE_DIAGNOSTICS");
        try
        {
            Environment.SetEnvironmentVariable("LUMYTE_SCANLINE_CACHE_DIAGNOSTICS", diagnostic);
            foreach ((bool direct, bool validated) in new[] { (true, false), (true, true), (false, false), (false, true) }.Where(pair => !pair.Item1 || OperatingSystem.IsWindows()))
            {
                using IDisposable owner = direct ? Direct3D12Device.Create(new() { EnableDebugLayer = true }) : WgpuDevice.Create();
                using ValidationDevice? validation = validated ? new((IGraphicDevice)owner) : null;
                IGraphicDevice device = validation ?? (IGraphicDevice)owner;
                TextureDesc description = new() { Width = 320, Height = 192, Format = TextureFormat.Rgba8Srgb, Usage = TextureUsage.RenderAttachment | TextureUsage.CopySource };
                using var scene = new DrawingScene2D();
                DrawingViewport2D viewport = scene.AddViewport(scene.Root, 0, new(2.375f, 1.625f, 315.25f, 187.5f));
                var nodes = new List<DrawingNodeId2D>();
                for (int index = 0; index < 20; index++)
                {
                    DrawingNodeId2D node = viewport.Insert(index, WaveContent(index * 0.01f, validated), new(0, 0, 72, 58));
                    viewport.SetWorldOffset(node, new((index % 6) * 48.25, (index / 6) * 36.375));
                    nodes.Add(node);
                }

                var referenceDevice = (IGraphicDevice)owner;
                using var expectedResources = new DrawingPipelineResources2D(referenceDevice);
                using var actualResources = new DrawingPipelineResources2D(device);
                using IGraphicsTexture expectedTarget = referenceDevice.CreateTexture(description), actualTarget = device.CreateTexture(description);
                var initialized = new HashSet<IGraphicsTexture>();
                await using var expectedSession = new GraphicsPipelineSession(referenceDevice, new GraphicsSessionLayoutBuilder().Build(), new());
                await using var actualSession = new GraphicsPipelineSession(device, new GraphicsSessionLayoutBuilder().Build(), new());
                using DrawingRenderer2D expected = new DrawingPipelineBuilder2D().Use(DrawingPipelineComponents2D.GpuScanline).Build(expectedSession);
                using DrawingRenderer2D actual = new DrawingPipelineBuilder2D().Use(DrawingPipelineComponents2D.CreateGpuScanline(64L * 1024 * 1024)).Build(actualSession);
                (long poolBytes, int poolCount, long masksOnly) = await CompareAsync(cold: true);
                Assert.True(poolCount >= 2);
                Assert.Equal((poolBytes, poolCount, masksOnly), await CompareAsync(cold: false));
                for (int index = 0; index < 4; index++)
                {
                    viewport.ReplaceContent(nodes[index], WaveContent(0.35f + (index * 0.01f), validated), new(0, 0, 72, 58));
                }

                (long replacedPool, int replacedCount, _) = await CompareAsync(cold: true);
                Assert.Equal(poolBytes, replacedPool);
                Assert.Equal(poolCount, replacedCount);
                viewport.SetCamera(new(3.375, 2.125, 1));
                await CompareAsync(cold: false);

                // Exact mask storage fits, while optional packet/table storage
                // does not. Coverage still renders through the original dispatches.
                using var limitedResources = new DrawingPipelineResources2D(device);
                using IGraphicsTexture limitedTarget = device.CreateTexture(description);
                await using var limitedSession = new GraphicsPipelineSession(device, new GraphicsSessionLayoutBuilder().Build(), new());
                using DrawingRenderer2D limited = new DrawingPipelineBuilder2D().Use(DrawingPipelineComponents2D.CreateGpuScanline(masksOnly)).Build(limitedSession);
                byte[] fallback = await RenderWaveAsync(limitedSession, limited, limitedResources, limitedTarget);
                using (JsonDocument report = LastReport())
                {
                    Assert.Equal(0, report.RootElement.GetProperty("sharedDispatches").GetInt32());
                    Assert.Equal(0, report.RootElement.GetProperty("wavePoolBytes").GetInt64());
                    Assert.True(report.RootElement.GetProperty("dispatches").GetInt32() > 0);
                }

                Assert.Equal(await RenderWaveAsync(expectedSession, expected, expectedResources, expectedTarget), fallback);

                async Task<byte[]> RenderWaveAsync(GraphicsPipelineSession execution, DrawingRenderer2D renderer, DrawingPipelineResources2D resources, IGraphicsTexture texture)
                {
                    bool firstFrame = initialized.Add(texture);
                    using DrawingSceneReadLease2D read = scene.Borrow();
                    var target = new DrawingTarget2D { Description = description, Image = new(texture, firstFrame ? TextureState.Undefined : TextureState.CopySource, firstFrame ? default : new(PipelineStage.Copy, ResourceAccess.CopyRead)), LoadOp = AttachmentLoadOp.Clear };
                    await execution.ExecuteAsync(new Definition(renderer, resources), (read, target));
                    return await PixelsAsync(ReferenceEquals(execution, expectedSession) ? referenceDevice : device, texture);
                }

                async Task<(long PoolBytes, int PoolCount, long MasksOnly)> CompareAsync(bool cold)
                {
                    byte[] baseline = await RenderWaveAsync(expectedSession, expected, expectedResources, expectedTarget);
                    int originalDispatches = LastCoverageDiagnostic(diagnostic).Dispatches;
                    byte[] result = await RenderWaveAsync(actualSession, actual, actualResources, actualTarget);
                    Assert.Equal(baseline, result);
                    using JsonDocument report = LastReport();
                    JsonElement stats = report.RootElement;
                    int dispatches = stats.GetProperty("dispatches").GetInt32();
                    if (cold)
                    {
                        Assert.True(stats.GetProperty("sharedDispatches").GetInt32() > 0);
                        Assert.True(stats.GetProperty("sharedBatches").GetInt32() >= 2);
                        Assert.True(dispatches > 0 && dispatches < originalDispatches);
                    }
                    else
                    {
                        Assert.Equal(0, dispatches);
                        Assert.Equal(0, stats.GetProperty("sharedDispatches").GetInt32());
                    }

                    long bytes = stats.GetProperty("wavePoolBytes").GetInt64();
                    return (bytes, stats.GetProperty("wavePoolCount").GetInt32(), stats.GetProperty("retainedBytes").GetInt64() - bytes - stats.GetProperty("reservedStrokeBytes").GetInt64());
                }
            }
        }
        finally
        {
            Environment.SetEnvironmentVariable("LUMYTE_SCANLINE_CACHE_DIAGNOSTICS", previous);
            File.Delete(diagnostic);
        }

        JsonDocument LastReport() => JsonDocument.Parse(File.ReadLines(diagnostic).Last());
    }

    /// <summary>Generated masks are skipped only within their recording command and require completed submission before a cache hit.</summary>
    /// <returns>The cancellation rollback, command identity and completion assertions.</returns>
    [MapGpuFact(requiresDirect3D12: true)]
    [Trait("Execution", "Gpu")]
    public async Task ScanlineSharedWaveWaitsForCompletionAndResetsFailedPreparationAsync()
    {
        using var device = Direct3D12Device.Create(new() { EnableDebugLayer = true });
        TextureDesc description = new() { Width = 64, Height = 48, Format = TextureFormat.Rgba8Srgb, Usage = TextureUsage.RenderAttachment | TextureUsage.CopySource };
        var target = new DrawingTargetInfo2D { Description = description, PixelScale = 1, LoadOp = AttachmentLoadOp.Load };
        using var first = new FillMethodRenderer2D(device, target, FillMethod2D.GpuScanline);
        using var second = new FillMethodRenderer2D(device, target, FillMethod2D.GpuScanline, shared: first);
        foreach (FillMethodRenderer2D renderer in new[] { first, second })
        {
            var canvas = new Canvas2D();
            canvas.Begin();
            canvas.FillPath(CoverageBox(1.125f, 2.375f, 61.875f, 45.625f), ReferenceEquals(renderer, first) ? new SRgba<float>(0.8f, 0.2f, 0.1f, 0.55f) : new(0.1f, 0.6f, 0.9f, 0.45f));
            await renderer.PrepareSceneAsync(canvas.End());
            renderer.EnableCoverageCache();
        }

        using FillMethodRenderer2D.CoverageWave wave = first.CreateCoverageWave(2);
        FillMethodRenderer2D.CoverageWork[] work = [.. first.PendingCoverageWork(), .. second.PendingCoverageWork()];
        await Assert.ThrowsAnyAsync<OperationCanceledException>(async () => await wave.PrepareAsync(work, new(canceled: true)));
        Assert.True(await wave.PrepareAsync(work, default));
        byte[] expected = await RenderAsync(precompute: true);
        wave.Reset();
        Assert.Equal(expected, await RenderAsync(precompute: false));
        Assert.True(first.CoverageDispatches > 0 && second.CoverageDispatches > 0);
        Assert.Equal(0, first.CoverageCacheHits + second.CoverageCacheHits);
        first.CompleteSceneFrame();
        second.CompleteSceneFrame();
        Assert.Equal(expected, await RenderAsync(precompute: false));
        Assert.Equal(0, first.CoverageDispatches + second.CoverageDispatches);
        Assert.Equal(2, first.CoverageCacheHits + second.CoverageCacheHits);

        async Task<byte[]> RenderAsync(bool precompute)
        {
            using IGraphicsTexture texture = device.CreateTexture(description);
            using IGraphicsTextureView view = texture.CreateView();
            using IGraphicsCommandBuffer commands = device.CreateCommandBuffer(new());
            commands.Barrier(new TextureBarrierDesc { Texture = texture, Range = new(0, 1, 0, 1), BeforeState = TextureState.Undefined, AfterState = TextureState.ColorAttachment, Before = default, After = new(PipelineStage.ColorOutput, ResourceAccess.ColorWrite) });
            IRenderEncoder clear = commands.BeginRenderPass(new() { ColorAttachments = [new() { View = view, LoadOp = AttachmentLoadOp.Clear, StoreOp = AttachmentStoreOp.Store }] });
            clear.End();
            if (precompute)
            {
                first.ResetCoverageStatistics();
                second.ResetCoverageStatistics();
                wave.Record(commands);
                Assert.Equal(1, first.CoverageDispatches + second.CoverageDispatches);
            }

            await first.RecordPreparedAsync(commands, view, Matrix3x2.Identity);
            await second.RecordPreparedAsync(commands, view, Matrix3x2.Identity);
            if (precompute)
            {
                Assert.Equal(1, first.CoverageDispatches + second.CoverageDispatches);
            }

            commands.Finish();
            using IGraphicsSubmission submission = device.Queue.Submit([commands]);
            await submission.WaitAsync();
            return await PixelsAsync(device, texture);
        }
    }

    private static DrawList2D WaveContent(float tint, bool simple)
    {
        var canvas = new Canvas2D();
        canvas.Begin();
        var hole = new PathBuilder2D();
        AppendCoverageBox(hole, 0.125f, 0.375f, 71.875f, 57.625f);
        AppendCoverageBox(hole, 16.125f, simple ? 0.375f : 16.375f, 48.875f, simple ? 57.625f : 40.625f);
        canvas.FillPath(hole.Build(), new SRgba<float>(0.8f, 0.2f + tint, 0.1f, 0.45f), FillRule2D.EvenOdd);
        if (simple)
        {
            // Validation tracks whole-buffer writes and attachment hazards;
            // isolate descriptor reuse from disjoint-row and ordered-ROP cases.
            return canvas.End();
        }

        var path = new PathBuilder2D();
        path.MoveTo(new(3.125f, 13.375f));
        path.LineTo(new(68.875f, 44.625f));
        canvas.StrokePath(path.Build(), new SRgba<float>(0.1f, 0.8f, 0.9f, 0.65f), new() { Width = 3.5f });
        var rectangle = new PathBuilder2D();
        AppendCoverageBox(rectangle, 24.125f, 4.375f, 60.875f, 48.625f);
        rectangle.MoveTo(new(40, 4.375f));
        rectangle.LineTo(new(40, 48.625f));
        rectangle.Close();
        canvas.FillPath(rectangle.Build(), new SRgba<float>(0.2f, 0.1f, 0.8f, 0.4f));
        return canvas.End();
    }
}
