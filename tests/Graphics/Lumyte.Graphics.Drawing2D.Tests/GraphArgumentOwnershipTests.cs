using Lumyte.Graphics.Abstractions;
using Lumyte.Graphics.Drawing2D.RenderGraph;
using Lumyte.Graphics.Pipelines;
using Lumyte.Mathematics.Colors;
using Xunit;
using Graph = Lumyte.Graphics.Pipelines.GraphicsPipelineBuilder;

namespace Lumyte.Graphics.Drawing2D.Tests;

/// <summary>CPU-only coverage of graph argument preparation, declarations, and compiled ownership.</summary>
public sealed class GraphArgumentOwnershipTests
{
    private static BarrierScope ShaderRead => new(PipelineStage.FragmentShader, ResourceAccess.ShaderRead);

    private static BarrierScope CopyWrite => new(PipelineStage.Copy, ResourceAccess.CopyWrite);

    /// <summary>Ownership transfers to the compiled graph and survives command completion and failed disposal.</summary>
    [Fact]
    public void CompiledGraphOwnsTablesUntilCommandsRetireAndCleanupSucceeds()
    {
        var device = new ProfilingDevice { FailTableDisposeOnce = true };
        using var graph = new Graph(device);
        using var sampler = new DispatchSampler();
        ShaderResources resources = graph.CreatePreparedPayload();
        GraphicsPipelinePass pass = graph.AddPass("draw", _ => { }).KeepAlive();
        pass.UseSampler(sampler);
        pass.AttachPreparedPayload(resources);
        IGpuRef<IGraphicsSampler>? handle = null;
        resources.RegisterSampler(sampler, reference => handle = reference);
        ShaderResources sibling = resources.CreateSibling();
        IGpuRef<IGraphicsSampler>? siblingHandle = null;
        sibling.RegisterSampler(sampler, reference => siblingHandle = reference);
        pass.UseSampler(sampler);
        pass.AttachPreparedPayload(sibling);
        using CompiledGraphicsPipeline compiled = graph.Compile();
        graph.Dispose();
        Assert.Empty(device.Tables);
        using var commands = new ProfilingCommands();
        compiled.Record(commands);
        Assert.Equal(1, device.ActiveTables);
        Assert.Same(ProfilingDevice.Owner(handle!), ProfilingDevice.Owner(siblingHandle!));
        commands.Finish();
        commands.Submit();
        Assert.Throws<InvalidOperationException>(compiled.Dispose);
        Assert.Equal(1, device.ActiveTables);
        commands.Complete();
        Assert.Throws<InvalidOperationException>(compiled.Dispose);
        Assert.Equal(1, device.ActiveTables);
        compiled.Dispose();
        compiled.Dispose();
        Assert.Equal(0, device.ActiveTables);
        Assert.False(resources.IsReady);
    }

    /// <summary>Live foreign, undeclared, and incorrectly sampled resources fail before any GPU commands.</summary>
    /// <param name="invalidKind">The boundary test input.</param>
    [Theory]
    [InlineData(0)]
    [InlineData(1)]
    [InlineData(2)]
    public void DeclaredOnlyLookupRejectsInvalidLiveResourcesBeforeCommands(int invalidKind)
    {
        var device = new ProfilingDevice();
        using var graph = new Graph(device);
        using var foreign = new Graph(device);
        using var allocation = new DispatchTexture();
        GraphicsPipelineTexture local = graph.ImportTexture(allocation, TextureState.Sampled, ShaderRead);
        using var foreignAllocation = new DispatchTexture();
        GraphicsPipelineTexture other = foreign.ImportTexture(foreignAllocation, TextureState.Sampled, ShaderRead);
        bool recorded = false;
        GraphicsPipelinePass pass = graph.AddPass("invalid", _ => recorded = true).KeepAlive();
        if (invalidKind == 2)
        {
            pass.UseTexture(local, TextureState.CopySource, new(PipelineStage.Copy, ResourceAccess.CopyRead));
        }

        ShaderResources resources = graph.CreatePreparedPayload();
        IGpuRef<IGraphicsTextureView>? handle = null;
        graph.ConnectPreparedTexture(resources, invalidKind == 0 ? other : local, reference => handle = reference);
        pass.AttachPreparedPayload(resources);
        using CompiledGraphicsPipeline compiled = graph.Compile();
        using var commands = new ProfilingCommands();
        Assert.Throws<ArgumentException>(() => compiled.Record(commands));
        Assert.False(recorded);
        Assert.Empty(commands.Events);
        Assert.Empty(device.Tables);
        Assert.Null(handle);
        commands.Dispose();
    }

    /// <summary>Direct registrations cannot smuggle undeclared allocations around graph lookup validation.</summary>
    [Fact]
    public void DirectUndeclaredAllocationIsRejectedBeforeNativeTablesOrCommands()
    {
        var device = new ProfilingDevice { ValidationEnabled = true };
        using var graph = new Graph(device);
        using var texture = new DispatchTexture();
        using IGraphicsTextureView view = texture.CreateView();
        ShaderResources resources = graph.CreatePreparedPayload();
        GraphicsPipelinePass pass = graph.AddPass("direct", _ => throw new InvalidOperationException("Must not record")).KeepAlive();
        resources.RegisterTexture(view, _ => { });
        pass.AttachPreparedPayload(resources);
        using CompiledGraphicsPipeline compiled = graph.Compile();
        using var commands = new ProfilingCommands();
        Assert.Throws<ArgumentException>(() => compiled.Record(commands));
        Assert.Empty(commands.Events);
        Assert.Empty(device.Tables);
        commands.Dispose();
    }

    /// <summary>Culled reservations never invoke resolvers or allocate their transient resource or native table.</summary>
    [Fact]
    public void CulledPassNeverResolvesArgumentsOrAllocatesResources()
    {
        var device = new ProfilingDevice();
        using var graph = new Graph(device);
        GraphicsPipelineBuffer<uint> transient = graph.CreateBuffer(new BufferDesc<uint> { Count = 4, Usage = BufferUsage.CopyDestination | BufferUsage.ShaderRead });
        GraphicsPipelinePass dead = graph.AddPass("dead", _ => throw new InvalidOperationException("Culled callback")).UseBuffer(transient, CopyWrite);
        ShaderResources resources = graph.CreatePreparedPayload();
        dead.AttachPreparedPayload(resources);
        int resolved = 0;
        IGpuRef<uint>? handle = null;
        resources.RegisterBuffer<uint>(
            () =>
            {
                resolved++;
                throw new InvalidOperationException("Culled resolver");
            },
            reference => handle = reference);
        bool finalized = false;
        resources.WhenReady(() => finalized = true);
        using CompiledGraphicsPipeline compiled = graph.Compile();
        Assert.Empty(compiled.PassNames);
        Assert.Equal(new[] { "dead" }, compiled.CulledPassNames);
        using var commands = new ProfilingCommands();
        compiled.Record(commands);
        Assert.Equal(0, resolved);
        Assert.False(finalized);
        Assert.False(resources.IsReady);
        Assert.Equal(0, device.NativeBuffers);
        Assert.Empty(device.Tables);
        Assert.Empty(commands.Events);
        Assert.Null(handle);
        commands.Dispose();
    }

    /// <summary>Normalized graph-created views share, but equivalent caller views keep their distinct identities.</summary>
    [Fact]
    public void NormalizedGraphViewCacheDoesNotMergeCallerViews()
    {
        var device = new ProfilingDevice();
        using var graph = new Graph(device);
        using var texture = new DispatchTexture();
        using IGraphicsTextureView callerA = texture.CreateView();
        using IGraphicsTextureView callerB = texture.CreateView();
        GraphicsPipelineTexture resource = graph.ImportTexture(texture, TextureState.Sampled, ShaderRead);
        GraphicsPipelinePass pass = graph.AddPass("views", _ => { }).UseTexture(resource, TextureState.Sampled, ShaderRead).KeepAlive();
        ShaderResources resources = graph.CreatePreparedPayload();
        pass.AttachPreparedPayload(resources);
        IGpuRef<IGraphicsTextureView>? defaultView = null;
        graph.ConnectPreparedTexture(resources, resource, reference => defaultView = reference);
        IGpuRef<IGraphicsTextureView>? explicitView = null;
        graph.ConnectPreparedTexture(resources, resource, reference => explicitView = reference, new() { MipLevelCount = 1, ArrayLayerCount = 1 });
        IGpuRef<IGraphicsTextureView>? firstCaller = null;
        resources.RegisterTexture(callerA, reference => firstCaller = reference);
        pass.UseNativeView(resource, callerA, ShaderRead);
        IGpuRef<IGraphicsTextureView>? secondCaller = null;
        resources.RegisterTexture(callerB, reference => secondCaller = reference);
        pass.UseNativeView(resource, callerB, ShaderRead);
        using CompiledGraphicsPipeline compiled = graph.Compile();
        using var commands = new ProfilingCommands();
        compiled.Record(commands);
        Assert.Equal(3u, Assert.Single(device.Tables).TextureCapacity);
        Assert.Same(defaultView!, explicitView!);
        Assert.NotSame(defaultView!, firstCaller!);
        Assert.NotSame(firstCaller!, secondCaller!);
        commands.Dispose();
    }

    /// <summary>Transient shader-data registration adds no implicit producer or hidden upload.</summary>
    [Fact]
    public void TransientShaderDataRequiresExplicitProducer()
    {
        var device = new ProfilingDevice();
        using var graph = new Graph(device);
        GraphicsPipelineShaderDataBuffer<DrawingInstruction> data = graph.CreateShaderDataBuffer<DrawingInstruction>(DrawingShaders2D.Vertex, 1);
        GraphicsPipelinePass read = graph.AddPass("read", _ => { }).UseShaderDataBuffer(data, ShaderRead).KeepAlive();
        ShaderResources resources = graph.CreatePreparedPayload();
        graph.ConnectPreparedBuffer(resources, data, 0, 1, _ => { });
        read.AttachPreparedPayload(resources);
        Assert.Throws<InvalidOperationException>(() => graph.Compile());
        Assert.Equal(0, device.NativeBuffers);
        Assert.Empty(device.Tables);
        Assert.Equal(0, device.Copies);
    }

    /// <summary>An explicit transfer producer makes graph-owned shader-data references resolvable before recording.</summary>
    [Fact]
    public void TransientShaderDataMaterializesAfterExplicitCopyProducer()
    {
        var device = new ProfilingDevice();
        using var graph = new Graph(device);
        using IGraphicsShaderDataBuffer<DrawingInstruction> upload = device.CreateShaderDataBuffer<DrawingInstruction>(DrawingShaders2D.Vertex, 1, MemoryPreference.Upload);
        GraphicsPipelineShaderDataBuffer<DrawingInstruction> source = graph.ImportShaderDataBuffer(upload, new(PipelineStage.Host, ResourceAccess.HostWrite));
        GraphicsPipelineShaderDataBuffer<DrawingInstruction> data = graph.CreateShaderDataBuffer<DrawingInstruction>(DrawingShaders2D.Vertex, 1);
        graph.AddPass("upload", context => context.Commands.CopyBuffer(context.GetShaderDataBuffer(source).SliceElements(0, 1), context.GetShaderDataBuffer(data).SliceElements(0, 1)))
            .UseShaderDataBuffer(source, new(PipelineStage.Copy, ResourceAccess.CopyRead)).UseShaderDataBuffer(data, CopyWrite);
        bool readyBeforeRead = false;
        GraphicsPipelinePass read = graph.AddPass("read", _ => Assert.True(readyBeforeRead)).UseShaderDataBuffer(data, ShaderRead).KeepAlive();
        ShaderResources resources = graph.CreatePreparedPayload();
        read.AttachPreparedPayload(resources);
        IGpuRef<DrawingInstruction>? handle = null;
        graph.ConnectPreparedBuffer(resources, data, 0, 1, reference => handle = reference);
        IGpuRef<DrawingInstruction>? siblingHandle = null;
        graph.ConnectPreparedBuffer(resources, data, 0, 1, reference => siblingHandle = reference);
        resources.WhenReady(() =>
        {
            Assert.Same(ProfilingDevice.Owner(handle!), ProfilingDevice.Owner(siblingHandle!));
            readyBeforeRead = true;
        });
        using CompiledGraphicsPipeline compiled = graph.Compile();
        Assert.Equal(new[] { "upload", "read" }, compiled.PassNames);
        Assert.Equal(1, device.NativeBuffers);
        using var commands = new ProfilingCommands();
        compiled.Record(commands);
        Assert.Equal(2, device.NativeBuffers);
        Assert.Single(device.Tables);
        Assert.Contains("shader-copy", commands.Events);
        Assert.Equal(0, device.Copies);
        commands.Dispose();
    }

    /// <summary>Materialization uses live execution order, not reservation collection order.</summary>
    [Fact]
    public void MaterializationFollowsActualLivePassOrder()
    {
        var device = new ProfilingDevice { Caps = new() { ArgumentTableBindingLimits = new() { TextureSlots = 2 } } };
        using var graph = new Graph(device);
        using var texture = new DispatchTexture();
        using IGraphicsTextureView a = texture.CreateView();
        using IGraphicsTextureView b = texture.CreateView();
        using IGraphicsTextureView c = texture.CreateView();
        GraphicsPipelineTexture resource = graph.ImportTexture(texture, TextureState.Sampled, ShaderRead);
        GraphicsPipelinePass first = graph.AddPass("first", _ => { }).UseNativeView(resource, a, ShaderRead).KeepAlive();
        GraphicsPipelinePass middle = graph.AddPass("middle", _ => { }).UseNativeView(resource, b, ShaderRead).KeepAlive();
        GraphicsPipelinePass last = graph.AddPass("last", _ => { }).UseNativeView(resource, c, ShaderRead).KeepAlive();
        ShaderResources resources = graph.CreatePreparedPayload();

        // Collection order last/first/middle would place last and first together. Execution must not.
        ShaderResources lastResources = resources;
        IGpuRef<IGraphicsTextureView>? lastHandle = null;
        lastResources.RegisterTexture(c, reference => lastHandle = reference);
        last.AttachPreparedPayload(lastResources);
        ShaderResources firstResources = resources.CreateSibling();
        IGpuRef<IGraphicsTextureView>? firstHandle = null;
        firstResources.RegisterTexture(a, reference => firstHandle = reference);
        first.AttachPreparedPayload(firstResources);
        ShaderResources middleResources = resources.CreateSibling();
        IGpuRef<IGraphicsTextureView>? middleHandle = null;
        middleResources.RegisterTexture(b, reference => middleHandle = reference);
        middle.AttachPreparedPayload(middleResources);
        using CompiledGraphicsPipeline compiled = graph.Compile();
        Assert.Equal(new[] { "first", "middle", "last" }, compiled.PassNames);
        using var commands = new ProfilingCommands();
        compiled.Record(commands);
        Assert.Equal(new uint[] { 2, 1 }, device.Tables.Select(desc => desc.TextureCapacity));
        Assert.Same(ProfilingDevice.Owner(firstHandle!), ProfilingDevice.Owner(middleHandle!));
        Assert.NotSame(ProfilingDevice.Owner(firstHandle!), ProfilingDevice.Owner(lastHandle!));
        commands.Dispose();
    }

    /// <summary>Ordinary drawing and real effects use one graph allocator but isolate sampled attachments.</summary>
    /// <returns>The asynchronous test completion.</returns>
    [Fact]
    public async Task OrdinaryAndEffectAttachmentsUseIsolatedGraphOwnedTablesAsync()
    {
        var device = new ProfilingDevice();
        using var graph = new Graph(device);
        using var targetTexture = new DispatchTexture();
        GraphicsPipelineTexture target = graph.ImportTexture(targetTexture, TextureState.ColorAttachment, new(PipelineStage.ColorOutput, ResourceAccess.ColorWrite));
        var canvas = new RenderGraphCanvas2D();
        canvas.Begin();
        canvas.FillCircle(new(8), 2, new SRgba<float>(1, 0, 0, 1));
        canvas.BeginLayer(new() { ContentBounds = new(0, 0, 16, 16), Effects = scope => scope.AppendOpacity(scope.Source, 0.5f) });
        canvas.FillCircle(new(8), 3, new SRgba<float>(0, 1, 0, 1));
        canvas.EndLayer();
        using var renderer = new RenderGraphRenderer2D(
            DrawingCommandRenderers2D.CreateDefault(),
            canvas.End(),
            new() { Texture = target, Description = new() { Width = 16, Height = 16, Format = TextureFormat.Rgba8Srgb, Usage = targetTexture.Usage }, LoadOp = AttachmentLoadOp.Clear },
            new DrawingGraphBindings2D(graph));
        using PreparedDrawingPasses2D prepared = await graph.Append2D(renderer);
        Assert.Empty(device.Tables);
        using CompiledGraphicsPipeline compiled = graph.Compile();
        using var commands = new ProfilingCommands();
        compiled.Record(commands);
        Assert.Contains("image-effect", compiled.PassNames);
        Assert.Equal(4, device.Tables.Count);
        Assert.Equal(new uint[] { 0, 0, 1, 2 }, device.Tables.Select(table => table.TextureCapacity));
        Assert.Equal(new uint[] { 2, 2, 0, 2 }, device.Tables.Select(table => table.BufferCapacity));
        Assert.Equal(4, commands.Events.OfType<IArgumentTable>().Distinct().Count());
        RecordedDrawRange[] records = commands.Events.OfType<RecordedDrawRange>().ToArray();
        Assert.Equal(2, records.Length);
        Assert.NotSame(ProfilingDevice.Owner(records[0].Records), ProfilingDevice.Owner(records[1].Records));
        Assert.All(records, root => Assert.Same(ProfilingDevice.Owner(root.Records), ProfilingDevice.Owner(root.PageMetadata)));
        DrawingArguments compositor = Assert.Single(commands.Events.OfType<DrawingArguments>());
        Assert.Same(ProfilingDevice.Owner(compositor.Instructions), ProfilingDevice.Owner(compositor.Data));
        Assert.DoesNotContain(records, root => ReferenceEquals(ProfilingDevice.Owner(root.Records), ProfilingDevice.Owner(compositor.Instructions)));
        Assert.All(device.Instructions, instruction =>
            Assert.Same(ProfilingDevice.Owner(instruction.Texture), ProfilingDevice.Owner(instruction.Sampler)));
        commands.Dispose();
        compiled.Dispose();
        prepared.Dispose();
        Assert.Equal(0, device.ActiveTables);
    }

    /// <summary>Late builder mutations cannot widen the declaration snapshot of an already compiled plan.</summary>
    [Fact]
    public void PreparationUsesCompiledDeclarationsRatherThanMutableBuilderPass()
    {
        var device = new ProfilingDevice();
        using var graph = new Graph(device);
        using var texture = new DispatchTexture();
        GraphicsPipelineTexture image = graph.ImportTexture(texture, TextureState.Sampled, ShaderRead);
        GraphicsPipelinePass pass = graph.AddPass("frozen", _ => { }).KeepAlive();
        using CompiledGraphicsPipeline compiled = graph.Compile();
        pass.UseTexture(image, TextureState.Sampled, ShaderRead);
        compiled.Retain(new ProbePreparation(context => context.CreateTextureView(pass, image)));
        using var commands = new ProfilingCommands();
        Assert.Throws<ArgumentException>(() => compiled.Record(commands));
        Assert.Empty(commands.Events);
        commands.Dispose();
    }

    /// <summary>Inherited registration never exempts a graph allocation from its actual pass declaration.</summary>
    [Fact]
    public void InheritedBufferRegistrationCannotSmuggleAnUndeclaredGraphImport()
    {
        var device = new ProfilingDevice { ValidationEnabled = true };
        using var graph = new Graph(device);
        using IGraphicsBuffer<uint> buffer = device.CreateBuffer<uint>(new() { Count = 4, Usage = BufferUsage.ShaderRead });
        graph.ImportBuffer(buffer, ShaderRead);
        ShaderResources resources = graph.CreatePreparedPayload();
        ShaderResources baseResources = resources;
        baseResources.RegisterBuffer(buffer.SliceElements(0, 1), _ => { });
        GraphicsPipelinePass pass = graph.AddPass("private", _ => { }).KeepAlive();
        pass.AttachPreparedPayload(baseResources);
        using CompiledGraphicsPipeline compiled = graph.Compile();
        using var commands = new ProfilingCommands();
        Assert.Throws<ArgumentException>(() => compiled.Record(commands));
        Assert.Empty(device.Tables);
        Assert.Empty(commands.Events);
        commands.Dispose();
    }

    private sealed class ProbePreparation(Action<GraphicsPipelinePreparationContext> prepare) : IGraphicsPipelinePreparation
    {
        public void Validate()
        {
        }

        public void Prepare(GraphicsPipelinePreparationContext context) => prepare(context);

        public void Dispose()
        {
        }
    }
}
