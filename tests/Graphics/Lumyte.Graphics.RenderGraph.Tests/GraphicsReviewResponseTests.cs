using Lumyte.Graphics.Abstractions;
using Lumyte.Graphics.Pipelines;
using Xunit;

namespace Lumyte.Graphics.RenderGraph.Tests;

/// <summary>Public-path reproductions for reviewed completion, upload and output-retention defects.</summary>
public sealed class GraphicsReviewResponseTests
{
    /// <summary>Every child terminal, including nested unused reference terminals, completes before the parent.</summary>
    /// <param name="nested">Whether the reference terminal belongs to an inner child.</param>
    /// <returns>The completed recording.</returns>
    [Theory]
    [InlineData(false)]
    [InlineData(true)]
    public async Task ChildReferenceTerminalsCompleteBeforeParentAsync(bool nested)
    {
        var events = new List<string>();
        var shape = new GraphicsShape<int>([]);
        var root = new GraphicsStageContract<int, int>(shape, shape, [], [], GraphicsStageEffects.None, inputProjection: _ => 1);
        var reference = new GraphicsStageContract<int, int>(shape, shape, [], [], GraphicsStageEffects.Observable, references: [GraphicsReferenceRequirement.Sampler(new())]);
        var plain = new GraphicsStageContract<int, int>(shape, shape, [], [], GraphicsStageEffects.Observable);
        var author = new GraphicsPipelineTemplateBuilder();
        GraphicsValue<int> input = author.Input(new GraphicsInputStage<int, int>(root));
        GraphicsValue<int> joined = author.SubPipeline("outer", input, child =>
        {
            if (nested)
            {
                child.SubPipeline("inner", child.Input, inner =>
                {
                    inner.Stage("reference-a", inner.Input, new GraphicsCpuStage<int, int>(reference, (_, value) =>
                    {
                        events.Add("a");
                        return value;
                    }));
                    return inner.Input;
                });
            }
            else
            {
                child.Stage("reference-a", child.Input, new GraphicsCpuStage<int, int>(reference, (_, value) =>
                    {
                        events.Add("a");
                        return value;
                    }));
            }

            child.Stage("reference-b", child.Input, new GraphicsCpuStage<int, int>(reference, (_, value) =>
                    {
                        events.Add("b");
                        return value;
                    }));
            return child.Input;
        });
        GraphicsValue<int> output = author.Stage("parent", joined, new GraphicsCpuStage<int, int>(plain, (_, value) =>
        {
            Assert.Contains("a", events);
            Assert.Contains("b", events);
            events.Add("parent");
            return value;
        }));
        using GraphicsPipelineTemplate<int, int> template = author.Compile<int, int>(output);
        using var execution = new GraphicsPipelineBuilder(new TestDevice());
        execution.Invoke(template, 0);
        using CompiledGraphicsPipeline plan = execution.Compile();
        using var commands = new RecordingCommands();
        await plan.RecordAsync(commands);
        Assert.Equal(new[] { "a", "b", "parent" }, events);
        commands.Dispose();
    }

    /// <summary>Faulted or canceled reference terminals never release the child join to its consumer.</summary>
    /// <param name="cancel">Whether the terminal cancels rather than faults.</param>
    /// <returns>The completed failure and retirement checks.</returns>
    [Theory]
    [InlineData(false)]
    [InlineData(true)]
    public async Task FailedChildTerminalPreventsParentAndRetainsOwnersAsync(bool cancel)
    {
        var owner = new RetryOwner();
        var entered = new TaskCompletionSource(TaskCreationOptions.RunContinuationsAsynchronously);
        var pending = new TaskCompletionSource<int>(TaskCreationOptions.RunContinuationsAsynchronously);
        var failure = new InvalidOperationException("child terminal");
        bool parentRan = false;
        var shape = new GraphicsShape<int>([]);
        var root = new GraphicsStageContract<int, int>(shape, shape, [], [], GraphicsStageEffects.None, inputProjection: _ => 1);
        var plain = new GraphicsStageContract<int, int>(shape, shape, [], [], GraphicsStageEffects.Observable);
        var reference = new GraphicsStageContract<int, int>(shape, shape, [], [], GraphicsStageEffects.Observable, references: [GraphicsReferenceRequirement.Sampler(new())]);
        var author = new GraphicsPipelineTemplateBuilder();
        GraphicsValue<int> input = author.Input(new GraphicsInputStage<int, int>(root));
        GraphicsValue<int> joined = author.SubPipeline("child", input, child =>
        {
            child.Stage("owner", child.Input, new GraphicsCpuStage<int, int>(plain, (context, value) =>
            {
                context.Own(owner);
                return value;
            }));
            child.StageAsync("reference-terminal", child.Input, new GraphicsAsyncCpuStage<int, int>(reference, (_, _, _) =>
            {
                entered.SetResult();
                return new(pending.Task);
            }));
            return child.Input;
        });
        GraphicsValue<int> output = author.Stage("parent", joined, new GraphicsCpuStage<int, int>(plain, (_, value) =>
        {
            parentRan = true;
            return value;
        }));
        using GraphicsPipelineTemplate<int, int> template = author.Compile<int, int>(output);
        using var execution = new GraphicsPipelineBuilder(new TestDevice());
        execution.Invoke(template, 0);
        CompiledGraphicsPipeline plan = execution.Compile();
        using var commands = new RecordingCommands();
        Task recording = plan.RecordAsync(commands).AsTask();
        await entered.Task;
        Assert.False(recording.IsCompleted);
        Assert.Throws<InvalidOperationException>(plan.Dispose);
        if (cancel)
        {
            pending.SetCanceled(new CancellationToken(true));
            await Assert.ThrowsAnyAsync<OperationCanceledException>(() => recording);
            Assert.True(recording.IsCanceled);
        }
        else
        {
            pending.SetException(failure);
            Assert.Same(failure, await Assert.ThrowsAsync<InvalidOperationException>(() => recording));
            Assert.True(recording.IsFaulted);
        }

        Assert.Equal(0, owner.Calls);
        commands.Dispose();
        Assert.Throws<InvalidOperationException>(plan.Dispose);
        Assert.Equal(1, owner.Calls);
        plan.Dispose();
        plan.Dispose();
        Assert.Equal(2, owner.Calls);
        Assert.False(parentRan);
    }

    /// <summary>A completed upload owns only its original mapping; failed unmap remains retryable.</summary>
    /// <param name="failUnmap">Whether the first upload unmap fails.</param>
    /// <returns>The completed lifetime regression.</returns>
    [Theory]
    [InlineData(false)]
    [InlineData(true)]
    public async Task UploadOwnerDoesNotUnmapLaterCallerMappingAsync(bool failUnmap)
    {
        using var buffer = new UploadBuffer { FailFirstUnmap = failUnmap };
        var descriptor = GraphicsResourceDescriptor.Buffer(new BufferDesc<uint> { Count = 1, Usage = BufferUsage.CopySource, Memory = MemoryPreference.Upload });
        var native = new GraphicsNativeResourceField<UploadBuffer, IGraphicsBuffer<uint>>("upload", descriptor, value => value, _ => new(TextureState.Undefined, new(PipelineStage.Host, ResourceAccess.HostWrite)));
        var field = new GraphicsResourceField<Input, IGraphicsBuffer<uint>>("upload", descriptor, value => value.Buffer);
        var shape = new GraphicsShape<Input>([field]);
        var root = new GraphicsStageContract<UploadBuffer, Input>(new([native]), shape, [new(field, GraphicsResourceSource.Field(native))], [], GraphicsStageEffects.None, inputProjection: projection => new(projection.Resource(native)));
        var contract = new GraphicsStageContract<Input, int>(shape, new([]), [], [new(field, GraphicsAccessKind.Write, TextureState.Undefined, new(PipelineStage.Host, ResourceAccess.HostWrite), GraphicsResourceRange.Whole)], GraphicsStageEffects.None);
        var author = new GraphicsPipelineTemplateBuilder();
        GraphicsValue<Input> input = author.Input(new GraphicsInputStage<UploadBuffer, Input>(root));
        GraphicsValue<int> output = author.StageAsync("upload", input, new GraphicsAsyncCpuStage<Input, int>(contract, async (context, value, token) =>
        {
            await context.WriteUploadAsync<uint>(value.Buffer, 0, new uint[] { 7 }, token);
            return 1;
        }));
        using GraphicsPipelineTemplate<UploadBuffer, int> template = author.Compile<UploadBuffer, int>(output);
        using var execution = new GraphicsPipelineBuilder();
        execution.Invoke(template, buffer);
        CompiledGraphicsPipeline plan = execution.Compile();
        using var commands = new RecordingCommands();
        if (failUnmap)
        {
            await Assert.ThrowsAsync<InvalidOperationException>(() => plan.RecordAsync(commands).AsTask());
            Assert.True(buffer.IsMapped);
            commands.Dispose();
            plan.Dispose();
            Assert.False(buffer.IsMapped);
            Assert.Equal(2, buffer.Unmaps);
        }
        else
        {
            await plan.RecordAsync(commands);
            Assert.False(buffer.IsMapped);
            commands.Finish();
            commands.Submit();
            commands.Complete();
            await buffer.MapAsync();
            commands.Dispose();
            plan.Dispose();
            Assert.True(buffer.IsMapped);
            Assert.Equal(1, buffer.Unmaps);
            buffer.Unmap();
        }

        int completed = buffer.Unmaps;
        plan.Dispose();
        Assert.Equal(completed, buffer.Unmaps);
    }

    /// <summary>Retention does not request host access or alter the caller's declared final scope.</summary>
    /// <param name="memory">The temporary storage memory policy.</param>
    [Theory]
    [InlineData(MemoryPreference.Automatic)]
    [InlineData(MemoryPreference.Upload)]
    [InlineData(MemoryPreference.Readback)]
    public void MarkBufferOutputDoesNotExportHostRead(MemoryPreference memory)
    {
        var device = new TestDevice();
        using var graph = new RenderGraph(device);
        RenderGraphBuffer<uint> output = graph.CreateBuffer(new BufferDesc<uint> { Count = 4, Usage = BufferUsage.CopyDestination, Memory = memory });
        RenderGraphBuffer<uint> dead = graph.CreateBuffer(new BufferDesc<uint> { Count = 4, Usage = BufferUsage.CopyDestination });
        var write = new BarrierScope(PipelineStage.Copy, ResourceAccess.CopyWrite);
        graph.AddPass("write", _ => { }).UseBuffer(output, write, discard: true);
        graph.AddPass("dead", _ => throw new InvalidOperationException("culled")).UseBuffer(dead, write, discard: true);
        graph.MarkOutput(output);
        using CompiledRenderGraph plan = graph.Compile();
        Assert.Equal(new[] { "write" }, plan.PassNames);
        Assert.Equal(new[] { "dead" }, plan.CulledPassNames);
        using var commands = new RecordingCommands();
        plan.Record(commands);
        Assert.NotNull(plan.GetBuffer(output));
        Assert.Equal(write, plan.GetFinalScope(output));
        Assert.Equal(1, device.Buffers);
        commands.Dispose();
    }

    /// <summary>Shader-data retention has the same output-only semantics and does not allocate dead storage.</summary>
    [Fact]
    public void MarkShaderDataOutputDoesNotExportHostRead()
    {
        var device = new ShaderOutputDevice();
        var artifact = ShaderArtifact.PackTarget(ShaderTarget.Wgsl, ShaderStage.Compute, "main", "metadata", [1], "{}");
        using var graph = new RenderGraph(device);
        RenderGraphShaderData<TestShaderData> output = graph.CreateShaderDataBuffer<TestShaderData>(artifact, 4);
        RenderGraphShaderData<TestShaderData> dead = graph.CreateShaderDataBuffer<TestShaderData>(artifact, 4);
        var write = new BarrierScope(PipelineStage.Copy, ResourceAccess.CopyWrite);
        graph.AddPass("write", _ => { }).UseShaderDataBuffer(output, write, discard: true);
        graph.AddPass("dead", _ => throw new InvalidOperationException("culled")).UseShaderDataBuffer(dead, write, discard: true);
        System.Reflection.MethodInfo? mark = typeof(RenderGraph).GetMethods().SingleOrDefault(method => method.Name == "MarkOutput" && method.GetParameters()[0].ParameterType.IsGenericType && method.GetParameters()[0].ParameterType.GetGenericTypeDefinition() == typeof(RenderGraphShaderData<>));
        Assert.NotNull(mark);
        mark.MakeGenericMethod(typeof(TestShaderData)).Invoke(graph, [output]);
        using CompiledRenderGraph plan = graph.Compile();
        Assert.Equal(new[] { "write" }, plan.PassNames);
        Assert.Equal(new[] { "dead" }, plan.CulledPassNames);
        using var commands = new RecordingCommands();
        plan.Record(commands);
        Assert.Equal(4UL, plan.GetShaderDataBuffer(output).Count);
        Assert.Equal(1, device.ShaderDataCreates);
        Assert.Equal(write, plan.GetFinalScope(output));
        commands.Dispose();
    }

    /// <summary>Output-selection None does not turn result retention into an observable export.</summary>
    [Fact]
    public void UnselectedBufferResultIsCulled()
    {
        var device = new TestDevice();
        using var graph = new RenderGraph(device);
        RenderGraphBuffer<uint> buffer = graph.CreateBuffer(new BufferDesc<uint> { Count = 4, Usage = BufferUsage.CopyDestination, Memory = MemoryPreference.Readback });
        graph.AddPass("write", _ => { }).UseBuffer(buffer, new(PipelineStage.Copy, ResourceAccess.CopyWrite), discard: true);
        graph.MarkOutput(buffer);
        using GraphicsBoundPipelineTemplate template = graph.CompileToTemplate();
        using var execution = new GraphicsPipelineBuilder(device);
        execution.Invoke(template, GraphicsOutputSelection.None);
        using CompiledGraphicsPipeline plan = execution.Compile();
        Assert.Empty(plan.PassNames);
        Assert.Equal(new[] { "write" }, plan.CulledPassNames);
        using var commands = new RecordingCommands();
        plan.Record(commands);
        Assert.Equal(0, device.Buffers);
        commands.Dispose();
    }

    /// <summary>Explicit host exports remain validated independently of result retention.</summary>
    [Fact]
    public void RetainedAutomaticStorageStillRejectsExplicitHostRead()
    {
        using var graph = new RenderGraph(new TestDevice());
        RenderGraphBuffer<uint> buffer = graph.CreateBuffer(new BufferDesc<uint> { Count = 4, Usage = BufferUsage.CopyDestination });
        graph.MarkOutput(buffer);
        Assert.Throws<ArgumentException>(() => graph.ExportBuffer(buffer, new(PipelineStage.Host, ResourceAccess.HostRead)));
    }

    private sealed class ShaderOutputDevice : TestDevice
    {
        internal int ShaderDataCreates { get; private set; }

        public override IGraphicsShaderDataBuffer<T> CreateShaderDataBuffer<T>(ShaderArtifact artifact, ulong count, MemoryPreference memory = MemoryPreference.Automatic)
        {
            ShaderDataCreates++;
            return (IGraphicsShaderDataBuffer<T>)(object)new TestShaderDataBuffer();
        }
    }

    private sealed record Input(GraphicsResourceValue<IGraphicsBuffer<uint>> Buffer);

    private sealed class RetryOwner : IDisposable
    {
        internal int Calls { get; private set; }

        public void Dispose()
        {
            if (++Calls == 1)
            {
                throw new InvalidOperationException("retry owner cleanup");
            }
        }
    }

    private sealed class UploadBuffer : IGraphicsBuffer<uint>
    {
        public ulong Count => 1;

        public ulong SizeInBytes => 4;

        public BufferLayout<uint> Layout => new(4, 4, 1, 1);

        public BufferUsage Usage => BufferUsage.CopySource;

        public MemoryPreference Memory => MemoryPreference.Upload;

        public bool IsMapped { get; private set; }

        internal bool FailFirstUnmap { get; init; }

        internal int Unmaps { get; private set; }

        public BufferSlice<uint> SliceElements(ulong offset, ulong count) => new(this, offset, count);

        public void ValidateByteRange(ulong offset, ulong length)
        {
        }

        public ValueTask MapAsync(CancellationToken cancellationToken = default)
        {
            IsMapped = true;
            return ValueTask.CompletedTask;
        }

        public void Unmap()
        {
            Unmaps++;
            if (FailFirstUnmap && Unmaps == 1)
            {
                throw new InvalidOperationException("retry unmap");
            }

            IsMapped = false;
        }

        public void CopyFrom(ReadOnlySpan<uint> source)
        {
        }

        public void CopyTo(Span<uint> destination) => throw new NotSupportedException();

        public void CopyBytesFrom(ReadOnlySpan<byte> source, ulong offset, ulong length)
        {
        }

        public void CopyBytesTo(Span<byte> destination, ulong offset, ulong length) => throw new NotSupportedException();

        public void Dispose()
        {
        }
    }
}
