using System.Reflection;
using Lumyte.Graphics.Abstractions;
using Lumyte.Graphics.Pipelines;
using Xunit;

namespace Lumyte.Graphics.RenderGraph.Tests;

/// <summary>Exercises real definition expansion through the single common graphics compiler.</summary>
public sealed class GraphicsPipelineTemplateTests
{
    private static TextureDesc Description => new() { Width = 16, Height = 16, Format = TextureFormat.Rgba8Unorm, Usage = TextureUsage.CopySource | TextureUsage.CopyDestination };

    private static BarrierScope Write => new(PipelineStage.Copy, ResourceAccess.CopyWrite);

    private static BarrierScope Read => new(PipelineStage.Copy, ResourceAccess.CopyRead);

    /// <summary>Checks repeated insertion remaps identities while repeated result projection shares.</summary>
    [Fact]
    public void TwoInsertionsHaveFreshResourcesAndPayloads()
    {
        var author = new GraphicsPipelineTemplateBuilder();
        GraphicsTemplateTexture image = author.CreateTexture(Description);
        var allocated = new List<IGraphicsTexture>();
        var payloads = new List<Payload>();
        int records = 0;
        author.AddPass(
            "write",
            context =>
        {
            var payload = new Payload(context.GetTexture(image));
            payloads.Add(payload);
            return payload;
        },
            (context, payload) =>
        {
            Assert.Equal(2, payloads.Count);
            Assert.Same(payload.Texture, context.Context.GetTexture(context.Texture(image)));
            allocated.Add(payload.Texture!);
            records++;
        }).UseTexture(image, TextureState.CopyDestination, Write, discard: true);
        author.MarkOutput(image);
        using GraphicsPipelineTemplate template = author.Compile();
        var device = new TestDevice();
        using var builder = new GraphicsPipelineBuilder(device);
        GraphicsPipelineTemplateInstance first = builder.Invoke(template);
        GraphicsPipelineTemplateInstance second = builder.Invoke(template);
        builder.MarkOutput(first.Texture(image));
        builder.MarkOutput(second.Texture(image));
        Assert.NotSame(first.Texture(image), second.Texture(image));
        Assert.Same(first.Texture(image), first.Texture(image));
        template.Dispose();
        Assert.Throws<ObjectDisposedException>(() => builder.Invoke(template));
        using CompiledGraphicsPipeline plan = builder.Compile();
        Assert.Equal(2, plan.Statistics.LivePasses);
        Assert.Empty(payloads);
        using var commands = new RecordingCommands();
        plan.Record(commands);
        Assert.Throws<InvalidOperationException>(() => first.Dispose());
        Assert.Equal(2, records);
        Assert.Equal(2, device.Textures);
        Assert.NotSame(allocated[0], allocated[1]);
        Assert.All(payloads, payload => Assert.False(payload.Disposed));
        commands.Dispose();
        plan.Dispose();
        Assert.All(payloads, payload => Assert.True(payload.Disposed));
    }

    /// <summary>Checks expansion does not hide dead work inside an opaque recording callback.</summary>
    [Fact]
    public void FinalCompilerCullsExpandedPassAndItsPreparation()
    {
        var author = new GraphicsPipelineTemplateBuilder();
        GraphicsTemplateTexture live = author.CreateTexture(Description, "live");
        GraphicsTemplateTexture dead = author.CreateTexture(Description, "dead");
        int prepared = 0;
        int recorded = 0;
        author.AddPass(
            "dead",
            _ =>
        {
            prepared++;
            return new Payload(null);
        },
            (_, _) => recorded++).UseTexture(dead, TextureState.CopyDestination, Write, true);
        author.AddPass("live", context =>
        {
            Assert.NotNull(context.Context.GetTexture(context.Texture(live)));
            recorded++;
        }).UseTexture(live, TextureState.CopyDestination, Write, true);
        author.MarkOutput(live);
        using GraphicsPipelineTemplate template = author.Compile();
        var device = new TestDevice();
        using var builder = new GraphicsPipelineBuilder(device);
        GraphicsPipelineTemplateInstance instance = builder.Invoke(template);
        builder.MarkOutput(instance.Texture(live));
        using CompiledGraphicsPipeline plan = builder.Compile();
        Assert.Equal(1, plan.Statistics.LivePasses);
        Assert.Equal(1, plan.Statistics.CulledPasses);
        using var commands = new RecordingCommands();
        plan.Record(commands);
        Assert.Equal(0, prepared);
        Assert.Equal(1, recorded);
        Assert.Equal(1, device.Textures);
    }

    /// <summary>Checks explicit slots reject another graph's native imports before expansion.</summary>
    [Fact]
    public void InputBindingsAreExplicitAndGraphChecked()
    {
        var author = new GraphicsPipelineTemplateBuilder();
        GraphicsTemplateTexture input = author.InputTexture(Description);
        int records = 0;
        author.AddPass("read", context =>
        {
            Assert.NotNull(context.Context.GetTexture(context.Texture(input)));
            records++;
        }).UseTexture(input, TextureState.CopySource, Read).KeepAlive();
        using GraphicsPipelineTemplate template = author.Compile();
        using var first = new GraphicsPipelineBuilder();
        using var second = new GraphicsPipelineBuilder();
        using var texture = new TestTexture { Usage = Description.Usage, MipLevels = 1, ArrayLayers = 1 };
        GraphicsPipelineTexture bound = first.ImportTexture(texture, TextureState.CopySource, Read);
        var inputs = new Dictionary<GraphicsTemplateTexture, GraphicsPipelineTexture> { [input] = bound };
        Assert.Throws<ArgumentException>(() => second.Invoke(template, inputs));
        Assert.Throws<ArgumentException>(() => first.Invoke(template));
        first.Invoke(template, inputs);
        using CompiledGraphicsPipeline plan = first.Compile();
        using var commands = new RecordingCommands();
        plan.Record(commands);
        Assert.Equal(1, records);
        Assert.False(texture.Disposed);
    }

    /// <summary>Checks a reusable definition admits independent concurrent graph instances.</summary>
    /// <returns>The asynchronous test completion.</returns>
    [Fact]
    public async Task FreshGraphsRecordConcurrentlyAsync()
    {
        var author = new GraphicsPipelineTemplateBuilder();
        GraphicsTemplateTexture image = author.CreateTexture(Description);
        int recorded = 0;
        author.AddPass("write", context =>
        {
            Assert.NotNull(context.Context.GetTexture(context.Texture(image)));
            Interlocked.Increment(ref recorded);
        }).UseTexture(image, TextureState.CopyDestination, Write, true);
        author.MarkOutput(image);
        using GraphicsPipelineTemplate template = author.Compile();
        await Task.WhenAll(Task.Run(Execute), Task.Run(Execute));
        Assert.Equal(2, recorded);

        void Execute()
        {
            using var builder = new GraphicsPipelineBuilder(new TestDevice());
            GraphicsPipelineTemplateInstance instance = builder.Invoke(template);
            builder.MarkOutput(instance.Texture(image));
            using CompiledGraphicsPipeline plan = builder.Compile();
            using var commands = new RecordingCommands();
            plan.Record(commands);
        }
    }

    /// <summary>Checks frozen author state and cross-definition symbols cannot mutate an existing template.</summary>
    [Fact]
    public void FreezeAndForeignSymbolsAreChecked()
    {
        var author = new GraphicsPipelineTemplateBuilder();
        var other = new GraphicsPipelineTemplateBuilder();
        GraphicsTemplateTexture foreign = other.CreateTexture(Description);
        GraphicsTemplatePass pass = author.AddPass("empty", _ => { });
        Assert.Throws<ArgumentException>(() => pass.UseTexture(foreign, TextureState.CopyDestination, Write));
        using GraphicsPipelineTemplate template = author.Compile();
        Assert.Throws<ObjectDisposedException>(() => pass.KeepAlive());
        Assert.Throws<ObjectDisposedException>(() => author.CreateTexture(Description));
        Assert.Throws<ObjectDisposedException>(() => author.Compile());
        using var builder = new GraphicsPipelineBuilder();
        GraphicsPipelineTemplateInstance instance = builder.Invoke(template);
        Assert.Throws<ArgumentException>(() => instance.Texture(foreign));
    }

    /// <summary>Checks analyzed dependency cycles are rejected without a GPU plan.</summary>
    [Fact]
    public void DefinitionCyclesFailBeforeAdmission()
    {
        var author = new GraphicsPipelineTemplateBuilder();
        GraphicsTemplatePass first = author.AddPass("first", _ => { });
        GraphicsTemplatePass second = author.AddPass("second", _ => { }).DependsOn(first);
        first.DependsOn(second);
        Assert.Throws<InvalidOperationException>(() => author.Compile());
    }

    /// <summary>Checks the upper author adapter compiles a graphics template, never an inherited runtime plan.</summary>
    [Fact]
    public void RenderGraphCompileAndRawConvenienceUseOrdinaryInvocation()
    {
        var graph = new RenderGraphTemplateBuilder();
        GraphicsTemplateTexture image = graph.CreateTexture(Description);
        int records = 0;
        graph.AddPass("write", context =>
        {
            Assert.NotNull(context.Context.GetTexture(context.Texture(image)));
            records++;
        }).UseTexture(image, TextureState.CopyDestination, Write, true);
        graph.ExportTexture(image, TextureState.CopySource, Read);
        using GraphicsPipelineTemplate template = graph.Compile();
        using var builder = new GraphicsPipelineBuilder(new TestDevice());
        builder.Invoke(template);
        using CompiledGraphicsPipeline plan = builder.Compile();
        using var commands = new RecordingCommands();
        plan.Record(commands);
        Assert.Equal(1, records);
        TextureBarrierDesc final = Assert.IsType<TextureBarrierDesc>(commands.Events.Last());
        Assert.Equal(TextureState.CopySource, final.AfterState);
        Assert.Equal(Read, final.After);

        var raw = new RenderGraphTemplateBuilder();
        raw.AddPass("side-effect", _ => records++).KeepAlive();
        using var next = new GraphicsPipelineBuilder();
        next.AddRenderGraph(raw);
        using CompiledGraphicsPipeline nextPlan = next.Compile();
        using var nextCommands = new RecordingCommands();
        nextPlan.Record(nextCommands);
        Assert.Equal(2, records);
    }

    /// <summary>Checks projecting an unused result does not turn every insertion into a global output root.</summary>
    [Fact]
    public void UnusedInvocationIsCulledAfterExpansion()
    {
        var author = new GraphicsPipelineTemplateBuilder();
        GraphicsTemplateTexture image = author.CreateTexture(Description);
        int records = 0;
        author.AddPass("write", _ => records++).UseTexture(image, TextureState.CopyDestination, Write, true);
        author.MarkOutput(image);
        using GraphicsPipelineTemplate template = author.Compile();
        var device = new TestDevice();
        using var builder = new GraphicsPipelineBuilder(device);
        GraphicsPipelineTemplateInstance used = builder.Invoke(template);
        GraphicsPipelineTemplateInstance unused = builder.Invoke(template);
        Assert.NotSame(used.Texture(image), unused.Texture(image));
        builder.MarkOutput(used.Texture(image));
        using CompiledGraphicsPipeline plan = builder.Compile();
        using var commands = new RecordingCommands();
        plan.Record(commands);
        Assert.Equal(1, plan.Statistics.LivePasses);
        Assert.Equal(1, plan.Statistics.CulledPasses);
        Assert.Equal(1, records);
        Assert.Equal(1, device.Textures);
    }

    /// <summary>Checks preparation failure precedes all barriers and recording and preserves cleanup ownership.</summary>
    [Fact]
    public void PreparationFailureRecordsNothingAndDisposesEarlierPayload()
    {
        var author = new GraphicsPipelineTemplateBuilder();
        var payload = new Payload(null);
        var failure = new InvalidOperationException("prepare");
        int records = 0;
        author.AddPass("first", _ => payload, (_, _) => records++).KeepAlive();
        author.AddPass<Payload>("failure", _ => throw failure, (_, _) => records++).KeepAlive();
        using GraphicsPipelineTemplate template = author.Compile();
        using var builder = new GraphicsPipelineBuilder();
        builder.Invoke(template);
        using CompiledGraphicsPipeline plan = builder.Compile();
        using var commands = new RecordingCommands();
        Assert.Same(failure, Assert.Throws<InvalidOperationException>(() => plan.Record(commands)));
        Assert.Empty(commands.Events);
        Assert.Equal(0, records);
        commands.Dispose();
        plan.Dispose();
        Assert.True(payload.Disposed);
    }

    /// <summary>Checks multiple input slots may bind the same allocation without duplicate graph imports or uses.</summary>
    [Fact]
    public void SharedInputSlotsResolveOneResourceIdentity()
    {
        var author = new GraphicsPipelineTemplateBuilder();
        GraphicsTemplateTexture first = author.InputTexture(Description, "first");
        GraphicsTemplateTexture second = author.InputTexture(Description, "second");
        int records = 0;
        author.AddPass("read", context =>
        {
            Assert.Same(context.Texture(first), context.Texture(second));
            Assert.Same(context.Context.GetTexture(context.Texture(first)), context.Context.GetTexture(context.Texture(second)));
            records++;
        }).UseTexture(first, TextureState.CopySource, Read).UseTexture(second, TextureState.CopySource, Read).KeepAlive();
        using GraphicsPipelineTemplate template = author.Compile();
        using var allocation = new TestTexture { Usage = Description.Usage, MipLevels = 1, ArrayLayers = 1 };
        using var builder = new GraphicsPipelineBuilder();
        GraphicsPipelineTexture imported = builder.ImportTexture(allocation, TextureState.CopySource, Read);
        builder.Invoke(template, new Dictionary<GraphicsTemplateTexture, GraphicsPipelineTexture> { [first] = imported, [second] = imported });
        using CompiledGraphicsPipeline plan = builder.Compile();
        using var commands = new RecordingCommands();
        plan.Record(commands);
        Assert.Equal(1, records);
        Assert.Equal(1, plan.Statistics.Resources);
        Assert.Empty(commands.Events);
    }

    /// <summary>Checks raw buffer copies, explicit input bindings and final access scopes use the common compiler.</summary>
    [Fact]
    public void TypedBufferTemplatesRemapCopiesAndOutputs()
    {
        var author = new RenderGraphTemplateBuilder();
        var inputDescription = new BufferDesc<uint> { Count = 16, Usage = BufferUsage.CopySource, Memory = MemoryPreference.Upload };
        GraphicsTemplateBuffer<uint> input = author.InputBuffer(inputDescription);
        GraphicsTemplateBuffer<uint> output = author.CreateBuffer(new BufferDesc<uint> { Count = 16, Usage = BufferUsage.CopyDestination, Memory = MemoryPreference.Readback });
        int copies = 0;
        author.AddPass("copy", context =>
        {
            context.Context.Commands.CopyBuffer(context.GetBuffer(input).SliceElements(0, 16), context.GetBuffer(output).SliceElements(0, 16));
            copies++;
        }).UseBuffer(input, Read).UseBuffer(output, Write, discard: true);
        author.ExportBuffer(output, new(PipelineStage.Host, ResourceAccess.HostRead));
        using GraphicsPipelineTemplate template = author.Compile();
        var device = new TestDevice();
        using var builder = new GraphicsPipelineBuilder(device);
        using var allocation = new TestTypedBuffer<uint>(inputDescription, device.Lifetime);
        GraphicsPipelineBuffer<uint> imported = builder.ImportBuffer(allocation, new(PipelineStage.Host, ResourceAccess.HostWrite));
        GraphicsTemplateArguments arguments = new GraphicsTemplateArguments().Set(input.Binding!, imported);
        GraphicsPipelineTemplateInstance first = builder.Invoke(template, arguments: arguments);
        GraphicsPipelineTemplateInstance second = builder.Invoke(template, arguments: arguments);
        Assert.Same(imported, first.Buffer(input));
        Assert.NotSame(first.Buffer(output), second.Buffer(output));
        using CompiledGraphicsPipeline plan = builder.Compile();
        using var commands = new RecordingCommands();
        plan.Record(commands);
        Assert.Equal(2, copies);
        Assert.Equal(2, device.Buffers);
        Assert.Equal(2, commands.Events.Count(item => Equals(item, "copy")));
    }

    /// <summary>Checks failed insertion seals the already-mutated builder and keeps its ownership ledger disposable.</summary>
    [Fact]
    public void PartialInvocationFailureSealsBuilder()
    {
        var author = new GraphicsPipelineTemplateBuilder();
        GraphicsTemplateTexture image = author.CreateTexture(Description with { Usage = Description.Usage | TextureUsage.Sampled });
        author.AddPass("write", _ => { }).UseTexture(image, TextureState.CopyDestination, Write, true);
        author.AddPass("sample", _ => { }).UseTexture(image, TextureState.Sampled, new(PipelineStage.FragmentShader, ResourceAccess.ShaderRead)).KeepAlive();
        using GraphicsPipelineTemplate template = author.Compile();
        IGraphicDevice device = DispatchProxy.Create<IGraphicDevice, ThrowingDeviceProxy>();
        using var builder = new GraphicsPipelineBuilder(device);
        var payload = new Payload(null);
        builder.Retain(new LifetimePayload(payload));
        Assert.Throws<InvalidOperationException>(() => builder.Invoke(template));
        Assert.False(builder.IsBuilding);
        Assert.Throws<InvalidOperationException>(() => builder.AddPass("late", _ => { }));
        Assert.Throws<InvalidOperationException>(() => builder.Compile());
        Assert.False(payload.Disposed);
        builder.Dispose();
        Assert.True(payload.Disposed);
        builder.Dispose();
        Assert.Equal(1, ((ThrowingDeviceProxy)(object)device).Calls);
    }

    /// <summary>Checks raw convenience does not consume its source when the target cannot admit work.</summary>
    [Fact]
    public void RawSourceRemainsUncompiledAfterRejectedTarget()
    {
        var source = new RenderGraphTemplateBuilder();
        source.AddPass("keep", _ => { }).KeepAlive();
        using var closed = new GraphicsPipelineBuilder();
        closed.Dispose();
        Assert.Throws<InvalidOperationException>(() => closed.AddRenderGraph(source));
        using GraphicsPipelineTemplate template = source.Compile();
        Assert.Equal(1, template.PassCount);
    }

    /// <summary>Checks an admitted payload retains its failed cleanup entry and rejects late ownership mutation.</summary>
    [Fact]
    public void TypedPayloadCleanupRetriesOnlyRemainingOwners()
    {
        var author = new GraphicsPipelineTemplateBuilder();
        var events = new List<string>();
        author.AddPass("first", _ => new RetryPayload("first", events), (_, _) => { }).KeepAlive();
        author.AddPass("second", _ => new RetryPayload("second", events, true), (_, _) => { }).KeepAlive();
        using GraphicsPipelineTemplate template = author.Compile();
        using var builder = new GraphicsPipelineBuilder();
        GraphicsPipelineTemplateInstance instance = builder.Invoke(template);
        using CompiledGraphicsPipeline plan = builder.Compile();
        using var commands = new RecordingCommands();
        plan.Record(commands);
        commands.Dispose();
        Assert.Throws<InvalidOperationException>(plan.Dispose);
        Assert.Equal(["second"], events);
        Assert.Throws<ObjectDisposedException>(instance.Validate);
        plan.Dispose();
        Assert.Equal(["second", "second", "first"], events);
        plan.Dispose();
        Assert.Equal(3, events.Count);
    }

    /// <summary>Checks the largest legal dependency chain is analyzed iteratively and budgets reject new declarations.</summary>
    [Fact]
    public void LongLegalChainAndDefinitionBudgetsAreBounded()
    {
        var author = new GraphicsPipelineTemplateBuilder();
        GraphicsTemplatePass previous = author.AddPass("0", _ => { });
        for (int index = 1; index < 4096; index++)
        {
            previous = author.AddPass(index.ToString(System.Globalization.CultureInfo.InvariantCulture), _ => { }).DependsOn(previous);
        }

        Assert.Throws<InvalidOperationException>(() => author.AddPass("overflow", _ => { }));
        using GraphicsPipelineTemplate template = author.Compile();
        Assert.Equal(4096, template.PassCount);
    }

    /// <summary>Checks generated shader data remains typed through template input binding and pass declaration.</summary>
    [Fact]
    public void ShaderDataSymbolsPreserveTypedMetadataAndRejectForeignBindings()
    {
        var author = new GraphicsPipelineTemplateBuilder();
        var artifact = ShaderArtifact.PackTarget(ShaderTarget.Wgsl, ShaderStage.Compute, "main", "metadata", [1], "{}");
        GraphicsTemplateShaderDataBuffer<TestShaderData> data = author.ShaderDataBuffer<TestShaderData>(artifact, 4, input: true);
        using var allocation = new TestShaderDataBuffer();
        int records = 0;
        author.AddPass("shader-data-write", context =>
        {
            Assert.Same(allocation, context.Context.GetShaderDataBuffer(context.ShaderDataBuffer(data)));
            records++;
        }).UseShaderDataBuffer(data, Write, discard: true).KeepAlive();
        using GraphicsPipelineTemplate template = author.Compile();
        using var builder = new GraphicsPipelineBuilder();
        using var foreign = new GraphicsPipelineBuilder();
        GraphicsPipelineShaderDataBuffer<TestShaderData> bound = builder.ImportShaderDataBuffer(allocation, default);
        GraphicsTemplateArguments arguments = new GraphicsTemplateArguments().Set(data.Binding!, bound);
        Assert.Throws<ArgumentException>(() => foreign.Invoke(template, arguments: arguments));
        Assert.True(foreign.IsBuilding);
        builder.Invoke(template, arguments: arguments);
        using CompiledGraphicsPipeline plan = builder.Compile();
        using var commands = new RecordingCommands();
        plan.Record(commands);
        Assert.Equal(1, records);
        Assert.Equal(1, plan.Statistics.Resources);
    }

    /// <summary>Checks foreign slots do not consume a raw author source before normal binding succeeds.</summary>
    [Fact]
    public void RejectedRawSlotDoesNotConsumeSource()
    {
        var source = new RenderGraphTemplateBuilder();
        GraphicsTemplateTexture input = source.InputTexture(Description);
        source.AddPass("read", _ => { }).UseTexture(input, TextureState.CopySource, Read).KeepAlive();
        var foreign = new GraphicsPipelineTemplateBuilder();
        GraphicsTemplateTexture wrong = foreign.InputTexture(Description);
        using var builder = new GraphicsPipelineBuilder();
        using var allocation = new TestTexture { Usage = Description.Usage, MipLevels = 1, ArrayLayers = 1 };
        GraphicsPipelineTexture bound = builder.ImportTexture(allocation, TextureState.CopySource, Read);
        Assert.Throws<ArgumentException>(() => builder.AddRenderGraph(source, new Dictionary<GraphicsTemplateTexture, GraphicsPipelineTexture> { [wrong] = bound }));
        Assert.True(builder.IsBuilding);
        builder.AddRenderGraph(source, new Dictionary<GraphicsTemplateTexture, GraphicsPipelineTexture> { [input] = bound });
        using CompiledGraphicsPipeline plan = builder.Compile();
        Assert.Equal(1, plan.Statistics.LivePasses);
    }

    /// <summary>Checks escaped preparation views cannot read input values or transfer new ownership after preparation.</summary>
    [Fact]
    public void PreparationViewClosesBeforeRecording()
    {
        var author = new GraphicsPipelineTemplateBuilder();
        GraphicsTemplatePreparationContext? escaped = null;
        author.AddPass(
            "prepare",
            preparation =>
        {
            escaped = preparation;
            return new Payload(null);
        },
            (_, _) => Assert.NotNull(escaped)).KeepAlive();
        using GraphicsPipelineTemplate template = author.Compile();
        using var builder = new GraphicsPipelineBuilder();
        builder.Invoke(template);
        using CompiledGraphicsPipeline plan = builder.Compile();
        using var commands = new RecordingCommands();
        plan.Record(commands);
        Assert.NotNull(escaped);
        var late = new Payload(null);
        Assert.Throws<InvalidOperationException>(() => escaped.Own(late));
        Assert.Throws<InvalidOperationException>(() => escaped.Device);
        Assert.False(late.Disposed);
        late.Dispose();
        Assert.True(late.Disposed);
    }

    /// <summary>Checks each storage symbol is counted once against the exact combined resource budget.</summary>
    /// <param name="textures">The number of texture symbols preceding buffer declarations.</param>
    [Theory]
    [InlineData(0)]
    [InlineData(1)]
    [InlineData(32768)]
    [InlineData(65535)]
    public void CombinedResourceBudgetCountsEachSymbolOnce(int textures)
    {
        var author = new GraphicsPipelineTemplateBuilder();
        for (int index = 0; index < textures; index++)
        {
            author.CreateTexture(Description);
        }

        var description = new BufferDesc<uint> { Count = 1, Usage = BufferUsage.CopyDestination };
        for (int index = textures; index < 65536; index++)
        {
            author.CreateBuffer(description);
        }

        Assert.Throws<ArgumentException>(() => author.CreateBuffer(description));
        Assert.Throws<InvalidOperationException>(() => author.CreateTexture(Description));
        using GraphicsPipelineTemplate template = author.Compile();
        Assert.Equal(textures, template.TextureCount);
        Assert.Equal(0, template.PassCount);
    }

    /// <summary>Checks suspended preparation resolves fresh resources and arguments across frames.</summary>
    /// <returns>The regression operation.</returns>
    [Fact]
    public async Task AsyncPreparationIsFreshAndSyncRejectionDoesNotConsumePlanAsync()
    {
        var author = new GraphicsPipelineTemplateBuilder();
        GraphicsTemplateTexture image = author.CreateTexture(Description);
        GraphicsTemplateParameter<int> value = author.Parameter<int>();
        var prepared = new List<Payload>();
        var values = new List<int>();
        GraphicsTemplatePreparationContext? escaped = null;
        author.AddPassAsync<Payload>(
            "async",
            async (context, token) =>
        {
            escaped = context;
            await Task.Yield();
            token.ThrowIfCancellationRequested();
            values.Add(context.Parameter(value));
            var payload = new Payload(context.GetTexture(image));
            prepared.Add(payload);
            return payload;
        },
            (context, payload) => Assert.Same(payload.Texture, context.Context.GetTexture(context.Texture(image))))
            .UseTexture(image, TextureState.CopyDestination, Write, true);
        author.MarkOutput(image);
        using GraphicsPipelineTemplate template = author.Compile();
        for (int frame = 0; frame < 2; frame++)
        {
            using var builder = new GraphicsPipelineBuilder(new TestDevice());
            GraphicsPipelineTemplateInstance instance = builder.Invoke(template, arguments: new GraphicsTemplateArguments().Set(value, frame));
            builder.MarkOutput(instance.Texture(image));
            using CompiledGraphicsPipeline plan = builder.Compile();
            using var commands = new RecordingCommands();
            Assert.Throws<InvalidOperationException>(() => plan.Record(commands));
            await plan.RecordAsync(commands);
            Assert.NotNull(escaped);
            Assert.Throws<InvalidOperationException>(() => escaped.Parameter(value));
            commands.Dispose();
            plan.Dispose();
        }

        Assert.Equal([0, 1], values);
        Assert.NotSame(prepared[0].Texture, prepared[1].Texture);
        Assert.All(prepared, payload => Assert.True(payload.Disposed));
    }

    /// <summary>Checks dead stages never prepare, even asynchronously.</summary>
    /// <returns>The regression operation.</returns>
    [Fact]
    public async Task AsyncDeadStageIsCulledAsync()
    {
        var author = new GraphicsPipelineTemplateBuilder();
        author.AddPassAsync<Payload>("dead", (_, _) => throw new InvalidOperationException("culled"), (_, _) => Assert.Fail("culled"));
        author.AddPass("live", _ => { }).KeepAlive();
        using GraphicsPipelineTemplate template = author.Compile();
        using var builder = new GraphicsPipelineBuilder();
        builder.Invoke(template);
        using CompiledGraphicsPipeline plan = builder.Compile();
        using var commands = new RecordingCommands();
        await plan.RecordAsync(commands);
        Assert.Equal(1, plan.Statistics.CulledPasses);
        commands.Dispose();
    }

    /// <summary>Checks partial async owners survive failure and retirement remains retryable.</summary>
    /// <returns>The regression operation.</returns>
    [Fact]
    public async Task AsyncFailureRetainsPartialOwnersForRetryableRetirementAsync()
    {
        var events = new List<string>();
        var author = new GraphicsPipelineTemplateBuilder();
        GraphicsTemplatePreparationContext? escaped = null;
        author.AddPassAsync<Payload>(
            "fail",
            async (context, _) =>
        {
            escaped = context;
            context.Own(new RetryPayload("first", events));
            context.Own(new RetryPayload("second", events, true));
            await Task.Yield();
            throw new InvalidOperationException("injected");
        },
            (_, _) => Assert.Fail("must not record")).KeepAlive();
        using GraphicsPipelineTemplate template = author.Compile();
        using var builder = new GraphicsPipelineBuilder();
        builder.Invoke(template);
        CompiledGraphicsPipeline plan = builder.Compile();
        using var commands = new RecordingCommands();
        await Assert.ThrowsAsync<InvalidOperationException>(async () => await plan.RecordAsync(commands));
        Assert.NotNull(escaped);
        Assert.Throws<InvalidOperationException>(() => escaped.Own(new Payload(null)));
        Assert.Empty(events);
        commands.Dispose();
        Assert.Throws<InvalidOperationException>(() => plan.Dispose());
        plan.Dispose();
        Assert.Equal(["second", "second", "first"], events);
    }

    /// <summary>Checks cancellation after payload return still owns the payload and prevents recording.</summary>
    /// <returns>The regression operation.</returns>
    [Fact]
    public async Task AsyncCancellationRetiresReturnedPayloadAsync()
    {
        using var cancellation = new CancellationTokenSource();
        var payload = new Payload(null);
        var author = new GraphicsPipelineTemplateBuilder();
        author.AddPassAsync<Payload>(
            "cancel",
            async (_, _) =>
        {
            await Task.Yield();
            cancellation.Cancel();
            return payload;
        },
            (_, _) => Assert.Fail("cancelled")).KeepAlive();
        using GraphicsPipelineTemplate template = author.Compile();
        using var builder = new GraphicsPipelineBuilder();
        builder.Invoke(template);
        using CompiledGraphicsPipeline plan = builder.Compile();
        using var commands = new RecordingCommands();
        await Assert.ThrowsAnyAsync<OperationCanceledException>(async () => await plan.RecordAsync(commands, cancellation.Token));
        Assert.False(payload.Disposed);
        commands.Dispose();
        plan.Dispose();
        Assert.True(payload.Disposed);
    }

    /// <summary>Checks command discard cannot retire owners while asynchronous preparation is running.</summary>
    /// <returns>The regression operation.</returns>
    [Fact]
    public async Task PendingPreparationBlocksRetirementAsync()
    {
        var entered = new TaskCompletionSource(TaskCreationOptions.RunContinuationsAsynchronously);
        var release = new TaskCompletionSource(TaskCreationOptions.RunContinuationsAsynchronously);
        var author = new GraphicsPipelineTemplateBuilder();
        author.AddPassAsync<Payload>(
            "pending",
            async (_, _) =>
        {
            entered.SetResult();
            await release.Task;
            throw new InvalidOperationException("injected");
        },
            (_, _) => Assert.Fail("must not record")).KeepAlive();
        using GraphicsPipelineTemplate template = author.Compile();
        using var builder = new GraphicsPipelineBuilder();
        GraphicsPipelineTemplateInstance instance = builder.Invoke(template);
        using CompiledGraphicsPipeline plan = builder.Compile();
        using var commands = new RecordingCommands();
        ValueTask recording = plan.RecordAsync(commands);
        await entered.Task;
        commands.Dispose();
        try
        {
            Assert.Throws<InvalidOperationException>(() => plan.Dispose());
            Assert.Throws<InvalidOperationException>(() => instance.Dispose());
        }
        finally
        {
            release.SetResult();
        }

        await Assert.ThrowsAsync<InvalidOperationException>(async () => await recording);
        plan.Dispose();
    }

    /// <summary>Checks independent authors can compose and replace typed child components across two fresh invocations.</summary>
    /// <returns>The component integration regression.</returns>
    [Fact]
    public async Task TypedComponentSubpipelinesUseFreshInvocationStateAsync()
    {
        var child = new GraphicsPreparationPipelineBuilder<int>();
        GraphicsPreparationValue<int> shifted = child.Stage("custom-offset", child.Input, (_, value) => value + 7);
        GraphicsPreparationPipeline<int, int> component = child.Compile(shifted);
        var author = new GraphicsPipelineTemplateBuilder();
        GraphicsTemplateParameter<int> input = author.Parameter<int>();
        var preparation = new GraphicsPreparationPipelineBuilder<int>();
        GraphicsPreparationValue<int> composed = preparation.SubPipeline("custom-component", preparation.Input, component);
        GraphicsPreparationValue<int> doubled = preparation.StageAsync("async-component", composed, async (_, value, token) =>
        {
            await Task.Yield();
            token.ThrowIfCancellationRequested();
            return value * 2;
        });
        var results = new List<int>();
        var owners = new List<Payload>();
        GraphicsPreparationValue<Payload> output = preparation.Stage("native-owner", doubled, (_, value) =>
        {
            results.Add(value);
            var owner = new Payload(null);
            owners.Add(owner);
            return owner;
        });
        GraphicsPreparationPipeline<int, Payload> pipeline = preparation.Compile(output);
        author.AddPass("component-draw", pipeline, input, (_, payload) => Assert.False(payload.Disposed)).KeepAlive();
        using GraphicsPipelineTemplate template = author.Compile();
        for (int instance = 0; instance < 2; instance++)
        {
            using var builder = new GraphicsPipelineBuilder();
            builder.Invoke(template, arguments: new GraphicsTemplateArguments().Set(input, instance));
            using CompiledGraphicsPipeline plan = builder.Compile();
            using var commands = new RecordingCommands();
            await plan.RecordAsync(commands);
            commands.Dispose();
            plan.Dispose();
        }

        Assert.Equal([14, 16], results);
        Assert.NotSame(owners[0], owners[1]);
        Assert.All(owners, owner => Assert.True(owner.Disposed));
    }

    /// <summary>Checks default and foreign typed component values and pass parameters reject before mutation.</summary>
    [Fact]
    public void TypedComponentsRejectForeignAndDefaultSymbols()
    {
        var first = new GraphicsPreparationPipelineBuilder<int>();
        var second = new GraphicsPreparationPipelineBuilder<int>();
        Assert.Throws<ArgumentException>(() => first.Stage("foreign", second.Input, (_, value) => value));
        Assert.Throws<ArgumentException>(() => first.Stage("default", default(GraphicsPreparationValue<int>), (_, value) => value));
        Assert.Throws<ArgumentException>(() => first.Compile(second.Input));
        GraphicsPreparationPipeline<int, int> identity = first.Compile(first.Input);
        Assert.Equal(0, identity.StageCount);
        Assert.Throws<ObjectDisposedException>(() => first.Stage("closed", first.Input, (_, value) => value));
        var preparation = new GraphicsPreparationPipelineBuilder<int>();
        GraphicsPreparationValue<Payload> payload = preparation.Stage("payload", preparation.Input, (_, _) => new Payload(null));
        GraphicsPreparationPipeline<int, Payload> pipeline = preparation.Compile(payload);
        var author = new GraphicsPipelineTemplateBuilder();
        var foreign = new GraphicsPipelineTemplateBuilder();
        Assert.Throws<ArgumentException>(() => author.AddPass("foreign", pipeline, foreign.Parameter<int>(), (_, _) => { }));
        using GraphicsPipelineTemplate template = author.Compile();
        Assert.Equal(0, template.PassCount);
    }

    /// <summary>Checks explicit faulted cancellation exceptions remain faults even when cancellation arrives during a started body.</summary>
    /// <param name="cancel">Whether the started component also requests cancellation.</param>
    /// <param name="nested">Whether the fault crosses a public typed component subpipeline.</param>
    /// <returns>The terminal-state regression.</returns>
    [Theory]
    [InlineData(false, false)]
    [InlineData(true, false)]
    [InlineData(false, true)]
    [InlineData(true, true)]
    public async Task FaultedCancellationExceptionKeepsFaultStatusAsync(bool cancel, bool nested)
    {
        using var cancellation = new CancellationTokenSource();
        var error = new OperationCanceledException("deliberately faulted", cancellation.Token);
        ValueTask<Payload> Fault()
        {
            if (cancel)
            {
                cancellation.Cancel();
            }

            return ValueTask.FromException<Payload>(error);
        }

        var author = new GraphicsPipelineTemplateBuilder();
        GraphicsTemplateArguments? arguments = null;
        if (nested)
        {
            var child = new GraphicsPreparationPipelineBuilder<int>();
            GraphicsPreparationValue<Payload> fault = child.StageAsync("fault", child.Input, (_, _, _) => Fault());
            var parent = new GraphicsPreparationPipelineBuilder<int>();
            GraphicsPreparationValue<Payload> output = parent.SubPipeline("child", parent.Input, child.Compile(fault));
            GraphicsTemplateParameter<int> input = author.Parameter<int>();
            arguments = new GraphicsTemplateArguments().Set(input, 0);
            author.AddPass("nested", parent.Compile(output), input, (_, _) => Assert.Fail("faulted")).KeepAlive();
        }
        else
        {
            author.AddPassAsync<Payload>("fault", (_, _) => Fault(), (_, _) => Assert.Fail("faulted")).KeepAlive();
        }

        using GraphicsPipelineTemplate template = author.Compile();
        using var builder = new GraphicsPipelineBuilder();
        builder.Invoke(template, arguments: arguments);
        using CompiledGraphicsPipeline plan = builder.Compile();
        using var commands = new RecordingCommands();
        Task work = plan.RecordAsync(commands, cancellation.Token).AsTask();
        OperationCanceledException observed = await Assert.ThrowsAsync<OperationCanceledException>(() => work);
        Assert.Same(error, observed);
        Assert.True(work.IsFaulted);
        Assert.False(work.IsCanceled);
        commands.Dispose();
    }

    /// <summary>Checks neutral execution uses the admitted graph's exact finite budget rather than imposing an unrelated new default ceiling.</summary>
    [Fact]
    public void LargeLowLevelSyncGraphKeepsItsExistingAdmissionContract()
    {
        using var builder = new GraphicsPipelineBuilder();
        int recorded = 0;
        for (int index = 0; index < 65536; index++)
        {
            builder.AddPass("ordered", _ => recorded++).KeepAlive();
        }

        using CompiledGraphicsPipeline plan = builder.Compile();
        using var commands = new RecordingCommands();
        plan.Record(commands);
        Assert.Equal(65536, recorded);
        commands.Dispose();
    }

    /// <summary>Fails only after insertion has already created its resource and pass declarations.</summary>
    public class ThrowingDeviceProxy : DispatchProxy
    {
        internal int Calls { get; private set; }

        /// <inheritdoc/>
        protected override object? Invoke(MethodInfo? targetMethod, object?[]? args)
        {
            Calls++;
            throw new InvalidOperationException("Injected declaration-owner failure: " + targetMethod?.Name);
        }
    }

    private sealed class LifetimePayload(Payload payload) : IGraphicsPipelineLifetime
    {
        public void Validate()
        {
        }

        public void Dispose() => payload.Dispose();
    }

    private sealed class RetryPayload(string name, List<string> events, bool failOnce = false) : IDisposable
    {
        private bool _fail = failOnce;

        public void Dispose()
        {
            events.Add(name);
            if (_fail)
            {
                _fail = false;
                throw new InvalidOperationException("retry");
            }
        }
    }

    private sealed class Payload(IGraphicsTexture? texture) : IDisposable
    {
        internal IGraphicsTexture? Texture { get; } = texture;

        internal bool Disposed { get; private set; }

        public void Dispose() => Disposed = true;
    }
}
