using System.Reflection;
using Lumyte.Graphics.Abstractions;
using Lumyte.Graphics.Pipelines;
using Xunit;
using Graph = Lumyte.Graphics.Pipelines.GraphicsPipelineBuilder;

namespace Lumyte.Graphics.ImageEffects.Tests;

/// <summary>Effect dependency analysis is reusable while every append owns fresh graph-local state.</summary>
public sealed class EffectPipelineTests
{
    /// <summary>Compilation does not run author code and shared nodes become one operation.</summary>
    [Fact]
    public void CompilationIsSharedAndDoesNotPrepareEffects()
    {
        var effect = new Forward();
        var shared = ImageEffectGraph.Create(effect, ImageEffectGraph.Source());
        var root = ImageEffectGraph.Create(new Forward(2), shared, shared);
        ImageEffectPipeline pipeline = root.Compile();
        Assert.Same(pipeline, root.Compile());
        Assert.Equal(3, pipeline.StageCount);
        Assert.Equal(1, pipeline.InputCount);
        Assert.Equal(0, effect.Calls);
        using var first = new Graph(Device());
        using var second = new Graph(Device());
        EffectImage inputA = Source(first, 1);
        EffectImage inputB = Source(second, 9);
        Assert.Equal(inputA, first.AppendEffectPipeline(pipeline, inputA));
        Assert.Equal(inputB, second.AppendEffectPipeline(pipeline, inputB));
        Assert.Equal(2, effect.Calls);
        Assert.Equal(inputA, first.AppendEffects(root, inputA));
        Assert.Equal(3, effect.Calls);
    }

    /// <summary>Dedicated effect pipelines preserve arbitrary ordered inputs without packing operations.</summary>
    /// <param name="count">The number of independent input images.</param>
    [Theory]
    [InlineData(1)]
    [InlineData(2)]
    [InlineData(3)]
    [InlineData(4)]
    [InlineData(5)]
    [InlineData(6)]
    [InlineData(7)]
    [InlineData(8)]
    [InlineData(9)]
    [InlineData(10)]
    public void OrderedInputsAreBoundDirectly(int count)
    {
        var effect = new Forward(count);
        var pipeline = ImageEffectPipeline.Create(effect);
        Assert.Equal(count + 1, pipeline.StageCount);
        Assert.Equal(count, pipeline.InputCount);
        using var graph = new Graph(Device());
        EffectImage[] inputs = Enumerable.Range(0, count).Select(index => Source(graph, index)).ToArray();
        Assert.Equal(inputs[^1], graph.AppendEffectPipeline(pipeline, inputs));
        Assert.Equal(Enumerable.Range(0, count), effect.InputXs);
        Assert.Equal(1, effect.Calls);
    }

    /// <summary>Zero-input direct generators use the supplied context rather than requiring a synthetic input.</summary>
    [Fact]
    public void GeneratorsRetainSemanticWithoutGpuAllocation()
    {
        var effect = new Generator();
        var pipeline = ImageEffectPipeline.Create(effect);
        Assert.Equal(0, pipeline.InputCount);
        Assert.Equal(1, pipeline.StageCount);
        using var graph = new Graph(Device());
        using var context = new EffectPreparationContext(graph.Device!, EffectColorSemantic.SceneLinear);
        EffectImage output = graph.AppendEffectPipelineWithContext(pipeline, context);
        Assert.Equal(EffectColorSemantic.SceneLinear, output.ColorSemantic);
        ImageEffectPipeline graphPipeline = ImageEffectGraph.Create(effect).Compile();
        Assert.Equal(1, graphPipeline.InputCount);
        output = graph.AppendEffectPipeline(graphPipeline, Source(graph, 0) with { ColorSemantic = EffectColorSemantic.SceneLinear });
        Assert.Equal(EffectColorSemantic.SceneLinear, output.ColorSemantic);
    }

    /// <summary>Foreign inputs are rejected before the first effect runs, even for identity operations.</summary>
    [Fact]
    public void ForeignInputsAreRejectedBeforeAuthorCode()
    {
        var effect = new Forward();
        var pipeline = ImageEffectPipeline.Create(effect);
        using var first = new Graph(Device());
        using var second = new Graph(first.Device);
        Assert.Throws<ArgumentException>(() => second.AppendEffectPipeline(pipeline, Source(first, 0)));
        Assert.Equal(0, effect.Calls);
    }

    /// <summary>Invalid image and input counts fail before author code.</summary>
    [Fact]
    public void InputsAreValidatedBeforeMutation()
    {
        var effect = new Forward(2);
        var pipeline = ImageEffectPipeline.Create(effect);
        using var graph = new Graph(Device());
        EffectImage input = Source(graph, 0);
        Assert.Throws<ArgumentException>(() => graph.AppendEffectPipeline(pipeline, input));
        Assert.Throws<ArgumentNullException>(() => graph.AppendEffectPipeline(pipeline, input, default));
        Assert.Throws<ArgumentException>(() => graph.AppendEffectPipeline(pipeline, input, input with { ColorSemantic = EffectColorSemantic.SceneLinear }));
        Assert.Throws<ArgumentNullException>(() => graph.AppendEffectPipeline(pipeline, (EffectImage[])null!));
        Assert.Throws<ArgumentNullException>(() => graph.AppendEffectPipeline(null!, input));
        Assert.Equal(0, effect.Calls);
    }

    /// <summary>A foreign output faults the append and closes its retained preparation owner.</summary>
    [Fact]
    public void ForeignOutputIsNotPublished()
    {
        using var first = new Graph(Device());
        using var second = new Graph(first.Device);
        var pipeline = ImageEffectPipeline.Create(new Foreign(TemplateSource(new Lumyte.Graphics.Pipelines.GraphicsPipelineTemplateBuilder())));
        Assert.Throws<ArgumentException>(() => second.AppendEffectPipeline(pipeline, Source(second, 0)));
        Assert.Throws<ObjectDisposedException>(() => second.Compile());
    }

    /// <summary>Partial failure suppresses downstream operations and retains failed cleanup for retry.</summary>
    [Fact]
    public void FailureSuppressesTailAndKeepsRetryableOwner()
    {
        var resource = new RetryResource();
        var tail = new Forward();
        var root = ImageEffectGraph.Create(tail, ImageEffectGraph.Create(new Failing(resource), ImageEffectGraph.Source()));
        ImageEffectPipeline pipeline = root.Compile();
        using var graph = new Graph(Device());
        Assert.Throws<InvalidOperationException>(() => graph.AppendEffectPipeline(pipeline, Source(graph, 0)));
        Assert.Equal(0, tail.Calls);
        Assert.Equal(0, resource.Attempts);
        Assert.Throws<ObjectDisposedException>(() => graph.Compile());
        graph.Dispose();
        Assert.Equal(0, resource.Attempts);
        Assert.Throws<InvalidOperationException>(resource.Dispose);
        resource.Dispose();
        Assert.Equal(2, resource.Attempts);
    }

    /// <summary>Definition limits are checked while compiling and never invoke effect handlers.</summary>
    [Fact]
    public void CompiledBudgetsRejectOversizedTopology()
    {
        ImageEffectGraph[] children = Enumerable.Range(0, 4096).Select(_ => ImageEffectGraph.Source()).ToArray();
        var effect = new Forward(children.Length);
        var root = ImageEffectGraph.Create(effect, children);
        Assert.Throws<NotSupportedException>(() => root.Compile());
        Assert.Equal(0, effect.Calls);
        Assert.Throws<ArgumentOutOfRangeException>(() => ImageEffectPipeline.Create(effect));
        Assert.Equal(4096, ImageEffectPipeline.Create(new Forward(4095)).StageCount);
        var source = ImageEffectGraph.Source();
        var many = ImageEffectGraph.Create(new Forward(262145), Enumerable.Repeat(source, 262145).ToArray());
        Assert.Throws<NotSupportedException>(() => many.Compile());
    }

    /// <summary>One immutable definition may declare independent graph instances concurrently.</summary>
    /// <returns>The verification task.</returns>
    [Fact]
    public async Task ConcurrentGraphsDoNotShareResultsAsync()
    {
        var effect = new Forward();
        var definition = ImageEffectGraph.Create(effect, ImageEffectGraph.Source());
        await Task.WhenAll(Enumerable.Range(0, 16).Select(index => Task.Run(() =>
        {
            ImageEffectPipeline pipeline = definition.Compile();
            using var graph = new Graph(Device());
            EffectImage input = Source(graph, index);
            Assert.Equal(input, graph.AppendEffectPipeline(pipeline, input));
        })));
        Assert.Equal(16, effect.Calls);
    }

    /// <summary>Checks specializing once freezes GPU recipes and native shader inputs remain per invocation.</summary>
    [Fact]
    public void ExplicitGraphicsSpecializationDoesNotReplayAuthors()
    {
        var seen = new List<ImageEffectShaders?>();
        var effect = new CaptureShaderInputs(seen);
        var pipeline = ImageEffectPipeline.Create(effect);
        var bounds = new EffectPixelRect(2, -3, 4, 4);
        var description = new TextureDesc { Width = 4, Height = 4, Format = TextureFormat.Rgba16Float, Usage = TextureUsage.Sampled | TextureUsage.RenderAttachment };
        using ImageEffectGraphicsTemplate specialized = pipeline.Specialize([new(bounds, EffectColorSemantic.SceneLinear, description)]);
        Assert.Equal(1, effect.Declarations);
        Assert.Equal(1, specialized.Template.PassCount);
        var artifact = ShaderArtifact.PackTarget(ShaderTarget.Wgsl, ShaderStage.Vertex, "main", "test", [1], "{}");
        var firstShaders = new ImageEffectShaders(artifact, artifact);
        var secondShaders = new ImageEffectShaders(artifact, artifact);
        using var first = new Graph(Device());
        using var second = new Graph(Device());
        EffectImage firstInput = Source(first, bounds.X) with { Bounds = bounds, ColorSemantic = EffectColorSemantic.SceneLinear };
        EffectImage secondInput = Source(second, bounds.X) with { Bounds = bounds, ColorSemantic = EffectColorSemantic.SceneLinear };
        Assert.Equal(firstInput, specialized.Invoke(first, [firstInput], firstShaders));
        Assert.Equal(secondInput, specialized.Invoke(second, [secondInput], secondShaders));
        Assert.Equal(1, effect.Declarations);
        Assert.Empty(seen);
        Assert.Throws<ArgumentException>(() => specialized.Invoke(first, [firstInput with { Bounds = bounds.Offset(1, 0) }], firstShaders));
        specialized.Dispose();
        Assert.Throws<ObjectDisposedException>(() => specialized.Invoke(first, [firstInput], firstShaders));
        using Lumyte.Graphics.Pipelines.CompiledGraphicsPipeline firstPlan = first.Compile();
        using Lumyte.Graphics.Pipelines.CompiledGraphicsPipeline secondPlan = second.Compile();
        using IGraphicsCommandBuffer firstCommands = DispatchProxy.Create<IGraphicsCommandBuffer, EffectOperationTests.CommandStateProxy>();
        using IGraphicsCommandBuffer secondCommands = DispatchProxy.Create<IGraphicsCommandBuffer, EffectOperationTests.CommandStateProxy>();
        firstPlan.Record(firstCommands);
        secondPlan.Record(secondCommands);
        Assert.Equal(2, seen.Count);
        Assert.Same(firstShaders, seen[0]);
        Assert.Same(secondShaders, seen[1]);
        Assert.Equal(1, effect.Declarations);
    }

    /// <summary>Rejects custom output descriptor violations while specializing, before any native preparation.</summary>
    /// <param name="field">The descriptor field inconsistent with an effect image.</param>
    [Theory]
    [InlineData("width")]
    [InlineData("height")]
    [InlineData("format")]
    [InlineData("mips")]
    [InlineData("layers")]
    [InlineData("usage")]
    public void SpecializationRejectsInvalidOutputDescriptors(string field)
    {
        var valid = new TextureDesc { Width = 2, Height = 2, Format = TextureFormat.Rgba16Float, Usage = TextureUsage.Sampled | TextureUsage.RenderAttachment };
        TextureDesc invalid = field switch
        {
            "width" => valid with { Width = 1 },
            "height" => valid with { Height = 1 },
            "format" => valid with { Format = TextureFormat.Rgba8Unorm },
            "mips" => valid with { MipLevels = 2 },
            "layers" => valid with { ArrayLayers = 2 },
            "usage" => valid with { Usage = TextureUsage.RenderAttachment },
            _ => throw new ArgumentOutOfRangeException(nameof(field)),
        };
        var pipeline = ImageEffectPipeline.Create(new OutputSchemaEffect(invalid));
        Assert.Throws<InvalidOperationException>(() => pipeline.Specialize([]));
    }

    /// <summary>Rejects a false reported output size without admitting a consumer or acquiring borrowed resources.</summary>
    [Fact]
    public void SpecializationRejectsResizedInputAliasWithoutPreparingBorrowedOwner()
    {
        var resource = new UnpreparedResource();
        var effect = new ResizedAlias(resource);
        var pipeline = ImageEffectPipeline.Create(effect);
        var description = new TextureDesc { Width = 1, Height = 1, Format = TextureFormat.Rgba16Float, Usage = TextureUsage.Sampled | TextureUsage.RenderAttachment };
        Assert.Throws<InvalidOperationException>(() => pipeline.Specialize([new(new(0, 0, 1, 1), EffectColorSemantic.DisplayLinear, description)]));
        Assert.Equal(0, effect.Preparations);
        Assert.Equal(0, resource.Disposals);
        resource.Dispose();
        Assert.Equal(1, resource.Disposals);
    }

    /// <summary>Accepts correctly described generators and input-dependent bounds with explicit semantic conversion.</summary>
    [Fact]
    public void ValidGeneratorsAndDynamicOutputSchemasSpecialize()
    {
        var description = new TextureDesc { Width = 2, Height = 2, Format = TextureFormat.Rgba16Float, Usage = TextureUsage.Sampled | TextureUsage.RenderAttachment };
        using ImageEffectGraphicsTemplate generator = ImageEffectPipeline.Create(new OutputSchemaEffect(description)).Specialize([], EffectColorSemantic.SceneLinear);
        Assert.Equal(1, generator.Template.TextureCount);
        using var graph = new Graph(Device());
        EffectImage generated = generator.Invoke(graph, []);
        Assert.Equal(new EffectPixelRect(7, -3, 2, 2), generated.Bounds);
        Assert.Equal(EffectColorSemantic.DisplayLinear, generated.ColorSemantic);

        var inputBounds = new EffectPixelRect(11, -9, 4, 4);
        TextureDesc inputDescription = description with { Width = 4, Height = 4 };
        using ImageEffectGraphicsTemplate dynamic = ImageEffectPipeline.Create(new DynamicOutputSchema()).Specialize([new(inputBounds, EffectColorSemantic.SceneLinear, inputDescription)]);
        EffectImage input = Source(graph, inputBounds.X) with { Bounds = inputBounds, ColorSemantic = EffectColorSemantic.SceneLinear };
        EffectImage output = dynamic.Invoke(graph, [input]);
        Assert.Equal(inputBounds.Outset(1, 2), output.Bounds);
        Assert.Equal(EffectColorSemantic.DisplayLinear, output.ColorSemantic);
        Assert.NotSame(input.Texture, output.Texture);
        Assert.Equal(1, dynamic.Template.PassCount);
    }

    private static IGraphicDevice Device() => DispatchProxy.Create<IGraphicDevice, ImageEffectTests.UnusedDeviceProxy>();

    private static EffectImage Source(Graph graph, int x) => new(graph.CreateTexture(new() { Width = 4, Height = 4, Format = TextureFormat.Rgba16Float, Usage = TextureUsage.Sampled | TextureUsage.RenderAttachment }), new(x, 0, 4, 4), EffectColorSemantic.DisplayLinear);

    private static EffectTemplateImage TemplateSource(Lumyte.Graphics.Pipelines.GraphicsPipelineTemplateBuilder builder) => new(builder.CreateTexture(new() { Width = 4, Height = 4, Format = TextureFormat.Rgba16Float, Usage = TextureUsage.Sampled | TextureUsage.RenderAttachment }), new(0, 0, 4, 4), EffectColorSemantic.DisplayLinear);

    private record Forward(int Count = 1) : ImageEffectDefinition
    {
        private int _calls;

        public override int InputCount => Count;

        internal int Calls => _calls;

        internal int[] InputXs { get; private set; } = [];

        public override EffectPixelRect GetOutputBounds(ReadOnlySpan<EffectPixelRect> inputs) => inputs[^1];

        public override EffectPixelRect GetRequiredInputBounds(int inputIndex, EffectPixelRect output) => output;

        public override EffectTemplateImage DeclarePasses(EffectTemplateContext context, Lumyte.Graphics.Pipelines.GraphicsPipelineTemplateBuilder plan, ReadOnlySpan<EffectTemplateImage> inputs)
        {
            Interlocked.Increment(ref _calls);
            InputXs = inputs.ToArray().Select(image => image.Bounds.X).ToArray();
            return inputs[^1];
        }
    }

    private sealed record Generator() : Forward(0)
    {
        public override EffectPixelRect GetOutputBounds(ReadOnlySpan<EffectPixelRect> inputs) => new(0, 0, 4, 4);

        public override EffectTemplateImage DeclarePasses(EffectTemplateContext context, Lumyte.Graphics.Pipelines.GraphicsPipelineTemplateBuilder plan, ReadOnlySpan<EffectTemplateImage> inputs) => TemplateSource(plan) with { ColorSemantic = context.ColorSemantic };
    }

    private sealed record Foreign(EffectTemplateImage Image) : Forward
    {
        public override EffectTemplateImage DeclarePasses(EffectTemplateContext context, Lumyte.Graphics.Pipelines.GraphicsPipelineTemplateBuilder plan, ReadOnlySpan<EffectTemplateImage> inputs) => Image;
    }

    private sealed record Failing(RetryResource Resource) : Forward
    {
        public override EffectTemplateImage DeclarePasses(EffectTemplateContext context, Lumyte.Graphics.Pipelines.GraphicsPipelineTemplateBuilder plan, ReadOnlySpan<EffectTemplateImage> inputs)
        {
            context.Prepare(plan, owner => owner.Own(Resource));
            throw new InvalidOperationException("Injected pipeline failure.");
        }
    }

    private sealed record CaptureShaderInputs(List<ImageEffectShaders?> Seen) : Forward
    {
        internal int Declarations { get; private set; }

        public override EffectTemplateImage DeclarePasses(EffectTemplateContext context, Lumyte.Graphics.Pipelines.GraphicsPipelineTemplateBuilder plan, ReadOnlySpan<EffectTemplateImage> inputs)
        {
            Declarations++;
            context.Prepare(plan, owner => Seen.Add(owner.Shaders));
            return inputs[0];
        }
    }

    private sealed record OutputSchemaEffect(TextureDesc Description) : ImageEffectDefinition
    {
        public override int InputCount => 0;

        public override EffectPixelRect GetOutputBounds(ReadOnlySpan<EffectPixelRect> inputs) => new(7, -3, 2, 2);

        public override EffectPixelRect GetRequiredInputBounds(int inputIndex, EffectPixelRect output) => throw new InvalidOperationException();

        public override EffectColorSemantic GetOutputColorSemantic(EffectColorSemantic input) => EffectColorSemantic.DisplayLinear;

        public override EffectTemplateImage DeclarePasses(EffectTemplateContext context, GraphicsPipelineTemplateBuilder plan, ReadOnlySpan<EffectTemplateImage> inputs)
        {
            GraphicsTemplateTexture texture = plan.CreateTexture(Description);
            plan.AddPass("generate", _ => { }).UseTexture(texture, TextureState.ColorAttachment, new(PipelineStage.ColorOutput, ResourceAccess.ColorWrite), discard: true);
            return new(texture, GetOutputBounds([]), EffectColorSemantic.DisplayLinear);
        }
    }

    private sealed record DynamicOutputSchema : ImageEffectDefinition
    {
        public override int InputCount => 1;

        public override EffectPixelRect GetOutputBounds(ReadOnlySpan<EffectPixelRect> inputs) => inputs[0].Outset(1, 2);

        public override EffectPixelRect GetRequiredInputBounds(int inputIndex, EffectPixelRect output) => output;

        public override EffectColorSemantic GetOutputColorSemantic(EffectColorSemantic input) => EffectColorSemantic.DisplayLinear;

        public override EffectTemplateImage DeclarePasses(EffectTemplateContext context, GraphicsPipelineTemplateBuilder plan, ReadOnlySpan<EffectTemplateImage> inputs)
        {
            EffectPixelRect bounds = GetOutputBounds([inputs[0].Bounds]);
            GraphicsTemplateTexture texture = plan.CreateTexture(new TextureDesc { Width = checked((uint)bounds.Width), Height = checked((uint)bounds.Height), Format = TextureFormat.Rgba16Float, Usage = TextureUsage.Sampled | TextureUsage.RenderAttachment });
            plan.AddPass("dynamic-output", _ => { }).UseTexture(texture, TextureState.ColorAttachment, new(PipelineStage.ColorOutput, ResourceAccess.ColorWrite), discard: true);
            return new(texture, bounds, EffectColorSemantic.DisplayLinear);
        }
    }

    private sealed record ResizedAlias(UnpreparedResource Resource) : Forward
    {
        internal int Preparations { get; private set; }

        public override EffectPixelRect GetOutputBounds(ReadOnlySpan<EffectPixelRect> inputs) => new(0, 0, 2, 2);

        public override EffectTemplateImage DeclarePasses(EffectTemplateContext context, GraphicsPipelineTemplateBuilder plan, ReadOnlySpan<EffectTemplateImage> inputs)
        {
            context.Prepare(plan, owner =>
            {
                Preparations++;
                owner.Own(Resource);
            });
            return inputs[0] with { Bounds = GetOutputBounds([inputs[0].Bounds]) };
        }
    }

    private sealed class UnpreparedResource : IDisposable
    {
        internal int Disposals { get; private set; }

        public void Dispose() => Disposals++;
    }

    private sealed class RetryResource : IDisposable
    {
        internal int Attempts { get; private set; }

        public void Dispose()
        {
            if (++Attempts == 1)
            {
                throw new InvalidOperationException("Retry cleanup.");
            }
        }
    }
}
