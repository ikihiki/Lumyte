using Lumyte.Graphics.Abstractions;
using Lumyte.Graphics.Drawing2D;
using Lumyte.Graphics.Drawing2D.RenderGraph;
using Lumyte.Graphics.Pipelines;
using Lumyte.Graphics.Vulkan;
using Xunit;

namespace Lumyte.Maps.Session.Tests;

/// <summary>Actual offscreen layer alpha keeps overlapping features distinct from per-feature paint opacity.</summary>
public sealed partial class CartographicStyleTests
{
    /// <summary>Opaque/translucent overlapping fill and line features composite group alpha once at three physical DPI scales.</summary>
    /// <returns>Twelve native readbacks of independent linear alpha expectations.</returns>
    [Trait("Execution", "Gpu")]
    [Trait("GpuBackend", "Vulkan")]
    [MapGpuFact]
    public async Task WholeLayerOpacityPixelsAsync()
    {
        using var device = VulkanDevice.Create();
        foreach (bool line in new[] { false, true })
        {
            foreach (float alpha in new[] { 1f, 0.5f })
            {
                MapTilePath a = line ? new([new(320, 512), new(576, 512)], false) : new([new(320, 320), new(576, 320), new(576, 448), new(320, 448)], false);
                MapTilePath b = line ? new([new(448, 512), new(704, 512)], false) : new([new(448, 320), new(704, 320), new(704, 448), new(448, 448)], false);
                MapGeometryType geometry = line ? MapGeometryType.LineString : MapGeometryType.Polygon;
                var content = new MapTileContent([new("roads", 1024, [new(1, geometry, [a], []), new(2, geometry, [b], [])])], "v1", 4096, 8192);
                MapStyleLayer layer = new MapStyleLayer("roads", new(0, 0, 1, alpha), line ? new StrokeStyle2D { Width = 16 } : null).WithLayerOpacity(MapStyleExpression.Parse("0.5"));
                await using Scene scene = await Scene.CreateAsync([MapStyleLayer.BackgroundPass(new(0, 0, 0, 1)), layer], content: content);
                var canvas = new RenderGraphCanvas2D();
                canvas.Begin();
                scene.Map.Record(canvas);
                canvas.FillRect(new(0, 0, 8, 8), new Lumyte.Mathematics.Colors.SRgba<float>(0, 1, 0, 1));
                RenderGraphDrawList2D draw = canvas.End();
                foreach (float dpi in new[] { 1f, 1.5f, 2f })
                {
                    System.Numerics.Vector4[] pixels = await RenderOpacityGroupAsync(device, draw, dpi);
                    int width = (int)(256 * dpi);
                    System.Numerics.Vector4 At(int x, int y) => pixels[((int)(y * dpi) * width) + (int)(x * dpi)];
                    int y = line ? 128 : 64;
                    Assert.InRange(At(64, y).Z, (alpha * 0.5f) - 0.003f, (alpha * 0.5f) + 0.003f);
                    float overlap = (1 - ((1 - alpha) * (1 - alpha))) * 0.5f;
                    Assert.InRange(At(128, y).Z, overlap - 0.003f, overlap + 0.003f);
                    Assert.InRange(At(192, y).Z, (alpha * 0.5f) - 0.003f, (alpha * 0.5f) + 0.003f);
                    Assert.InRange(At(4, 4).Y, 0.997f, 1);
                    Assert.InRange(At(240, 180).Z, 0, 0.003f);
                }
            }
        }
    }

    private static async Task<System.Numerics.Vector4[]> RenderOpacityGroupAsync(IGraphicDevice device, RenderGraphDrawList2D draw, float dpi)
    {
        uint width = (uint)(256 * dpi), height = (uint)(256 * dpi);
        var description = new TextureDesc { Width = width, Height = height, Format = TextureFormat.Rgba16Float, Usage = TextureUsage.RenderAttachment | TextureUsage.Sampled | TextureUsage.CopySource };
        using IGraphicsTexture target = device.CreateTexture(description);
        using var resources = new DrawingPipelineResources2D(device);
        await using var session = new GraphicsPipelineSession(device, new GraphicsSessionLayoutBuilder().Build(), new());
        using DrawingRenderer2D renderer = new DrawingPipelineBuilder2D().Build(session);
        await session.ExecuteAsync(new OpacityGroupDefinition(renderer, resources), (draw, new DrawingTarget2D { Description = description, Image = new(target, TextureState.Undefined, default), LoadOp = AttachmentLoadOp.Clear, PixelScale = dpi }));
        TextureCopyLayout layout = device.GetTextureCopyLayout(description.Format);
        uint pitch = (((width * 8) + layout.BytesPerRowAlignment - 1) / layout.BytesPerRowAlignment) * layout.BytesPerRowAlignment;
        using IGraphicsBuffer<byte> readback = device.CreateBuffer<byte>(new() { Count = pitch * height, Usage = BufferUsage.CopyDestination, Memory = MemoryPreference.Readback });
        using IGraphicsCommandBuffer commands = device.CreateCommandBuffer(new());
        var color = new BarrierScope(PipelineStage.ColorOutput, ResourceAccess.ColorRead | ResourceAccess.ColorWrite);
        commands.Barrier(new TextureBarrierDesc { Texture = target, Range = new(0, 1, 0, 1), Before = color, After = new(PipelineStage.Copy, ResourceAccess.CopyRead), BeforeState = TextureState.ColorAttachment, AfterState = TextureState.CopySource });
        commands.CopyTextureToBuffer(new() { Texture = target, Width = width, Height = height }, new() { Buffer = readback.SliceElements(0, pitch * height), BytesPerRow = pitch, RowsPerImage = height });
        commands.Barrier(new BufferBarrierDesc<byte> { Buffer = readback.SliceElements(0, pitch * height), Before = new(PipelineStage.Copy, ResourceAccess.CopyWrite), After = new(PipelineStage.Host, ResourceAccess.HostRead) });
        commands.Finish();
        using IGraphicsSubmission submission = device.Queue.Submit([commands]);
        await submission.WaitAsync();
        await readback.MapAsync();
        byte[] bytes = new byte[pitch * height];
        readback.CopyTo(bytes);
        readback.Unmap();
        var pixels = new System.Numerics.Vector4[width * height];
        for (int y = 0; y < height; y++)
        {
            for (int x = 0; x < width; x++)
            {
                int at = (int)((y * pitch) + (x * 8));
                float Half(int offset) => (float)BitConverter.UInt16BitsToHalf(System.Buffers.Binary.BinaryPrimitives.ReadUInt16LittleEndian(bytes.AsSpan(at + offset, 2)));
                pixels[(y * width) + x] = new(Half(0), Half(2), Half(4), Half(6));
            }
        }

        return pixels;
    }

    private sealed class OpacityGroupDefinition(DrawingRenderer2D renderer, DrawingPipelineResources2D resources) : IGraphicsPipelineDefinition<(RenderGraphDrawList2D Draw, DrawingTarget2D Target)>
    {
        public void AppendTo(GraphicsPipelineBuilder builder, (RenderGraphDrawList2D Draw, DrawingTarget2D Target) input, CancellationToken cancellationToken = default)
            => renderer.AppendTo(builder, input.Draw, input.Target, resources, cancellationToken: cancellationToken);
    }
}
