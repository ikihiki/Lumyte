using Lumyte.Graphics.Abstractions;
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
    /// <summary>Distinct Unicode ranges sample the same pixels from shared and standalone textures.</summary>
    /// <returns>The real-device pixel comparisons for RG coverage and RGBA distance fields.</returns>
    [Trait("GpuBackend", "Direct3D12")]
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
}
