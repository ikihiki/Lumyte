using System.Diagnostics.Tracing;
using System.Numerics;
using Lumyte.Graphics.Abstractions;
using Lumyte.Graphics.Direct3D12;
using Lumyte.Graphics.Drawing2D;
using Lumyte.Graphics.Drawing2D.RenderGraph;
using Lumyte.Graphics.Pipelines;
using Lumyte.Graphics.Text;
using Lumyte.Graphics.Validation;
using Xunit;

namespace Lumyte.Maps.Session.Tests;

/// <summary>Checks instance batching against the original ordered scalar packet draws.</summary>
public sealed partial class SceneRasterizationGpuTests
{
    /// <summary>Multiple atlas pages, translucent halos, clips and fractional placement preserve exact pixels.</summary>
    /// <returns>The device readback and reduced draw-count assertions.</returns>
    [MapGpuFact(requiresDirect3D12: true)]
    [Trait("Execution", "Gpu")]
    public async Task InstancedPacketsMatchScalarDrawsAsync()
    {
        await ComparePacketQualityAsync(TextRenderingQuality2D.High, 2);
        await ComparePacketQualityAsync(TextRenderingQuality2D.Fast, 4);
    }

    private static async Task ComparePacketQualityAsync(TextRenderingQuality2D quality, int expectedPages)
    {
        string? oldMode = Environment.GetEnvironmentVariable("LUMYTE_PACKET_DRAW_MODE");
        try
        {
            using var events = new PacketDrawEvents();
            using var raw = Direct3D12Device.Create(new() { EnableDebugLayer = true });
            using var device = new ValidationDevice(raw);
            await using var text = new TextDrawingContext2D(device, new() { Quality = quality, MaxCellSize = 64, AtlasPageSize = 128 });
            using var resources = new DrawingPipelineResources2D(device);
            TextureDesc description = new() { Width = 128, Height = 96, Format = TextureFormat.Rgba8Srgb, Usage = TextureUsage.RenderAttachment | TextureUsage.CopySource };
            using IGraphicsTexture actualTexture = device.CreateTexture(description), expectedTexture = device.CreateTexture(description);
            await using var session = new GraphicsPipelineSession(device, new GraphicsSessionLayoutBuilder().Build(), new());
            await using var referenceSession = new GraphicsPipelineSession(device, new GraphicsSessionLayoutBuilder().Build(), new());
            using DrawingRenderer2D actualRenderer = new DrawingPipelineBuilder2D().SelectCommand(command => command is FillRectCommand2D { Paint.Root: DistanceFieldPaintNode2D }, DrawingPipelineComponents2D.PreparedContent).Build(session);
            using DrawingRenderer2D scalarRenderer = new DrawingPipelineBuilder2D().SelectCommand(command => command is FillRectCommand2D { Paint.Root: DistanceFieldPaintNode2D }, DrawingPipelineComponents2D.PreparedContent).Build(referenceSession);
            var path = new PathBuilder2D();
            path.MoveTo(new(0, 0));
            path.LineTo(new(24, 0));
            path.LineTo(new(24, 24));
            path.LineTo(new(0, 24));
            path.Close();
            path.MoveTo(new(6, 6));
            path.LineTo(new(6, 18));
            path.LineTo(new(18, 18));
            path.LineTo(new(18, 6));
            path.Close();
            var shape = new GlyphShape2D(path.Build());
            UnicodeGlyphSource2D[] sources = [new UnicodeSource(shape, shape), new UnicodeSource(shape, shape)];
            GlyphPlacement2D[] glyphs = Enumerable.Range(0, 8).Select(index => new GlyphPlacement2D(shape, Matrix3x2.CreateTranslation((index % 4) * 14, (index / 4) * 16)) { Unicode = new(sources[index % 2], index % 2 == 0 ? 0x41 : 0x42) }).ToArray();
            var run = new GlyphRun2D(glyphs, PaintGraph2D.Solid(new(1, 0.15f, 0.05f, 1)));
            var blue = new GlyphRun2D(run.Glyphs, PaintGraph2D.Solid(new(0.05f, 0.2f, 1, 0.65f)));
            var style = new GlyphRunStyle2D { HaloWidth = 1.5f, HaloColor = new(0.2f, 0.9f, 0.2f, 0.4f) };
            using var deadline = new CancellationTokenSource(TimeSpan.FromSeconds(60));
            DrawList2D first = await text.GetDrawingAsync(run, style: style, cancellationToken: deadline.Token);
            DrawList2D second = await text.GetDrawingAsync(blue, cancellationToken: deadline.Token);
            Assert.Equal(expectedPages, text.Statistics.Pages);
            using var scene = new DrawingScene2D();
            DrawingViewport2D viewport = scene.AddViewport(scene.Root, 0, new(7.25f, 5.5f, 103, 79));
            DrawingNodeId2D red = viewport.Insert(0, first, new(-4, -4, 80, 52));
            DrawingNodeId2D blueNode = viewport.Insert(1, second, new(-4, -4, 80, 52));
            viewport.SetWorldOffset(red, new(4.5, 6.25));
            viewport.SetWorldOffset(blueNode, new(13.25, 19.5));
            for (int index = 0; index < 6; index++)
            {
                DrawingNodeId2D label = viewport.Insert(index + 2, index % 2 == 0 ? first : second, new(-4, -4, 80, 52));
                viewport.SetWorldOffset(label, new(9.5 + (index * 3.25), 11.75 + (index * 2.5)));
            }

            var initialized = new HashSet<IGraphicsTexture>();
            int frame = 0;
            foreach (DrawingCamera2D camera in new DrawingCamera2D[] { new(0, 0, 1), new(3.25, -2.5, 1), new(3.25, -2.5, 1), new(1.125, 0.75, 1.35), new(0, 0, 1), new(0, 0, 1), new(0, 0, 1), new(0, 0, 1) })
            {
                viewport.SetCamera(camera);
                scene.Move(red, viewport.Node, frame / 4);
                frame++;
                viewport.SetWorldOffset(blueNode, frame == 3 ? new(200, 200) : new(13.25, 19.5));
                if (frame >= 7)
                {
                    // Reuse the same range with different paint in the next generation.
                    viewport.ReplaceContent(blueNode, frame == 7 ? first : second, new(-4, -4, 80, 52));
                }

                if (frame == 6)
                {
                    DrawingNodeId2D newLabel = viewport.Insert(3, second, new(-4, -4, 80, 52));
                    viewport.SetWorldOffset(newLabel, new(17.25, 17.5));
                }

                Environment.SetEnvironmentVariable("LUMYTE_PACKET_DRAW_MODE", "Scalar");
                events.Reset();
                byte[] expected = await RenderPacketsAsync(referenceSession, scalarRenderer, expectedTexture);
                int scalarRecords = events.Records, scalarDraws = events.Draws;
                Assert.True(scalarRecords >= 16);
                Assert.Equal(scalarRecords, scalarDraws);
                Environment.SetEnvironmentVariable("LUMYTE_PACKET_DRAW_MODE", null);
                events.Reset();
                byte[] actual = await RenderPacketsAsync(session, actualRenderer, actualTexture);
                Assert.Equal(scalarRecords, events.Records);
                Assert.Equal(1, events.Draws);

                Assert.Equal(expected, actual);
            }

            async Task<byte[]> RenderPacketsAsync(GraphicsPipelineSession execution, DrawingRenderer2D renderer, IGraphicsTexture texture)
            {
                bool firstFrame = initialized.Add(texture);
                using DrawingSceneReadLease2D read = scene.Borrow();
                var target = new DrawingTarget2D { Description = description, Image = new(texture, firstFrame ? TextureState.Undefined : TextureState.CopySource, firstFrame ? default : new(PipelineStage.Copy, ResourceAccess.CopyRead)), LoadOp = AttachmentLoadOp.Clear };
                await execution.ExecuteAsync(new Definition(renderer, resources), (read, target));
                return await PixelsAsync(device, texture);
            }
        }
        finally
        {
            Environment.SetEnvironmentVariable("LUMYTE_PACKET_DRAW_MODE", oldMode);
        }
    }

    private sealed class PacketDrawEvents : EventListener
    {
        internal int Records { get; private set; }

        internal int Draws { get; private set; }

        internal void Reset()
        {
            Records = 0;
            Draws = 0;
        }

        protected override void OnEventSourceCreated(EventSource source)
        {
            if (source.Name == "Lumyte-Graphics-Allocation-Profiling")
            {
                EnableEvents(source, EventLevel.Informational, EventKeywords.All);
            }
        }

        protected override void OnEventWritten(EventWrittenEventArgs data)
        {
            if (data.EventName == "PacketRecorded")
            {
                Records += (int)data.Payload![0]!;
                Draws += (int)data.Payload![1]!;
            }
        }
    }
}
