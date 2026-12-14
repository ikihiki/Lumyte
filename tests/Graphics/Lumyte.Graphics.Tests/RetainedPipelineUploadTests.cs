using System.Numerics;
using Lumyte.Graphics.Abstractions;
using Lumyte.Graphics.Benchmarks.Testing;
using Lumyte.Graphics.Drawing2D;
using Lumyte.Graphics.Drawing2D.RenderGraph;
using Lumyte.Graphics.ImageEffects;
using Lumyte.Graphics.Pipelines;
using Lumyte.Mathematics.Colors;
using Xunit;

namespace Lumyte.Graphics.Tests;

/// <summary>Checks revision-driven stable node pages through the public common pipeline path.</summary>
public sealed class RetainedPipelineUploadTests
{
    /// <summary>Camera movement changes draw placement without retransferring local analytic geometry.</summary>
    /// <param name="pathGeometry">Uses the general path record instead of a simple primitive.</param>
    /// <param name="unbounded">Disables scene culling without disabling local geometry reuse.</param>
    /// <param name="transformed">Uses an affine local placement and translated scope.</param>
    /// <returns>The completed camera checks.</returns>
    [Theory]
    [InlineData(false, false, false)]
    [InlineData(true, false, false)]
    [InlineData(true, true, false)]
    [InlineData(true, true, true)]
    public async Task ScopedCameraReusesGeometryAsync(bool pathGeometry, bool unbounded, bool transformed)
    {
        using var device = new CpuGraphicsDevice();
        using var resources = new DrawingPipelineResources2D(device);
        TextureDesc description = Description();
        using IGraphicsTexture target = device.CreateTexture(description);
        await using var session = new GraphicsPipelineSession(device, new GraphicsSessionLayoutBuilder().Build(), new());
        using DrawingRenderer2D renderer = new StandardDrawingPipelineBuilder2D().Build(session);
        using var scene = new DrawingScene2D();
        DrawingViewport2D viewport = scene.AddViewport(scene.Root, 0, new(8, 0, 32, 4));
        DrawList2D content = Content(0, 1);
        if (pathGeometry)
        {
            var canvas = new Canvas2D();
            canvas.Begin();
            var path = new PathBuilder2D();
            path.MoveTo(new(0, 0));
            path.LineTo(new(8, 0));
            path.LineTo(new(8, 4));
            path.LineTo(new(0, 4));
            path.Close();
            canvas.FillPath(path.Build(), new SRgba<float>(1, 0, 0, 1));
            content = canvas.End();
        }

        DrawingNodeId2D node = viewport.Insert(0, content, unbounded ? null : new(0, 0, 8, 4));
        if (transformed)
        {
            var clip = new PathBuilder2D();
            clip.MoveTo(new(0, 0));
            clip.LineTo(new(8, 0));
            clip.LineTo(new(0, 4));
            clip.Close();
            scene.SetClip(node, clip.Build());
            scene.SetClip(scene.Root, clip.Build());
            scene.SetTransform(node, Matrix3x2.CreateRotation(0.1f) * Matrix3x2.CreateTranslation(0.5f, 0));
            scene.SetTransform(viewport.Node, Matrix3x2.CreateRotation(0.1f) * Matrix3x2.CreateScale(1.2f, 0.8f) * Matrix3x2.CreateTranslation(3, 0));
            viewport.SetBounds(new(8.13f, 0.17f, 32.27f, 3.63f));
        }

        var definition = new Definition(renderer, resources);
        await FrameAsync(session, definition, scene, Target(target, description));
        viewport.SetCamera(new(2, 0, 1));
        device.ResetCounters();
        await FrameAsync(session, definition, scene, Target(target, description));
        Assert.Equal(0, device.Counters.UploadedBytes);
        Assert.Equal(0, device.Counters.Copies);
        viewport.SetBounds(new(10, 0, 30, 4));
        device.ResetCounters();
        await FrameAsync(session, definition, scene, Target(target, description));
        Assert.Equal(0, device.Counters.UploadedBytes);
    }

    /// <summary>A cache attachment can reuse the output geometry until its dimensions change.</summary>
    /// <returns>The completed upload checks.</returns>
    [Fact]
    public async Task AttachmentUsageChangesReuseGeometryAsync()
    {
        using var device = new CpuGraphicsDevice();
        using var resources = new DrawingPipelineResources2D(device);
        TextureDesc output = Description() with { Usage = TextureUsage.RenderAttachment | TextureUsage.CopySource };
        TextureDesc cache = Description();
        TextureDesc resized = cache with { Width = 128 };
        using IGraphicsTexture destination = device.CreateTexture(output);
        using IGraphicsTexture cached = device.CreateTexture(cache);
        using IGraphicsTexture larger = device.CreateTexture(resized);
        await using var session = new GraphicsPipelineSession(device, new GraphicsSessionLayoutBuilder().Build(), new());
        using DrawingRenderer2D renderer = new StandardDrawingPipelineBuilder2D().Build(session);
        using var scene = new DrawingScene2D();
        scene.Insert(scene.Root, 0, Content(0, 1));
        var definition = new Definition(renderer, resources);
        await FrameAsync(session, definition, scene, Target(destination, output));
        Assert.True(device.Counters.UploadedBytes > 0);

        device.ResetCounters();
        await FrameAsync(session, definition, scene, Target(cached, cache));
        Assert.True(device.DrawnInstances > 0);
        Assert.Equal(0, device.Counters.UploadedBytes);
        Assert.Equal(0, device.Counters.Copies);

        device.ResetCounters();
        await FrameAsync(session, definition, scene, Target(larger, resized));
        Assert.True(device.Counters.UploadedBytes > 0);
    }

    /// <summary>Higher magnification refreshes curved geometry once; panning and lower precision requests reuse it.</summary>
    /// <returns>The completed precision-band checks.</returns>
    [Fact]
    public async Task ScopedCurvePrecisionBandRefreshesOnlyWhenNeededAsync()
    {
        using var device = new CpuGraphicsDevice();
        using var resources = new DrawingPipelineResources2D(device);
        TextureDesc description = Description();
        using IGraphicsTexture target = device.CreateTexture(description);
        await using var session = new GraphicsPipelineSession(device, new GraphicsSessionLayoutBuilder().Build(), new());
        using DrawingRenderer2D renderer = new StandardDrawingPipelineBuilder2D().Build(session);
        using var scene = new DrawingScene2D();
        DrawingViewport2D viewport = scene.AddViewport(scene.Root, 0, new(0, 0, 64, 4));
        var path = new PathBuilder2D();
        path.MoveTo(new(0, 0));
        path.CubicTo(new(0, 1), new(1, 1), new(1, 0));
        path.Close();
        Path2D curve = path.Build();
        var canvas = new Canvas2D();
        canvas.Begin();
        canvas.ClipPath(curve);
        canvas.FillPath(curve, new SRgba<float>(1, 0, 0, 1));
        viewport.Insert(0, canvas.End(), new(0, 0, 1, 1));
        var definition = new Definition(renderer, resources);
        await FrameAsync(session, definition, scene, Target(target, description));
        viewport.SetCamera(new(0, 0.5, 256));
        device.ResetCounters();
        await FrameAsync(session, definition, scene, Target(target, description));
        Assert.True(device.Counters.UploadedBytes > 0);
        viewport.SetCamera(new(0.01, 0.5, 256));
        device.ResetCounters();
        await FrameAsync(session, definition, scene, Target(target, description));
        Assert.Equal(0, device.Counters.UploadedBytes);
        viewport.SetCamera(new(0.01, 0.5, 128));
        device.ResetCounters();
        await FrameAsync(session, definition, scene, Target(target, description));
        Assert.Equal(0, device.Counters.UploadedBytes);
    }

    /// <summary>Session pressure evicts invisible pages without deleting logical scene nodes.</summary>
    /// <returns>The completed bounded traversal.</returns>
    [Fact]
    public async Task ScopedOffscreenPagesEvictUnderSessionBudgetAsync()
    {
        using var device = new CpuGraphicsDevice();
        using var resources = new DrawingPipelineResources2D(device);
        TextureDesc description = Description();
        using IGraphicsTexture target = device.CreateTexture(description);
        await using var session = new GraphicsPipelineSession(device, new GraphicsSessionLayoutBuilder().Build(), new() { MaxResidentBytes = 262144 });
        using DrawingRenderer2D renderer = new StandardDrawingPipelineBuilder2D().Build(session);
        using var scene = new DrawingScene2D();
        DrawingViewport2D viewport = scene.AddViewport(scene.Root, 0, new(0, 0, 8, 4));
        DrawList2D content = Content(0, 128);
        for (int i = 0; i < 64; i++)
        {
            DrawingNodeId2D node = viewport.Insert(i, content, new(0, 0, 8, 4));
            viewport.SetWorldOffset(node, new(i * 100, 0));
        }

        var definition = new Definition(renderer, resources);
        for (int i = 0; i < 64; i++)
        {
            viewport.SetCamera(new(i * 100, 0, 1));
            await FrameAsync(session, definition, scene, Target(target, description));
        }

        viewport.SetCamera(new(0, 0, 1));
        device.ResetCounters();
        await FrameAsync(session, definition, scene, Target(target, description));
        Assert.True(device.Counters.UploadedBytes > 0);
        using DrawingSceneReadLease2D lease = scene.Borrow();
        Assert.Equal(64, ((IDrawingSceneSource2D)lease).Entries.Count);
    }

    /// <summary>Unchanged completed frames write no slots or geometry, while local revisions transfer only their node pages.</summary>
    /// <returns>The completed scene checks.</returns>
    [Fact]
    public async Task UnchangedAndLocalEditsUseStablePagesAsync()
    {
        using var device = new CpuGraphicsDevice();
        using var resources = new DrawingPipelineResources2D(device);
        TextureDesc description = Description();
        using IGraphicsTexture target = device.CreateTexture(description);
        await using var session = new GraphicsPipelineSession(device, new GraphicsSessionLayoutBuilder().Build(), new());
        using DrawingRenderer2D renderer = new StandardDrawingPipelineBuilder2D().Build(session);
        using var scene = new DrawingScene2D();
        DrawingNodeId2D[] nodes = Enumerable.Range(0, 4).Select(index => scene.Insert(scene.Root, index, Content(index, 1))).ToArray();
        var definition = new Definition(renderer, resources, repeat: true);
        DrawingTarget2D destination = Target(target, description);
        await FrameAsync(session, definition, scene, destination);
        long full = device.Counters.UploadedBytes;
        long copies = device.Counters.Copies;
        Assert.True(full > 0);
        device.ResetCounters();
        await FrameAsync(session, definition, scene, destination);
        Assert.Equal(0, device.Counters.UploadedBytes);
        Assert.Equal(0, device.Counters.Copies);
        Assert.Equal(0, device.ArgumentWrites);
        scene.ReplaceContent(nodes[1], Content(1, 1, blue: true));
        device.ResetCounters();
        await FrameAsync(session, definition, scene, destination);
        Assert.InRange(device.Counters.UploadedBytes, 1, full - 1);
        Assert.InRange(device.Counters.Copies, 1, copies - 1);
        Assert.Equal(0, device.ArgumentWrites);
        scene.SetTransform(nodes[2], Matrix3x2.CreateTranslation(1, 0));
        device.ResetCounters();
        await FrameAsync(session, definition, scene, destination);
        Assert.InRange(device.Counters.UploadedBytes, 1, full - 1);
        scene.ReplaceContent(nodes[1], Content(1, 64, blue: true));
        device.ResetCounters();
        await FrameAsync(session, definition, scene, destination);
        Assert.True(device.ArgumentWrites > 0);
        device.ResetCounters();
        await FrameAsync(session, definition, scene, destination);
        Assert.Equal(0, device.Counters.UploadedBytes);
        Assert.Equal(0, device.Counters.Copies);
        Assert.Equal(0, device.ArgumentWrites);
        scene.Move(nodes[1], scene.Root, 3);
        device.ResetCounters();
        await FrameAsync(session, definition, scene, destination);
        Assert.Equal(0, device.Counters.UploadedBytes);
        scene.Remove(nodes[0]);
        device.ResetCounters();
        await FrameAsync(session, definition, scene, destination);
        Assert.Equal(0, device.Counters.UploadedBytes);
        await session.ResetAsync();
        device.ResetCounters();
        await FrameAsync(session, definition, scene, destination);
        Assert.True(device.Counters.UploadedBytes > 0);
        Assert.True(device.ArgumentWrites > 0);
    }

    /// <summary>Successful execution automatically retains clean content; cancellation and foreign sessions cannot publish changes.</summary>
    /// <returns>The completed failure checks.</returns>
    [Fact]
    public async Task CompletedExecutionAndCanceledForeignCallsPreserveStateAsync()
    {
        using var device = new CpuGraphicsDevice();
        using var resources = new DrawingPipelineResources2D(device);
        TextureDesc description = Description();
        using IGraphicsTexture target = device.CreateTexture(description);
        await using var session = new GraphicsPipelineSession(device, new GraphicsSessionLayoutBuilder().Build(), new());
        using DrawingRenderer2D renderer = new StandardDrawingPipelineBuilder2D().Build(session);
        using var scene = new DrawingScene2D();
        scene.Insert(scene.Root, 0, Content(0, 1));
        var definition = new Definition(renderer, resources);
        DrawingTarget2D destination = Target(target, description);
        await FrameAsync(session, definition, scene, destination);
        device.ResetCounters();
        await FrameAsync(session, definition, scene, destination);
        Assert.Equal(0, device.Counters.UploadedBytes);
        using (DrawingSceneReadLease2D lease = scene.Borrow())
        {
            await Assert.ThrowsAnyAsync<OperationCanceledException>(() => session.ExecuteAsync(definition, (lease, destination), new CancellationToken(true)).AsTask());
        }

        await session.ResetAsync();
        device.ResetCounters();
        await FrameAsync(session, definition, scene, destination);
        Assert.True(device.Counters.UploadedBytes > 0);
        await using var other = new GraphicsPipelineSession(device, new GraphicsSessionLayoutBuilder().Build(), new());
        using DrawingSceneReadLease2D foreignLease = scene.Borrow();
        device.ResetCounters();
        await Assert.ThrowsAsync<InvalidOperationException>(() => other.ExecuteAsync(definition, (foreignLease, destination)).AsTask());
        Assert.Equal(0, device.Counters.UploadedBytes);
    }

    /// <summary>Retained nodes compose with effects and another renderer without transferring their ownership.</summary>
    /// <returns>The completed common-graph checks.</returns>
    [Fact]
    public async Task RetainedFacadeComposesAndDisposesIndependentlyAsync()
    {
        using var device = new CpuGraphicsDevice();
        using var resources = new DrawingPipelineResources2D(device);
        TextureDesc description = Description();
        using IGraphicsTexture target = device.CreateTexture(description);
        await using var session = new GraphicsPipelineSession(device, new GraphicsSessionLayoutBuilder().Build(), new());
        using DrawingRenderer2D first = new StandardDrawingPipelineBuilder2D().Build(session);
        using DrawingRenderer2D second = new StandardDrawingPipelineBuilder2D().Build(session);
        using var scene = new DrawingScene2D();
        DrawingNodeId2D node = scene.Insert(scene.Root, 0, Content(0, 1));
        var lifetime = new Lifetime();
        var definition = new Effects(first, second, resources, description, lifetime);
        for (int frame = 0; frame < 3; frame++)
        {
            if (frame == 2)
            {
                scene.ReplaceContent(node, Content(0, 1, blue: true));
            }

            using DrawingSceneReadLease2D lease = scene.Borrow();
            await session.ExecuteAsync(definition, (lease, Target(target, description)));
        }

        long live = device.Counters.LiveResources;
        lifetime.Failures = 1;
        Assert.Throws<InvalidOperationException>(first.Dispose);
        first.Dispose();
        Assert.True(device.Counters.LiveResources < live);
        live = device.Counters.LiveResources;
        second.Dispose();
        Assert.True(device.Counters.LiveResources < live);
    }

    /// <summary>A partially created stable table is rebuilt on retry rather than publishing null registrations.</summary>
    [Fact]
    public void InterruptedPageCreationCanBeRetried()
    {
        using var device = new CpuGraphicsDevice();
        using IGraphicsBuffer<int> buffer = device.CreateBuffer<int>(new() { Count = 4, Usage = BufferUsage.ShaderRead });
        using var canceled = new CancellationTokenSource();
        bool interrupt = true;
        long resident = 0;
        void Reserve(long bytes)
        {
            resident += bytes;
            if (interrupt && bytes > 128)
            {
                canceled.Cancel();
            }
        }

        using var pages = new ArgumentTableOwnedPages(Reserve, bytes => resident -= bytes);
        using (var failed = new ArgumentTablePlan(device) { OwnedPages = pages })
        {
            ShaderResources scope = failed.CreateShaderResources();
            scope.RegisterBuffer(buffer.SliceElements(0, 4), _ => { });
            Assert.ThrowsAny<OperationCanceledException>(() => failed.MaterializeResources([scope], canceled.Token));
        }

        interrupt = false;
        using (var retry = new ArgumentTablePlan(device) { OwnedPages = pages })
        {
            ShaderResources scope = retry.CreateShaderResources();
            IGpuRef<int>? reference = null;
            scope.RegisterBuffer(buffer.SliceElements(0, 4), value => reference = value);
            retry.MaterializeResources([scope]);
            Assert.NotNull(reference);
            Assert.Equal(4ul, reference.Count);
        }

        pages.Dispose();
        Assert.Equal(0, resident);
    }

    /// <summary>Culled scene pages neither transfer nor acknowledge unexecuted changed content.</summary>
    /// <returns>The completed culling checks.</returns>
    [Fact]
    public async Task CulledSceneDoesNotCommitUnexecutedContentAsync()
    {
        using var device = new CpuGraphicsDevice();
        using var resources = new DrawingPipelineResources2D(device);
        TextureDesc description = Description();
        using IGraphicsTexture target = device.CreateTexture(description);
        await using var session = new GraphicsPipelineSession(device, new GraphicsSessionLayoutBuilder().Build(), new());
        using DrawingRenderer2D first = new StandardDrawingPipelineBuilder2D().Build(session);
        using DrawingRenderer2D second = new StandardDrawingPipelineBuilder2D().Build(session);
        using var scene = new DrawingScene2D();
        DrawingNodeId2D node = scene.Insert(scene.Root, 0, Content(0, 1));
        var definition = new Culling(first, second, resources, description);
        for (int frame = 0; frame < 4; frame++)
        {
            definition.Consume = frame % 2 != 0;
            if (frame == 2)
            {
                scene.ReplaceContent(node, Content(0, 1, blue: true));
            }

            device.ResetCounters();
            using DrawingSceneReadLease2D lease = scene.Borrow();
            await session.ExecuteAsync(definition, (lease, Target(target, description)));
            if (definition.Consume)
            {
                Assert.True(device.Counters.UploadedBytes > 0);
            }
            else
            {
                Assert.Equal(0, device.Counters.UploadedBytes);
                Assert.Equal(0, device.Counters.Copies);
            }
        }
    }

    /// <summary>The retained renderer requires no public command-buffer acknowledgment.</summary>
    [Fact]
    public void RetainedAcknowledgmentIsNotPublic()
        => Assert.Null(typeof(DrawingRenderer2D).GetMethod("CompleteRetained"));

    private static TextureDesc Description() => new() { Width = 64, Height = 4, Format = TextureFormat.Rgba16Float, Usage = TextureUsage.RenderAttachment | TextureUsage.Sampled };

    private static DrawingTarget2D Target(IGraphicsTexture texture, TextureDesc description) => new() { Description = description, Image = new(texture, TextureState.Undefined, default), LoadOp = AttachmentLoadOp.Clear };

    private static DrawList2D Content(int node, int count, bool blue = false)
    {
        var canvas = new Canvas2D();
        canvas.Begin();
        for (int index = 0; index < count; index++)
        {
            canvas.FillRect(new(node * 8, 0, 8, 4), new SRgba<float>(blue ? 0 : 1, 0, blue ? 1 : 0, 1));
        }

        return canvas.End();
    }

    private static async Task FrameAsync(GraphicsPipelineSession session, Definition definition, DrawingScene2D scene, DrawingTarget2D target)
    {
        using DrawingSceneReadLease2D lease = scene.Borrow();
        await session.ExecuteAsync(definition, (lease, target));
    }

    private sealed class Effects(DrawingRenderer2D first, DrawingRenderer2D second, DrawingPipelineResources2D resources, TextureDesc description, Lifetime lifetime) : IGraphicsPipelineDefinition<(DrawingSceneReadLease2D Scene, DrawingTarget2D Target)>
    {
        public void AppendTo(GraphicsPipelineBuilder builder, (DrawingSceneReadLease2D Scene, DrawingTarget2D Target) input, CancellationToken cancellationToken = default)
        {
            builder.Retain(lifetime);
            EffectImage image = builder.AppendDrawing(first, input.Scene, description, resources, cancellationToken);
            EffectImage blur = builder.AppendGaussianBlur(image, 3, 3);
            builder.AppendDrawing(second, builder.AppendOpacity(blur, 0.5f), input.Target, resources, cancellationToken: cancellationToken);
        }
    }

    private sealed class Culling(DrawingRenderer2D first, DrawingRenderer2D second, DrawingPipelineResources2D resources, TextureDesc description) : IGraphicsPipelineDefinition<(DrawingSceneReadLease2D Scene, DrawingTarget2D Target)>
    {
        internal bool Consume { get; set; }

        public void AppendTo(GraphicsPipelineBuilder builder, (DrawingSceneReadLease2D Scene, DrawingTarget2D Target) input, CancellationToken cancellationToken = default)
        {
            EffectImage image = builder.AppendDrawing(first, input.Scene, description, resources, cancellationToken);
            if (Consume)
            {
                builder.AppendDrawing(second, image, input.Target, resources, cancellationToken: cancellationToken);
            }
            else
            {
                builder.AddPass("keep-recording", _ => { }).KeepAlive();
            }
        }
    }

    private sealed class Lifetime : IGraphicsPipelineLifetime
    {
        internal int Failures { get; set; }

        public void Validate()
        {
        }

        public void Dispose()
        {
            if (Failures-- > 0)
            {
                throw new InvalidOperationException("injected retained cleanup");
            }
        }
    }

    private sealed class Definition(DrawingRenderer2D renderer, DrawingPipelineResources2D resources, bool repeat = false) : IGraphicsPipelineDefinition<(DrawingSceneReadLease2D Scene, DrawingTarget2D Target)>
    {
        public void AppendTo(GraphicsPipelineBuilder builder, (DrawingSceneReadLease2D Scene, DrawingTarget2D Target) input, CancellationToken cancellationToken = default)
        {
            renderer.AppendTo(builder, input.Scene, input.Target, resources, cancellationToken);
            if (repeat)
            {
                renderer.AppendTo(builder, input.Scene, input.Target, resources, cancellationToken);
            }
        }
    }
}
