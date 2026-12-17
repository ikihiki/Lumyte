using System.Numerics;
using Lumyte.Graphics.Abstractions;
using Lumyte.Graphics.Direct3D12;
using Lumyte.Graphics.Drawing2D;
using Lumyte.Graphics.Wgpu;
using Lumyte.Mathematics.Colors;
using Xunit;

namespace Lumyte.Maps.Session.Tests;

/// <summary>Checks compressed mask decoding and implicit constant regions on real devices.</summary>
public sealed partial class SceneRasterizationGpuTests
{
    /// <summary>Dense odd rows and sparse holes preserve sample masks through clipping and fractional transforms.</summary>
    /// <returns>Exact pixel comparisons on Direct3D12 and Wgpu.</returns>
    [Trait("GpuBackend", "Vulkan")]
    [MapGpuFact]
    [Trait("Execution", "Gpu")]
    public async Task ScanlinePackedCoveragePreservesSparseAndOddRowsAsync()
    {
        foreach (bool direct in new[] { true, false }.Where(direct => !direct || OperatingSystem.IsWindows()))
        {
            using IDisposable owner = direct ? Direct3D12Device.Create(new() { EnableDebugLayer = true }) : WgpuDevice.Create();
            var device = (IGraphicDevice)owner;
            TextureDesc description = new() { Width = 317, Height = 191, Format = TextureFormat.Rgba8Srgb, Usage = TextureUsage.RenderAttachment | TextureUsage.CopySource };
            var target = new DrawingTargetInfo2D { Description = description, PixelScale = 1, LoadOp = AttachmentLoadOp.Load };
            using var expected = new FillMethodRenderer2D(device, target, FillMethod2D.GpuScanline);
            using var actual = new FillMethodRenderer2D(device, target, FillMethod2D.GpuScanline);
            var canvas = new Canvas2D();
            canvas.Begin();
            canvas.ClipRect(new(0.375f, 1.625f, 314.25f, 186.5f));
            var hole = new PathBuilder2D();
            AppendCoverageBox(hole, -8, -8, 325, 199);
            AppendCoverageBox(hole, 40.125f, 32.375f, 272.875f, 160.625f);
            canvas.FillPath(hole.Build(), new SRgba<float>(0.8f, 0.2f, 0.1f, 0.7f), FillRule2D.EvenOdd);

            // Odd widths, one-pixel shapes and clipped last tiles exercise both
            // halves of a packed word without permitting cross-shape writes.
            foreach (int width in new[] { 1, 3, 7, 9, 17, 31 })
            {
                canvas.FillPath(CoverageBox(12.125f + (width * 3), 63.375f, 11.875f + (width * 4), 116.625f), new SRgba<float>(0.1f, 0.7f, 0.9f, 0.45f));
            }

            var crossed = new PathBuilder2D();
            crossed.MoveTo(new(8.125f, 8.375f));
            crossed.LineTo(new(308.875f, 182.625f));
            crossed.LineTo(new(8.125f, 182.625f));
            crossed.LineTo(new(308.875f, 8.375f));
            crossed.Close();
            canvas.FillPath(crossed.Build(), new SRgba<float>(0.25f, 0.8f, 0.15f, 0.35f));
            DrawList2D content = canvas.End();
            await expected.PrepareSceneAsync(content);
            await actual.PrepareSceneAsync(content);
            actual.EnableCoverageCache();
            Assert.True(actual.CoverageEmptyTiles > 0 && actual.CoverageFullTiles > 0 && actual.CoverageEdgeTiles > 0 && actual.CoverageDenseShapes > 0);
            Assert.True(actual.CachedCoverageBytes < actual.DenseCoverageBytes);
            foreach (Matrix3x2 presentation in new[] { Matrix3x2.Identity, Matrix3x2.CreateTranslation(3.375f, -2.625f), Matrix3x2.CreateScale(0.95f, 1.025f) * Matrix3x2.CreateTranslation(4.125f, 1.375f) })
            {
                byte[] baseline = await RenderAsync(expected, presentation);
                Assert.Equal(baseline, await RenderAsync(actual, presentation));
                actual.CompleteSceneFrame();
            }

            Assert.True(actual.CoverageCacheHits > 0);
            Assert.Equal(0, actual.CoverageDispatches);

            // A viewport contained entirely inside a polygon has no boundary
            // data: uploading the Full tile table must be sufficient to draw it.
            // Reusing the renderer also checks that re-preparation uploads its
            // changed Frame data even when the old allocation is large enough.
            canvas.Begin();
            canvas.FillPath(CoverageBox(-32, -32, 350, 225), new SRgba<float>(0.2f, 0.4f, 0.9f, 1));
            content = canvas.End();
            await expected.PrepareSceneAsync(content);
            await actual.PrepareSceneAsync(content);
            actual.EnableCoverageCache();
            Assert.Equal(await RenderAsync(expected, Matrix3x2.Identity), await RenderAsync(actual, Matrix3x2.Identity));
            Assert.Equal(0, actual.CoverageDispatches);
            Assert.Equal(0, actual.CoverageComputeBatches);
            Assert.True(actual.CoverageFullTiles > 0);
            actual.CompleteSceneFrame();
            Assert.Equal(await RenderAsync(expected, Matrix3x2.Identity), await RenderAsync(actual, Matrix3x2.Identity));
            Assert.Equal(1, actual.CoverageCacheHits);

            async Task<byte[]> RenderAsync(FillMethodRenderer2D renderer, Matrix3x2 presentation)
            {
                using IGraphicsTexture texture = device.CreateTexture(description);
                using IGraphicsTextureView view = texture.CreateView();
                using IGraphicsCommandBuffer commands = device.CreateCommandBuffer(new());
                commands.Barrier(new TextureBarrierDesc { Texture = texture, Range = new(0, 1, 0, 1), BeforeState = TextureState.Undefined, AfterState = TextureState.ColorAttachment, Before = default, After = new(PipelineStage.ColorOutput, ResourceAccess.ColorWrite) });
                IRenderEncoder clear = commands.BeginRenderPass(new() { ColorAttachments = [new() { View = view, LoadOp = AttachmentLoadOp.Clear, StoreOp = AttachmentStoreOp.Store }] });
                clear.End();
                await renderer.RecordPreparedAsync(commands, view, presentation);
                commands.Finish();
                using IGraphicsSubmission submission = device.Queue.Submit([commands]);
                await submission.WaitAsync();
                return await PixelsAsync(device, texture);
            }
        }
    }
}
