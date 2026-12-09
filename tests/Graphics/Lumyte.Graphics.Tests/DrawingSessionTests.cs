using Lumyte.Graphics.Abstractions;
using Lumyte.Graphics.Benchmarks.Testing;
using Lumyte.Graphics.Drawing2D;
using Lumyte.Graphics.Drawing2D.RenderGraph;
using Lumyte.Graphics.ImageEffects;
using Lumyte.Graphics.Pipelines;
using Lumyte.Mathematics.Colors;
using Xunit;

namespace Lumyte.Graphics.Tests;

/// <summary>Exercises repeated renderer admissions without submission.</summary>
public sealed class DrawingSessionTests
{
    /// <summary>Texture-mediated composition keeps both owners stable and releases only the disposed owner's native data.</summary>
    /// <returns>The completed composition checks.</returns>
    [Fact]
    public async Task DistinctRenderersComposeAndRetainIndependentAssetsAsync()
    {
        using var device = new CpuGraphicsDevice();
        await using var session = new GraphicsPipelineSession(device, new GraphicsSessionLayoutBuilder().Build(), new());
        using DrawingRenderer2D first = new StandardDrawingPipelineBuilder2D().Build(session);
        using DrawingRenderer2D second = new StandardDrawingPipelineBuilder2D().Build(session);
        using var resources = new DrawingPipelineResources2D(device);
        var desc = new TextureDesc { Width = 8, Height = 8, Format = TextureFormat.Rgba16Float, Usage = TextureUsage.RenderAttachment | TextureUsage.Sampled };
        using IGraphicsTexture intermediate = device.CreateTexture(desc);
        using IGraphicsTexture output = device.CreateTexture(desc);
        using IGraphicsTextureView view = intermediate.CreateView(new());
        using IGraphicsSampler sampler = device.CreateSampler(new());
        var lifetime = new Lifetime();
        var pair = new RendererPair(first, second, lifetime);
        long buffers = 0;
        try
        {
            for (int frame = 0; frame < 6; frame++)
            {
                var source = new Canvas2D();
                source.Begin();
                source.FillRect(new(frame, 0, 2, 2), new SRgba<float>(1, 0, 0, 1));
                var destination = new Canvas2D();
                destination.Begin();
                destination.DrawImage(new(view, sampler), new(0, 0, 8, 8), new(0, 0, 8, 8));
                var initial = new DrawingTextureInput2D(intermediate, pair.SkipFirst ? TextureState.Sampled : TextureState.Undefined, pair.SkipFirst ? new(PipelineStage.VertexShader | PipelineStage.FragmentShader, ResourceAccess.ShaderRead) : default);
                var a = new DrawingRecording2D(source.End(), new() { Description = desc, Image = initial, LoadOp = AttachmentLoadOp.Clear }, resources);
                var b = new DrawingRecording2D(destination.End(), new() { Description = desc, Image = new(output, TextureState.Undefined, default), LoadOp = AttachmentLoadOp.Clear }, resources, imageInput: _ => initial);
                using IGraphicsCommandBuffer commands = device.CreateCommandBuffer(new());
                await session.RecordAsync(pair, (a, b), commands);
                if (frame == 0 || frame == 3)
                {
                    buffers = device.Counters.BufferCreates;
                }
                else
                {
                    Assert.Equal(buffers, device.Counters.BufferCreates);
                }

                if (frame == 2)
                {
                    await session.ResetAsync();
                }

                if (frame == 4)
                {
                    long live = device.Counters.LiveResources;
                    lifetime.Failures = 1;
                    int attempts = lifetime.Attempts;
                    Assert.Throws<InvalidOperationException>(first.Dispose);
                    first.Dispose();
                    first.Dispose();
                    Assert.Equal(attempts + 2, lifetime.Attempts);
                    Assert.True(device.Counters.LiveResources < live);
                    pair.SkipFirst = true;
                }
            }
        }
        finally
        {
            await session.DisposeAsync();
        }
    }

    /// <summary>Checks stable buffers and native preparation, fresh uploads and reset reclamation.</summary>
    /// <returns>The completed recording checks.</returns>
    [Fact]
    public async Task RepeatedAndChangedInputReuseCompatibleAssetsAsync()
    {
        using var device = new CpuGraphicsDevice();
        await using var session = new GraphicsPipelineSession(device, new GraphicsSessionLayoutBuilder().Build(), new());
        using DrawingRenderer2D renderer = new StandardDrawingPipelineBuilder2D().Build(session);
        using var resources = new DrawingPipelineResources2D(device);
        var description = new TextureDesc { Width = 8, Height = 8, Format = TextureFormat.Rgba16Float, Usage = TextureUsage.RenderAttachment | TextureUsage.Sampled };
        using IGraphicsTexture texture = device.CreateTexture(description);
        var target = new DrawingTarget2D { Description = description, Image = new(texture, TextureState.Undefined, default), LoadOp = AttachmentLoadOp.Clear };
        long buffers = 0, shaders = 0, pipelines = 0, uploaded = 0;
        for (int frame = 0; frame < 4; frame++)
        {
            var canvas = new Canvas2D();
            canvas.Begin();
            canvas.FillRect(new(frame, 0, 2, 2), new SRgba<float>(1, 0, 0, 1));
            using IGraphicsCommandBuffer commands = device.CreateCommandBuffer(new());
            await session.RecordAsync(renderer, new DrawingRecording2D(canvas.End(), target, resources), commands);
            if (frame == 0)
            {
                (buffers, shaders, pipelines) = (device.Counters.BufferCreates, device.Counters.ShaderCreates, device.Counters.PipelineCreates);
                Assert.True(buffers > 0);
            }
            else
            {
                Assert.Equal(buffers, device.Counters.BufferCreates);
                Assert.Equal(shaders, device.Counters.ShaderCreates);
                Assert.Equal(pipelines, device.Counters.PipelineCreates);
            }

            Assert.True(device.Counters.UploadedBytes > uploaded);
            uploaded = device.Counters.UploadedBytes;
        }

        var changed = new Canvas2D();
        changed.Begin();
        for (int index = 0; index < 64; index++)
        {
            changed.FillCircle(new(2, 2), 1, new SRgba<float>(0, 1, 0, 1));
        }

        TextureDesc resized = description with { Width = 16, Height = 16 };
        using IGraphicsTexture larger = device.CreateTexture(resized);
        var changedTarget = new DrawingTarget2D { Description = resized, Image = new(larger, TextureState.Undefined, default), LoadOp = AttachmentLoadOp.Clear };
        using (IGraphicsCommandBuffer changedCommands = device.CreateCommandBuffer(new()))
        {
            await session.RecordAsync(renderer, new DrawingRecording2D(changed.End(), changedTarget, resources), changedCommands);
        }

        Assert.True(device.Counters.BufferCreates > buffers);
        Assert.Equal(0, device.Counters.Submissions);
        await session.ResetAsync();
        renderer.Dispose();
        using IGraphicsCommandBuffer rejected = device.CreateCommandBuffer(new());
        var emptyCanvas = new Canvas2D();
        emptyCanvas.Begin();
        DrawList2D empty = emptyCanvas.End();
        await Assert.ThrowsAsync<ObjectDisposedException>(async () => await session.RecordAsync(renderer, new DrawingRecording2D(empty, target, resources), rejected));
        await Assert.ThrowsAsync<ObjectDisposedException>(async () => await session.RecordAsync(renderer, new DrawingRecording2D(empty, target, resources), rejected));
        await session.ResetAsync();
        renderer.Dispose();
    }

    /// <summary>Checks duplicate callsites and independent sessions retain independent mutable storage.</summary>
    /// <returns>The completed recording checks.</returns>
    [Fact]
    public async Task DuplicateInvocationsAndSessionsAreIsolatedAsync()
    {
        using var device = new CpuGraphicsDevice();
        await using var session = new GraphicsPipelineSession(device, new GraphicsSessionLayoutBuilder().Build(), new());
        using DrawingRenderer2D renderer = new StandardDrawingPipelineBuilder2D().Build(session);
        using var resources = new DrawingPipelineResources2D(device);
        var description = new TextureDesc { Width = 8, Height = 8, Format = TextureFormat.Rgba16Float, Usage = TextureUsage.RenderAttachment | TextureUsage.Sampled };
        using IGraphicsTexture texture = device.CreateTexture(description);
        var target = new DrawingTarget2D { Description = description, Image = new(texture, TextureState.Undefined, default), LoadOp = AttachmentLoadOp.Clear };
        var canvas = new Canvas2D();
        canvas.Begin();
        canvas.FillRect(new(0, 0, 2, 2), new SRgba<float>(1, 0, 0, 1));
        var input = new DrawingRecording2D(canvas.End(), target, resources);
        await using var other = new GraphicsPipelineSession(device, new GraphicsSessionLayoutBuilder().Build(), new());
        var definition = new Twice(renderer);
        for (int frame = 0; frame < 2; frame++)
        {
            using IGraphicsCommandBuffer commands = device.CreateCommandBuffer(new());
            long before = device.Counters.BufferCreates;
            await session.RecordAsync(definition, input, commands);
            if (frame == 1)
            {
                Assert.Equal(before, device.Counters.BufferCreates);
            }
        }

        long singleSession = device.Counters.BufferCreates;
        using (IGraphicsCommandBuffer commands = device.CreateCommandBuffer(new()))
        {
            await Assert.ThrowsAsync<InvalidOperationException>(() => other.RecordAsync(definition, input, commands).AsTask());
        }

        Assert.Equal(singleSession, device.Counters.BufferCreates);
        Assert.Equal(0, device.Counters.Submissions);
        await session.ResetAsync();
        using IGraphicsCommandBuffer cancelled = device.CreateCommandBuffer(new());
        await Assert.ThrowsAnyAsync<OperationCanceledException>(async () => await session.RecordAsync(definition, input, cancelled, new CancellationToken(true)));
        await Assert.ThrowsAsync<InvalidOperationException>(async () => await session.RecordAsync(definition, input, cancelled));
        await session.ResetAsync();
        using IGraphicsCommandBuffer retry = device.CreateCommandBuffer(new());
        await session.RecordAsync(definition, input, retry);
        renderer.Dispose();
    }

    /// <summary>Checks canonical boundaries, types, and stable reference identities.</summary>
    [Fact]
    public void StructuralKeysCompareCanonicalSignatures()
    {
        object scope = new();
        static SessionSignature Key(object scope, string first, string second, Type type)
        {
            using var signature = new SessionSignatureBuilder("test");
            signature.AddReference(scope);
            signature.Add(first);
            signature.Add(second);
            signature.AddReference(type);
            return signature.Finish();
        }

        SessionSignature first = Key(scope, "a;b", "c", typeof(int));
        Assert.Equal(first, Key(scope, "a;b", "c", typeof(int)));
        Assert.NotEqual(first, Key(scope, "a", "b;c", typeof(int)));
        Assert.NotEqual(first, Key(scope, "a;b", "c", typeof(float)));
        Assert.NotEqual(first, Key(new object(), "a;b", "c", typeof(int)));
    }

    /// <summary>Partial declaration failure faults admission and cleanup retries only unreleased owners.</summary>
    /// <returns>The completed checks.</returns>
    [Fact]
    public async Task DefinitionFailureAndCleanupRetryAsync()
    {
        using var device = new CpuGraphicsDevice();
        await using var session = new GraphicsPipelineSession(device, new GraphicsSessionLayoutBuilder().Build(), new());
        var first = new Lifetime { Failures = 1 };
        var second = new Lifetime();
        var definition = new FailingDefinition(first, second);
        using IGraphicsCommandBuffer commands = device.CreateCommandBuffer(new());
        await Assert.ThrowsAsync<ArgumentException>(() => session.RecordAsync(definition, 0, commands).AsTask());
        Assert.Equal(1, definition.Calls);
        await Assert.ThrowsAsync<InvalidOperationException>(() => session.RecordAsync(definition, 0, commands).AsTask());
        Assert.Equal(1, definition.Calls);
        await Assert.ThrowsAsync<InvalidOperationException>(() => session.ResetAsync().AsTask());
        await session.ResetAsync();
        Assert.Equal(2, first.Attempts);
        Assert.Equal(1, second.Attempts);
        definition.Fail = false;
        await session.RecordAsync(definition, 0, commands);
    }

    /// <summary>Replacement retires the session reference after host ownership closes.</summary>
    /// <returns>The completed checks.</returns>
    [Fact]
    public async Task NativeServiceReplacementRetiresOldAssetsAsync()
    {
        using var device = new CpuGraphicsDevice();
        await using var session = new GraphicsPipelineSession(device, new GraphicsSessionLayoutBuilder().Build(), new());
        using DrawingRenderer2D renderer = new StandardDrawingPipelineBuilder2D().Build(session);
        var description = new TextureDesc { Width = 8, Height = 8, Format = TextureFormat.Rgba16Float, Usage = TextureUsage.RenderAttachment | TextureUsage.Sampled };
        using IGraphicsTexture texture = device.CreateTexture(description);
        var target = new DrawingTarget2D { Description = description, Image = new(texture, TextureState.Undefined, default), LoadOp = AttachmentLoadOp.Clear };
        var canvas = new Canvas2D();
        canvas.Begin();
        canvas.FillRect(new(0, 0, 2, 2), new SRgba<float>(1, 0, 0, 1));
        DrawList2D list = canvas.End();
        using var old = new DrawingPipelineResources2D(device);
        using var replacement = new DrawingPipelineResources2D(device);
        using (IGraphicsCommandBuffer commands = device.CreateCommandBuffer(new()))
        {
            await session.RecordAsync(renderer, new DrawingRecording2D(list, target, old), commands);
        }

        long live = device.Counters.LiveResources;
        old.Dispose();
        Assert.Equal(live, device.Counters.LiveResources);
        using (IGraphicsCommandBuffer commands = device.CreateCommandBuffer(new()))
        {
            await session.RecordAsync(renderer, new DrawingRecording2D(list, target, replacement), commands);
        }

        Assert.Equal(live, device.Counters.LiveResources);
        replacement.Dispose();
        await session.ResetAsync();
        Assert.Equal(1, device.Counters.LiveResources); // only the borrowed target
        renderer.Dispose();
    }

    /// <summary>Layer/effect declarations regenerate execution while reusing compatible session storage.</summary>
    /// <returns>The completed checks.</returns>
    [Fact]
    public async Task LayeredEffectsDefinitionRecordsRepeatedlyAsync()
    {
        using var device = new CpuGraphicsDevice();
        await using var session = new GraphicsPipelineSession(device, new GraphicsSessionLayoutBuilder().Build(), new());
        using DrawingRenderer2D renderer = new StandardDrawingPipelineBuilder2D().Build(session);
        using var resources = new DrawingPipelineResources2D(device);
        var description = new TextureDesc { Width = 8, Height = 8, Format = TextureFormat.Rgba16Float, Usage = TextureUsage.RenderAttachment | TextureUsage.Sampled };
        using IGraphicsTexture texture = device.CreateTexture(description);
        var target = new DrawingTarget2D { Description = description, Image = new(texture, TextureState.Undefined, default), LoadOp = AttachmentLoadOp.Clear };
        var canvas = new RenderGraphCanvas2D();
        canvas.Begin();
        canvas.BeginLayer(new() { ContentBounds = new(0, 0, 4, 4), PipelineEffects = ImageEffectPipeline.Create(new OpacityEffect(0.5f)) });
        canvas.FillRect(new(0, 0, 4, 4), new SRgba<float>(1, 0, 0, 1));
        canvas.EndLayer();
        ImageEffectShaders effects = ImageEffectShaders.Embedded;
        var input = new DrawingRecording2D(canvas.End(), target, resources, effects);
        long buffers = 0;
        for (int frame = 0; frame < 2; frame++)
        {
            using IGraphicsCommandBuffer commands = device.CreateCommandBuffer(new());
            await session.RecordAsync(renderer, input, commands);
            if (frame == 0)
            {
                buffers = device.Counters.BufferCreates;
            }
            else
            {
                Assert.Equal(buffers, device.Counters.BufferCreates);
            }
        }

        Assert.True(device.Counters.Draws > 0);
        Assert.Equal(0, device.Counters.Submissions);
        renderer.Dispose();
    }

    /// <summary>Policy changes reinitialize dedicated capacities; repeated invocation owners stay separate.</summary>
    /// <param name="commandPolicy">Select per-command rather than whole-recording policy.</param>
    /// <returns>The completed recording checks.</returns>
    [Theory]
    [InlineData(false)]
    [InlineData(true)]
    public async Task ChangedPolicyWithIdenticalComponentsIsIsolatedAsync(bool commandPolicy)
    {
        using var device = new CpuGraphicsDevice();
        var policy = new DrawingPipelineBuilder2D();
        if (commandPolicy)
        {
            policy.SelectCommand(command => command is FillRectCommand2D { Rect.X: < 1 }, DrawingPipelineBuilder2D.Standard);
            policy.SelectCommand(_ => true, DrawingPipelineBuilder2D.Standard);
        }
        else
        {
            policy.Select(commands => commands[0] is FillRectCommand2D { Rect.X: < 1 }, (builder, input, _) => DrawingPipelineBuilder2D.Standard(builder, input));
            policy.Select(_ => true, (builder, input, _) => DrawingPipelineBuilder2D.Standard(builder, input));
        }

        await using var session = new GraphicsPipelineSession(device, new GraphicsSessionLayoutBuilder().Build(), new());
        using DrawingRenderer2D renderer = policy.Build(session);
        using var resources = new DrawingPipelineResources2D(device);
        var description = new TextureDesc { Width = 8, Height = 8, Format = TextureFormat.Rgba16Float, Usage = TextureUsage.RenderAttachment | TextureUsage.Sampled };
        using IGraphicsTexture texture = device.CreateTexture(description);
        var target = new DrawingTarget2D { Description = description, Image = new(texture, TextureState.Undefined, default), LoadOp = AttachmentLoadOp.Clear };
        var definition = new Twice(renderer);
        long buffers = 0;
        long uploaded = 0;
        for (int frame = 0; frame < 4; frame++)
        {
            var canvas = new Canvas2D();
            canvas.Begin();
            canvas.FillRect(new(frame % 2 == 0 ? 0 : 2, 0, 2, 2), new SRgba<float>(1, 0, 0, 1));
            using IGraphicsCommandBuffer commands = device.CreateCommandBuffer(new());
            await session.RecordAsync(definition, new DrawingRecording2D(canvas.End(), target, resources), commands);
            Assert.True(device.Counters.UploadedBytes > uploaded);
            uploaded = device.Counters.UploadedBytes;
            if (frame == 0)
            {
                buffers = device.Counters.BufferCreates;
            }
            else
            {
                Assert.Equal(buffers, device.Counters.BufferCreates);
            }
        }

        Assert.Equal(0, device.Counters.Submissions);
        renderer.Dispose();
    }

    /// <summary>Reordering content-undefined scratch storage still uploads both current callsites.</summary>
    /// <returns>The completed recording checks.</returns>
    [Fact]
    public async Task ReorderedSameRendererInvocationsReinitializeStorageAsync()
    {
        using var device = new CpuGraphicsDevice();
        await using var session = new GraphicsPipelineSession(device, new GraphicsSessionLayoutBuilder().Build(), new());
        using DrawingRenderer2D renderer = new StandardDrawingPipelineBuilder2D().Build(session);
        using var resources = new DrawingPipelineResources2D(device);
        var description = new TextureDesc { Width = 8, Height = 8, Format = TextureFormat.Rgba16Float, Usage = TextureUsage.RenderAttachment | TextureUsage.Sampled };
        using IGraphicsTexture texture = device.CreateTexture(description);
        var target = new DrawingTarget2D { Description = description, Image = new(texture, TextureState.Undefined, default), LoadOp = AttachmentLoadOp.Clear };
        var inputs = new DrawingRecording2D[2];
        for (int index = 0; index < 2; index++)
        {
            var canvas = new Canvas2D();
            canvas.Begin();
            canvas.FillRect(new(index * 3, 0, 2, 2), new SRgba<float>(index, 1 - index, 0, 1));
            inputs[index] = new(canvas.End(), target, resources);
        }

        var definition = new Sequence(renderer);
        long buffers = 0, bytes = 0, draws = 0, copies = 0;
        for (int frame = 0; frame < 3; frame++)
        {
            using IGraphicsCommandBuffer commands = device.CreateCommandBuffer(new());
            await session.RecordAsync(definition, inputs, commands);
            if (frame == 0)
            {
                buffers = device.Counters.BufferCreates;
                bytes = device.Counters.UploadedBytes;
                draws = device.Counters.Draws;
                copies = device.Counters.Copies;
            }
            else
            {
                Assert.Equal(buffers, device.Counters.BufferCreates);
                Assert.Equal(bytes * (frame + 1), device.Counters.UploadedBytes);
                Assert.Equal(draws * (frame + 1), device.Counters.Draws);
                Assert.Equal(copies * (frame + 1), device.Counters.Copies);
            }

            Array.Reverse(inputs);
        }

        renderer.Dispose();
    }

    /// <summary>Definition recording failures poison admission until safe reset and release their preparation owners.</summary>
    /// <param name="failPreparation">Fails preparation rather than the recording callback.</param>
    /// <returns>The completed checks.</returns>
    [Theory]
    [InlineData(false)]
    [InlineData(true)]
    public async Task DefinitionPreparationAndRecordingFailuresRequireResetAsync(bool failPreparation)
    {
        using var device = new CpuGraphicsDevice();
        await using var session = new GraphicsPipelineSession(device, new GraphicsSessionLayoutBuilder().Build(), new());
        var definition = new WorkFailureDefinition(failPreparation);
        using IGraphicsCommandBuffer failed = device.CreateCommandBuffer(new());
        await Assert.ThrowsAsync<InvalidOperationException>(() => session.RecordAsync(definition, 0, failed).AsTask());
        await Assert.ThrowsAsync<InvalidOperationException>(() => session.RecordAsync(definition, 0, failed).AsTask());
        failed.Dispose();
        await session.ResetAsync();
        Assert.Equal(1, definition.Disposals);
        definition.Fail = false;
        using IGraphicsCommandBuffer retry = device.CreateCommandBuffer(new());
        await session.RecordAsync(definition, 0, retry);
        Assert.Equal(0, device.Counters.Submissions);
    }

    /// <summary>Definition allocation rejects capacity before native buffers and recovers its reservations on reset.</summary>
    /// <returns>The completed checks.</returns>
    [Fact]
    public async Task DefinitionCapacityRejectsBeforeBufferAllocationAsync()
    {
        using var device = new CpuGraphicsDevice();
        await using var session = new GraphicsPipelineSession(device, new GraphicsSessionLayoutBuilder().Build(), new() { MaxResidentBytes = 256 });
        await using (var tooSmall = new GraphicsPipelineSession(device, new GraphicsSessionLayoutBuilder().Build(), new() { MaxResidentBytes = 1 }))
        {
            Assert.Throws<InvalidOperationException>(() => new StandardDrawingPipelineBuilder2D().Build(tooSmall));
        }

        using DrawingRenderer2D renderer = new StandardDrawingPipelineBuilder2D().Build(session);
        using var resources = new DrawingPipelineResources2D(device);
        var description = new TextureDesc { Width = 8, Height = 8, Format = TextureFormat.Rgba16Float, Usage = TextureUsage.RenderAttachment };
        using IGraphicsTexture texture = device.CreateTexture(description);
        var target = new DrawingTarget2D { Description = description, Image = new(texture, TextureState.Undefined, default), LoadOp = AttachmentLoadOp.Clear };
        var canvas = new Canvas2D();
        canvas.Begin();
        canvas.FillRect(new(0, 0, 4, 4), new SRgba<float>(1, 0, 0, 1));
        var input = new DrawingRecording2D(canvas.End(), target, resources);
        for (int attempt = 0; attempt < 2; attempt++)
        {
            using IGraphicsCommandBuffer commands = device.CreateCommandBuffer(new());
            await Assert.ThrowsAsync<InvalidOperationException>(() => session.RecordAsync(renderer, input, commands).AsTask());
            Assert.Equal(0, device.Counters.BufferCreates);
            commands.Dispose();
            await session.ResetAsync();
        }

        renderer.Dispose();
    }

    /// <summary>Interleaved renderer scopes preserve their own allocations and retire only their own recordings.</summary>
    /// <returns>The completed lifetime checks.</returns>
    [Fact]
    public async Task BoundRenderersRetainIsolatedStorageAndRetryReleaseAsync()
    {
        using var device = new CpuGraphicsDevice();
        await using var session = new GraphicsPipelineSession(device, new GraphicsSessionLayoutBuilder().Build(), new());
        using DrawingRenderer2D first = new StandardDrawingPipelineBuilder2D().Build(session);
        using DrawingRenderer2D second = new StandardDrawingPipelineBuilder2D().Build(session);
        using var resources = new DrawingPipelineResources2D(device);
        var description = new TextureDesc { Width = 8, Height = 8, Format = TextureFormat.Rgba16Float, Usage = TextureUsage.RenderAttachment };
        using IGraphicsTexture texture = device.CreateTexture(description);
        var target = new DrawingTarget2D { Description = description, Image = new(texture, TextureState.Undefined, default), LoadOp = AttachmentLoadOp.Clear };
        var canvas = new Canvas2D();
        canvas.Begin();
        canvas.FillRect(new(0, 0, 2, 2), new SRgba<float>(1, 0, 0, 1));
        var input = new DrawingRecording2D(canvas.End(), target, resources);
        var lifetime = new Lifetime();
        var definition = new RetainedRenderer(first, lifetime);
        var secondLifetime = new Lifetime();
        var secondDefinition = new RetainedRenderer(second, secondLifetime);
        using IGraphicsCommandBuffer commands = device.CreateCommandBuffer(new());
        await session.RecordAsync(definition, input, commands);
        using IGraphicsCommandBuffer otherCommands = device.CreateCommandBuffer(new());
        await session.RecordAsync(secondDefinition, input, otherCommands);
        long allocated = device.Counters.BufferCreates;
        using IGraphicsCommandBuffer firstAgain = device.CreateCommandBuffer(new());
        await session.RecordAsync(definition, input, firstAgain);
        Assert.Equal(allocated, device.Counters.BufferCreates);
        lifetime.Failures = 1;
        lifetime.OnDispose = () => Assert.Throws<InvalidOperationException>(() => session.CreateBuilder());
        int attempts = lifetime.Attempts;
        long live = device.Counters.LiveResources;
        Assert.Throws<InvalidOperationException>(first.Dispose);
        Assert.Equal(attempts + 1, lifetime.Attempts);
        first.Dispose();
        first.Dispose();
        Assert.Equal(attempts + 2, lifetime.Attempts);
        Assert.True(device.Counters.LiveResources < live);
        Assert.Equal(0, secondLifetime.Attempts);
        using IGraphicsCommandBuffer repeated = device.CreateCommandBuffer(new());
        await session.RecordAsync(secondDefinition, input, repeated);
        Assert.Equal(allocated, device.Counters.BufferCreates);
        await session.ResetAsync();
        using IGraphicsCommandBuffer resetCommands = device.CreateCommandBuffer(new());
        await session.RecordAsync(secondDefinition, input, resetCommands);
        Assert.True(device.Counters.BufferCreates > allocated);

        await session.DisposeAsync();
        Assert.Throws<ObjectDisposedException>(() => new StandardDrawingPipelineBuilder2D().Build(session));
        using var foreign = new GraphicsPipelineBuilder(device);
        Assert.Throws<ObjectDisposedException>(() => second.AppendTo(foreign, input));
        second.Dispose();
    }

    /// <summary>Foreign sessions and unassociated builders fail without native allocation.</summary>
    /// <returns>The completed admission checks.</returns>
    [Fact]
    public async Task BoundRendererRejectsForeignAndMissingSessionAsync()
    {
        using var device = new CpuGraphicsDevice();
        await using var session = new GraphicsPipelineSession(device, new GraphicsSessionLayoutBuilder().Build(), new());
        await using var other = new GraphicsPipelineSession(device, new GraphicsSessionLayoutBuilder().Build(), new());
        using DrawingRenderer2D renderer = new StandardDrawingPipelineBuilder2D().Build(session);
        using var resources = new DrawingPipelineResources2D(device);
        var description = new TextureDesc { Width = 8, Height = 8, Format = TextureFormat.Rgba16Float, Usage = TextureUsage.RenderAttachment };
        using IGraphicsTexture texture = device.CreateTexture(description);
        var target = new DrawingTarget2D { Description = description, Image = new(texture, TextureState.Undefined, default), LoadOp = AttachmentLoadOp.Clear };
        var canvas = new Canvas2D();
        canvas.Begin();
        canvas.FillRect(new(0, 0, 2, 2), new SRgba<float>(1, 0, 0, 1));
        var input = new DrawingRecording2D(canvas.End(), target, resources);
        using var missing = new GraphicsPipelineBuilder(device);
        using GraphicsPipelineBuilder foreign = other.CreateBuilder();
        Assert.Throws<InvalidOperationException>(() => renderer.AppendTo(missing, input));
        Assert.Throws<InvalidOperationException>(() => renderer.AppendTo(foreign, input));
        using IGraphicsCommandBuffer commands = device.CreateCommandBuffer(new());
        await Assert.ThrowsAsync<InvalidOperationException>(() => other.RecordAsync(renderer, input, commands).AsTask());
        Assert.Equal(0, device.Counters.BufferCreates);
        await session.RecordAsync(renderer, input, commands);
        renderer.Dispose();
    }

    private sealed class RetainedRenderer(DrawingRenderer2D renderer, Lifetime lifetime) : IGraphicsPipelineDefinition<DrawingRecording2D>
    {
        public void AppendTo(GraphicsPipelineBuilder pipeline, DrawingRecording2D input, CancellationToken cancellationToken = default)
        {
            renderer.AppendTo(pipeline, input, cancellationToken);
            pipeline.Retain(lifetime);
        }
    }

    private sealed class WorkFailureDefinition(bool failPreparation) : IGraphicsPipelineDefinition<int>, IGraphicsPipelinePreparation
    {
        public bool Fail { get; set; } = true;

        public int Disposals { get; private set; }

        public void AppendTo(GraphicsPipelineBuilder pipeline, int input, CancellationToken cancellationToken = default)
        {
            pipeline.Retain(this);
            pipeline.AddPass("work", _ =>
            {
                if (Fail && !failPreparation)
                {
                    throw new InvalidOperationException("injected recording failure");
                }
            }).KeepAlive();
        }

        public void Validate()
        {
        }

        public void Prepare(GraphicsPipelinePreparationContext context)
        {
            if (Fail && failPreparation)
            {
                throw new InvalidOperationException("injected preparation failure");
            }
        }

        public void Dispose() => Disposals++;
    }

    private sealed class Sequence(DrawingRenderer2D renderer) : IGraphicsPipelineDefinition<DrawingRecording2D[]>
    {
        public void AppendTo(GraphicsPipelineBuilder pipeline, DrawingRecording2D[] input, CancellationToken cancellationToken = default)
        {
            foreach (DrawingRecording2D recording in input)
            {
                renderer.AppendTo(pipeline, recording, cancellationToken);
            }
        }
    }

    private sealed class Lifetime : IGraphicsPipelineLifetime
    {
        public Action? OnDispose { get; set; }

        public int Failures { get; set; }

        public int Attempts { get; private set; }

        public void Validate()
        {
        }

        public void Dispose()
        {
            OnDispose?.Invoke();
            Attempts++;
            if (Failures-- > 0)
            {
                throw new InvalidOperationException("injected cleanup");
            }
        }
    }

    private sealed class FailingDefinition(Lifetime first, Lifetime second) : IGraphicsPipelineDefinition<int>
    {
        public int Calls { get; private set; }

        public bool Fail { get; set; } = true;

        public void AppendTo(GraphicsPipelineBuilder pipeline, int input, CancellationToken cancellationToken = default)
        {
            Calls++;
            if (!Fail)
            {
                return;
            }

            pipeline.Retain(first);
            pipeline.Retain(second);
            throw new ArgumentException("injected declaration");
        }
    }

    private sealed class Twice(DrawingRenderer2D renderer) : IGraphicsPipelineDefinition<DrawingRecording2D>
    {
        public void AppendTo(GraphicsPipelineBuilder pipeline, DrawingRecording2D input, CancellationToken cancellationToken = default)
        {
            renderer.AppendTo(pipeline, input, cancellationToken);
            renderer.AppendTo(pipeline, input, cancellationToken);
        }
    }

    private sealed class RendererPair(DrawingRenderer2D first, DrawingRenderer2D second, Lifetime lifetime) : IGraphicsPipelineDefinition<(DrawingRecording2D First, DrawingRecording2D Second)>
    {
        internal bool SkipFirst { get; set; }

        public void AppendTo(GraphicsPipelineBuilder pipeline, (DrawingRecording2D First, DrawingRecording2D Second) input, CancellationToken cancellationToken = default)
        {
            if (!SkipFirst)
            {
                first.AppendTo(pipeline, input.First, cancellationToken);
            }

            second.AppendTo(pipeline, input.Second, cancellationToken);
            pipeline.Retain(lifetime);
        }
    }
}
