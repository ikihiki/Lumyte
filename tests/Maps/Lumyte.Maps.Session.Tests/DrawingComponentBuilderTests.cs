using Lumyte.Graphics.Abstractions;
using Lumyte.Graphics.Benchmarks.Testing;
using Lumyte.Graphics.Drawing2D;
using Lumyte.Graphics.Drawing2D.RenderGraph;
using Lumyte.Graphics.Pipelines;
using Lumyte.Mathematics.Colors;
using Xunit;

namespace Lumyte.Maps.Session.Tests;

/// <summary>Checks component composition through the public builder for immediate and retained inputs.</summary>
public sealed class DrawingComponentBuilderTests
{
    /// <summary>Two nodes preserve A/scanline/B/scanline/C order and retain every run across camera visits.</summary>
    /// <returns>The completed ownership and transfer checks.</returns>
    [Fact]
    public async Task RetainedCommandComponentsKeepOrderAndAssetsAsync()
    {
        using var device = new CpuGraphicsDevice();
        using var resources = new DrawingPipelineResources2D(device);
        TextureDesc description = Description();
        using IGraphicsTexture texture = device.CreateTexture(description);
        await using var session = new GraphicsPipelineSession(device, new GraphicsSessionLayoutBuilder().Build(), new());
        var seen = new List<string>();
        DrawingPipelineBuilder2D builder = new DrawingPipelineBuilder2D()
            .SelectCommand(command => command is FillPathCommand2D, DrawingPipelineComponents2D.GpuScanline)
            .SelectCommand(command => command is FillRectCommand2D { Rect.X: 0 }, Marker("A"))
            .SelectCommand(command => command is FillRectCommand2D { Rect.X: 1 }, Marker("B"))
            .SelectCommand(command => command is FillRectCommand2D { Rect.X: 2 }, Marker("C"));
        using DrawingRenderer2D renderer = builder.Build(session);
        builder.Use(new DrawingPipelineComponent2D((_, _) => throw new InvalidOperationException("Builder mutations must not affect built renderers.")));
        using var scene = new DrawingScene2D();
        DrawingViewport2D viewport = scene.AddViewport(scene.Root, 0, new(0, 0, 64, 48));
        var overlay = new Canvas2D();
        overlay.Begin();
        overlay.FillCircle(new(60, 44), 2, new SRgba<float>(1, 1, 1, 1));
        scene.Insert(scene.Root, 1, overlay.End());
        DrawList2D recording = Recording();
        DrawingNodeId2D first = viewport.Insert(0, recording, new(0, 0, 24, 24));
        DrawingNodeId2D second = viewport.Insert(1, recording, new(0, 0, 24, 24));
        viewport.SetWorldOffset(second, new(28, 0));
        var definition = new Definition(renderer, resources);
        var target = new DrawingTarget2D { Description = description, Image = new(texture, TextureState.Undefined, default), LoadOp = AttachmentLoadOp.Clear };
        await RenderAsync();
        Assert.Equal(new[] { "A", "B", "C", "A", "B", "C" }, seen);
        Assert.True(device.Counters.Dispatches >= 4);
        long retained = device.Counters.LiveResources;
        foreach (double camera in new[] { 2.0, 128.0, 0.0 })
        {
            viewport.SetCamera(new(camera, 0, 1));
            device.ResetCounters();
            seen.Clear();
            await RenderAsync();
            Assert.Equal(0, device.Counters.UploadedBytes);
            Assert.Equal(0, device.Counters.Copies);
            Assert.Equal(camera == 128 ? Array.Empty<string>() : new[] { "A", "B", "C", "A", "B", "C" }, seen);
        }

        viewport.Remove(first);
        await RenderAsync();
        Assert.True(device.Counters.LiveResources < retained);
        scene.Dispose();
        renderer.Dispose();
        await session.ResetAsync();
        resources.Dispose();
        texture.Dispose();
        Assert.Equal(0, device.Counters.LiveResources);

        DrawingPipelineComponent2D Marker(string name) => new((author, input) =>
        {
            seen.Add(name);
            return DrawingPipelineBuilder2D.Standard(author, input);
        });

        async Task RenderAsync()
        {
            using DrawingSceneReadLease2D read = scene.Borrow();
            await session.ExecuteAsync(definition, (read, target));
        }
    }

    /// <summary>Whole-recording template selection is supported for retained scenes and precedes command rules.</summary>
    /// <returns>The completed composition checks.</returns>
    [Fact]
    public async Task RetainedWholeRecordingComposerSeesCommandsAsync()
    {
        using var device = new CpuGraphicsDevice();
        using var resources = new DrawingPipelineResources2D(device);
        TextureDesc description = Description();
        using IGraphicsTexture texture = device.CreateTexture(description);
        await using var session = new GraphicsPipelineSession(device, new GraphicsSessionLayoutBuilder().Build(), new());
        int calls = 0;
        using DrawingRenderer2D renderer = new DrawingPipelineBuilder2D()
            .Select(_ => true, (author, input, commands) =>
            {
                Assert.Equal(5, commands.Count);
                calls++;
                return DrawingPipelineBuilder2D.Standard(author, input);
            })
            .SelectCommand(_ => true, new DrawingPipelineComponent2D((_, _) => throw new InvalidOperationException("The whole-recording rule takes precedence.")))
            .Build(session);
        using var scene = new DrawingScene2D();
        scene.Insert(scene.Root, 0, Recording());
        using DrawingSceneReadLease2D read = scene.Borrow();
        var target = new DrawingTarget2D { Description = description, Image = new(texture, TextureState.Undefined, default), LoadOp = AttachmentLoadOp.Clear };
        await session.ExecuteAsync(new Definition(renderer, resources), (read, target));
        Assert.Equal(1, calls);
    }

    /// <summary>The same command selection composes immediate native and template components in one submission.</summary>
    /// <returns>The completed session checks.</returns>
    [Fact]
    public async Task ImmediateMixedComponentsUseCommonSessionAsync()
    {
        using var device = new CpuGraphicsDevice();
        using var resources = new DrawingPipelineResources2D(device);
        TextureDesc description = Description();
        using IGraphicsTexture texture = device.CreateTexture(description);
        await using var session = new GraphicsPipelineSession(device, new GraphicsSessionLayoutBuilder().Build(), new());
        using DrawingRenderer2D renderer = new DrawingPipelineBuilder2D()
            .SelectCommand(command => command is FillPathCommand2D, DrawingPipelineComponents2D.GpuScanline)
            .Build(session);
        var target = new DrawingTarget2D { Description = description, Image = new(texture, TextureState.Undefined, default), LoadOp = AttachmentLoadOp.Clear };
        await session.ExecuteAsync(renderer, new DrawingRecording2D(Recording(), target, resources));
        Assert.True(device.Counters.Dispatches >= 2);
        Assert.Equal(1, device.Counters.Submissions);
    }

    /// <summary>A changed selection replaces the old component assets even when scene content is unchanged.</summary>
    /// <returns>The completed selection and reuse checks.</returns>
    [Fact]
    public async Task ChangedSelectionReplacesRetainedAssetsAsync()
    {
        using var device = new CpuGraphicsDevice();
        using var resources = new DrawingPipelineResources2D(device);
        TextureDesc description = Description();
        using IGraphicsTexture texture = device.CreateTexture(description);
        await using var session = new GraphicsPipelineSession(device, new GraphicsSessionLayoutBuilder().Build(), new());
        bool scanline = true;
        using DrawingRenderer2D renderer = new DrawingPipelineBuilder2D()
            .Select(_ => scanline, DrawingPipelineComponents2D.GpuScanline)
            .Build(session);
        using var scene = new DrawingScene2D();
        scene.Insert(scene.Root, 0, Recording(pathsOnly: true));
        var definition = new Definition(renderer, resources);
        var target = new DrawingTarget2D { Description = description, Image = new(texture, TextureState.Undefined, default), LoadOp = AttachmentLoadOp.Clear };
        for (int frame = 0; frame < 4; frame++)
        {
            scanline = frame != 1;
            device.ResetCounters();
            using DrawingSceneReadLease2D read = scene.Borrow();
            await session.ExecuteAsync(definition, (read, target));
            Assert.Equal(scanline, device.Counters.Dispatches > 0);
            if (frame == 3)
            {
                Assert.Equal(0, device.Counters.UploadedBytes);
            }
            else
            {
                Assert.True(device.Counters.UploadedBytes > 0);
            }
        }
    }

    private static TextureDesc Description() => new() { Width = 64, Height = 48, Format = TextureFormat.Rgba8Srgb, Usage = TextureUsage.RenderAttachment };

    private static DrawList2D Recording(bool pathsOnly = false)
    {
        var path = new PathBuilder2D();
        path.MoveTo(new(2, 2));
        path.LineTo(new(20, 2));
        path.LineTo(new(20, 20));
        path.LineTo(new(2, 20));
        path.Close();
        Path2D geometry = path.Build();
        var canvas = new Canvas2D();
        canvas.Begin();
        if (pathsOnly)
        {
            canvas.FillPath(geometry, new SRgba<float>(1, 0, 0, 0.5f));
            return canvas.End();
        }

        canvas.FillRect(new(0, 0, 24, 24), new SRgba<float>(0, 0, 1, 1));
        canvas.FillPath(geometry, new SRgba<float>(1, 0, 0, 0.5f));
        canvas.FillRect(new(1, 1, 12, 12), new SRgba<float>(0, 1, 0, 0.5f));
        canvas.FillPath(geometry, new SRgba<float>(1, 1, 0, 0.5f));
        canvas.FillRect(new(2, 2, 4, 4), new SRgba<float>(1, 1, 1, 1));
        return canvas.End();
    }

    private sealed class Definition(DrawingRenderer2D renderer, DrawingPipelineResources2D resources) : IGraphicsPipelineDefinition<(DrawingSceneReadLease2D Scene, DrawingTarget2D Target)>
    {
        public void AppendTo(GraphicsPipelineBuilder builder, (DrawingSceneReadLease2D Scene, DrawingTarget2D Target) input, CancellationToken cancellationToken = default)
            => renderer.AppendTo(builder, input.Scene, input.Target, resources, cancellationToken);
    }
}
