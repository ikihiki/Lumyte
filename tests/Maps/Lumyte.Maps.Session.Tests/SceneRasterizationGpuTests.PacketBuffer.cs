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

/// <summary>Checks shared command-buffer storage under painter-order and visibility changes.</summary>
public sealed partial class SceneRasterizationGpuTests
{
    /// <summary>Reordering and hiding retained packets preserve pixels and their shared GPU allocations.</summary>
    /// <returns>Completion of readback and lifetime validation.</returns>
    [MapGpuFact(requiresDirect3D12: true)]
    [Trait("Execution", "Gpu")]
    public async Task SharedPacketBufferSurvivesReorderingAndVisibilityAsync()
    {
        using var events = new PacketEvents();
        using var raw = Direct3D12Device.Create(new() { EnableDebugLayer = true });
        using var device = new ValidationDevice(raw);
        await using var text = new TextDrawingContext2D(device, new() { Quality = TextRenderingQuality2D.High, MaxCellSize = 64 });
        using var resources = new DrawingPipelineResources2D(device);
        TextureDesc description = new() { Width = 80, Height = 64, Format = TextureFormat.Rgba8Srgb, Usage = TextureUsage.RenderAttachment | TextureUsage.CopySource };
        using IGraphicsTexture actualTexture = device.CreateTexture(description), expectedTexture = device.CreateTexture(description);
        await using var session = new GraphicsPipelineSession(device, new GraphicsSessionLayoutBuilder().Build(), new());
        await using var referenceSession = new GraphicsPipelineSession(device, new GraphicsSessionLayoutBuilder().Build(), new());
        using DrawingRenderer2D renderer = new DrawingPipelineBuilder2D().Use(DrawingPipelineComponents2D.GpuScanline)
            .Select(commands => commands.Any(command => command.State.PreparationGroup is DrawingPacketId2D || command is FillRectCommand2D { Paint.Root: DistanceFieldPaintNode2D }), DrawingPipelineComponents2D.PreparedContent).Build(session);
        using DrawingRenderer2D reference = new DrawingPipelineBuilder2D().Build(referenceSession);
        var path = new PathBuilder2D();
        path.MoveTo(new(0, 0));
        path.LineTo(new(24, 0));
        path.LineTo(new(24, 24));
        path.LineTo(new(0, 24));
        path.Close();
        var shape = new GlyphShape2D(path.Build());
        var unicode = new UnicodeSource(shape, shape);
        var red = new GlyphRun2D([new(shape, Matrix3x2.CreateScale(0.5f)) { Unicode = new(unicode, 0x41) }], PaintGraph2D.Solid(new(1, 0, 0, 0.75f)));
        var green = new GlyphRun2D(red.Glyphs, PaintGraph2D.Solid(new(0, 1, 0, 0.75f)));
        _ = text.GetDrawing(red);
        using var deadline = new CancellationTokenSource(TimeSpan.FromSeconds(60));
        while (text.Statistics.ResidentGlyphs == 0)
        {
            await Task.Delay(1, deadline.Token);
            await text.AdvanceAsync(deadline.Token);
        }

        DrawList2D[] contents = [text.GetDrawing(red), text.GetDrawing(green)];
        long generations = text.Statistics.Generations;
        for (int index = 0; index < 128; index++)
        {
            var rotated = new GlyphRun2D(red.Glyphs.Select(glyph => glyph with { Transform = glyph.Transform * Matrix3x2.CreateRotation(index * 0.17f) * Matrix3x2.CreateTranslation(index, -index) }).ToArray(), red.Paint);
            DrawList2D drawing = text.GetDrawing(rotated);
            Assert.NotEmpty(drawing.Commands);
            Assert.All(drawing.Commands, command =>
            {
                FillRectCommand2D rectangle = Assert.IsType<FillRectCommand2D>(command);
                DistanceFieldPaintNode2D field = Assert.IsType<DistanceFieldPaintNode2D>(rectangle.Paint.Root);
                Assert.Equal(8.125f, field.DistanceRange);
            });
            Assert.Equal(0, text.Statistics.PendingBlocks);
            Assert.Equal(generations, text.Statistics.Generations);
        }

        using var scene = new DrawingScene2D();
        DrawingViewport2D viewport = scene.AddViewport(scene.Root, 0, new(4, 4, 64, 48));
        DrawingNodeId2D[] nodes = Enumerable.Range(0, 24).Select(index => viewport.Insert(index, contents[index % 2], new(-2, -2, 16, 16))).ToArray();
        for (int index = 0; index < nodes.Length; index++)
        {
            viewport.SetWorldOffset(nodes[index], new((index % 4) * 12, (index / 8) * 12));
        }

        var initialized = new HashSet<IGraphicsTexture>();
        await CompareAsync();
        Assert.Equal(24, events.Prepared);
        int prepared = events.Prepared, pages = events.Pages;

        // The first visible run is eligible for compact drawing and never needs ordinary pages.
        Assert.Equal(0, pages);
        foreach (int camera in new[] { 3, 1000, 0, -4, 0 })
        {
            int order = 0;
            foreach (DrawingNodeId2D node in nodes.OrderBy(node => ((Array.IndexOf(nodes, node) * 7) + camera) % nodes.Length))
            {
                scene.Move(node, viewport.Node, order++);
            }

            viewport.SetCamera(new(camera, 0, 1));
            await CompareAsync();
            Assert.Equal(prepared, events.Prepared);
            Assert.Equal(pages, events.Pages);
        }

        viewport.Remove(nodes[0]);
        await CompareAsync();
        DrawingNodeId2D added = viewport.Insert(0, contents[0], new(-2, -2, 16, 16));
        viewport.SetWorldOffset(added, new(0, 0));
        await CompareAsync();
        Assert.Equal(prepared + 1, events.Prepared);

        // Both generations use the existing table and the returned rectangle slot.
        Assert.Equal(0, events.Pages);
        viewport.Remove(added);
        DrawingNodeId2D replacement = viewport.Insert(0, contents[1], new(-2, -2, 16, 16));
        viewport.SetWorldOffset(replacement, new(0, 0));
        await CompareAsync();
        Assert.Equal(prepared + 2, events.Prepared);
        Assert.Equal(0, events.Pages);

        // A new physical atlas cannot use the published binding table. Fall back
        // to the ordinary streams and reuse their ranges across replacements.
        await using var external = new TextDrawingContext2D(device, new() { Quality = TextRenderingQuality2D.High, MaxCellSize = 64 });
        DrawList2D externalRed = await external.GetDrawingAsync(red, cancellationToken: deadline.Token);
        DrawList2D externalGreen = await external.GetDrawingAsync(green, cancellationToken: deadline.Token);
        viewport.ReplaceContent(replacement, externalRed, new(-2, -2, 16, 16));
        await CompareAsync();
        Assert.Equal(5, events.Pages);
        viewport.ReplaceContent(replacement, externalGreen, new(-2, -2, 16, 16));
        await CompareAsync();
        Assert.Equal(5, events.Pages);

        async Task<byte[]> RenderPacketSceneAsync(GraphicsPipelineSession execution, DrawingRenderer2D drawing, IGraphicsTexture texture)
        {
            bool first = initialized.Add(texture);
            using DrawingSceneReadLease2D read = scene.Borrow();
            var target = new DrawingTarget2D { Description = description, Image = new(texture, first ? TextureState.Undefined : TextureState.CopySource, first ? default : new(PipelineStage.Copy, ResourceAccess.CopyRead)), LoadOp = AttachmentLoadOp.Clear };
            await execution.ExecuteAsync(new Definition(drawing, resources), (read, target));
            return await PixelsAsync(device, texture);
        }

        async Task CompareAsync()
        {
            byte[] expected = await RenderPacketSceneAsync(referenceSession, reference, expectedTexture);
            byte[] actual = await RenderPacketSceneAsync(session, renderer, actualTexture);
            int mismatch = Enumerable.Range(0, expected.Length).FirstOrDefault(index => Math.Abs(expected[index] - actual[index]) > 3, -1);
            Assert.True(mismatch < 0, $"Shared packet pixels differ at byte {mismatch}: expected {(mismatch < 0 ? 0 : expected[mismatch])}, actual {(mismatch < 0 ? 0 : actual[mismatch])}.");
        }
    }

    private sealed class PacketEvents : EventListener
    {
        internal int Prepared { get; private set; }

        internal int Pages { get; private set; }

        protected override void OnEventSourceCreated(EventSource source)
        {
            if (source.Name == "Lumyte-Graphics-Allocation-Profiling")
            {
                EnableEvents(source, EventLevel.Informational, EventKeywords.All);
            }
        }

        protected override void OnEventWritten(EventWrittenEventArgs data)
        {
            if (data.EventName == "PacketPrepared")
            {
                Prepared++;
            }
            else if (data.EventName == "PacketPageCreated")
            {
                Pages++;
            }
        }
    }
}
