using Lumyte.Graphics.Abstractions;
using Lumyte.Graphics.Direct3D12;
using Lumyte.Graphics.Drawing2D;
using Lumyte.Graphics.Drawing2D.RenderGraph;
using Lumyte.Graphics.Pipelines;
using Lumyte.Mathematics.Colors;
using Xunit;

namespace Lumyte.Maps.Session.Tests;

/// <summary>Verifies that oversized fills preserve winding across preparation and output tiles.</summary>
public sealed partial class SceneRasterizationGpuTests
{
    /// <summary>Compares oversized paths that have holes and self-intersections against equivalent compact paths.</summary>
    /// <returns>The Direct3D 12 pixel verification.</returns>
    [Trait("GpuBackend", "Direct3D12")]
    [MapGpuFact(requiresDirect3D12: true)]
    [Trait("Execution", "Gpu")]
    public async Task OversizedFillsPreserveWindingAcrossTilesAsync()
    {
        using var device = Direct3D12Device.Create(new() { EnableDebugLayer = true });
        using var resources = new DrawingPipelineResources2D(device);
        TextureDesc desc = new() { Width = 64, Height = 40, Format = TextureFormat.Rgba8Srgb, Usage = TextureUsage.RenderAttachment | TextureUsage.Sampled | TextureUsage.CopySource | TextureUsage.CopyDestination };
        using IGraphicsTexture expectedTexture = device.CreateTexture(desc);
        using IGraphicsTexture result = device.CreateTexture(desc);
        using IGraphicsTexture scratch = device.CreateTexture(desc);
        await using var session = new GraphicsPipelineSession(device, new GraphicsSessionLayoutBuilder().Build(), new());
        using DrawingRenderer2D renderer = new DrawingPipelineBuilder2D().Use(DrawingPipelineComponents2D.CreateGpuScanline(8 * 1024 * 1024)).Build(session);
        var definition = new TileDefinition(renderer, resources);
        Path2D compact = BuildPath(oversized: false);
        Path2D large = BuildPath(oversized: true);
        Assert.True(large.Segments.Count > 65536);

        bool initialized = false;
        foreach (FillRule2D rule in new[] { FillRule2D.NonZero, FillRule2D.EvenOdd })
        {
            using var reference = new DrawingScene2D();
            using var scene = new DrawingScene2D();
            Insert(reference, compact, rule);
            DrawingNodeId2D node = Insert(scene, large, rule);
            byte[] expected = await RenderAsync(device, session, renderer, resources, reference, expectedTexture, desc);
            Assert.Equal(0, AlphaAt(expected, 14, 15)); // Opposite-winding hole.
            Assert.True(AlphaAt(expected, 26, 15) > 0); // Outer fill.
            Assert.Equal(rule == FillRule2D.NonZero, AlphaAt(expected, 32, 15) > 0); // Same-winding subpath.
            Assert.True(AlphaAt(expected, 49, 7) > 0); // Lobe of the crossing contour.
            Assert.Equal(0, AlphaAt(expected, 44, 14)); // Outside the crossing contour.

            using DrawingSceneReadLease2D lease = scene.Borrow();
            var tile = new DrawingTarget2D
            {
                Description = desc,
                Image = new(scratch, initialized ? TextureState.CopySource : TextureState.Undefined, initialized ? new(PipelineStage.Copy, ResourceAccess.CopyRead) : default),
                LoadOp = AttachmentLoadOp.Clear,
            };
            var destination = new DrawingTarget2D
            {
                Description = desc,
                Image = new(result, initialized ? TextureState.CopySource : TextureState.Undefined, initialized ? new(PipelineStage.Copy, ResourceAccess.CopyRead) : default),
                LoadOp = AttachmentLoadOp.Clear,
            };
            var nodes = new HashSet<DrawingNodeId2D> { node };
            await session.ExecuteAsync(definition, (lease, tile, destination, new ScissorRect(0, 0, 32, 40), nodes));
            tile = tile with { Image = new(scratch, TextureState.CopySource, new(PipelineStage.Copy, ResourceAccess.CopyRead)), PixelOrigin = new(32, 0) };
            destination = destination with { Image = new(result, TextureState.Sampled, new(PipelineStage.VertexShader | PipelineStage.FragmentShader, ResourceAccess.ShaderRead)), LoadOp = AttachmentLoadOp.Load };
            await session.ExecuteAsync(definition, (lease, tile, destination, new ScissorRect(32, 0, 32, 40), nodes));
            Assert.Equal(expected, await PixelsAsync(device, result, TextureState.Sampled));
            initialized = true;
        }

        static byte AlphaAt(byte[] pixels, int x, int y) => pixels[(((y * 64) + x) * 4) + 3];

        static DrawingNodeId2D Insert(DrawingScene2D scene, Path2D path, FillRule2D rule)
        {
            var canvas = new Canvas2D();
            canvas.Begin();
            canvas.FillPath(path, new SRgba<float>(0.2f, 0.7f, 0.4f, 0.6f), rule);
            DrawingViewport2D viewport = scene.AddViewport(scene.Root, 0, new(0, 0, 64, 40));
            return viewport.Insert(0, canvas.End(), new(0, 0, 64, 40));
        }

        static Path2D BuildPath(bool oversized)
        {
            var path = new PathBuilder2D();
            path.MoveTo(new(2, 2));
            for (int index = 1; index <= (oversized ? 8192 : 1); index++)
            {
                path.LineTo(new(2 + (38f * index / (oversized ? 8192 : 1)), 2));
            }

            path.LineTo(new(40, 36));
            path.LineTo(new(2, 36));
            path.Close();
            Box(path, 9, 7, 22, 31, true);
            Box(path, 29, 7, 37, 31, false);
            path.MoveTo(new(43, 4));
            path.LineTo(new(61, 28));
            path.LineTo(new(43, 28));
            path.LineTo(new(61, 4));
            path.Close();
            if (oversized)
            {
                // Many opposite-winding contours cancel, even across edge chunks.
                // They also force the dense-row path with crossings on both sides of the seam.
                for (int orientation = 0; orientation < 2; orientation++)
                {
                    for (int index = 0; index < 8000; index++)
                    {
                        Box(path, 3, 5, 60, 34, orientation != 0);
                    }
                }
            }

            return path.Build();
        }

        static void Box(PathBuilder2D path, float left, float top, float right, float bottom, bool reverse)
        {
            path.MoveTo(new(left, top));
            path.LineTo(reverse ? new(left, bottom) : new(right, top));
            path.LineTo(new(right, bottom));
            path.LineTo(reverse ? new(right, top) : new(left, bottom));
            path.Close();
        }
    }
}
