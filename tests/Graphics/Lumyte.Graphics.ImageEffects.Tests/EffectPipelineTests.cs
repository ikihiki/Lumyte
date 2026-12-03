using System.Reflection;
using Lumyte.Graphics.Abstractions;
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
        var pipeline = ImageEffectPipeline.Create(new Foreign(Source(first, 0)));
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
        Assert.Throws<AggregateException>(graph.Dispose);
        graph.Dispose();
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

    private static IGraphicDevice Device() => DispatchProxy.Create<IGraphicDevice, ImageEffectTests.UnusedDeviceProxy>();

    private static EffectImage Source(Graph graph, int x) => new(graph.CreateTexture(new() { Width = 4, Height = 4, Format = TextureFormat.Rgba16Float, Usage = TextureUsage.Sampled | TextureUsage.RenderAttachment }), new(x, 0, 4, 4), EffectColorSemantic.DisplayLinear);

    private record Forward(int Count = 1) : ImageEffectDefinition
    {
        private int _calls;

        public override int InputCount => Count;

        internal int Calls => _calls;

        internal int[] InputXs { get; private set; } = [];

        public override EffectPixelRect GetOutputBounds(ReadOnlySpan<EffectPixelRect> inputs) => inputs[^1];

        public override EffectPixelRect GetRequiredInputBounds(int inputIndex, EffectPixelRect output) => output;

        public override EffectImage AppendPasses(EffectPreparationContext context, Graph plan, ReadOnlySpan<EffectImage> inputs)
        {
            Interlocked.Increment(ref _calls);
            InputXs = inputs.ToArray().Select(image => image.Bounds.X).ToArray();
            return inputs[^1];
        }
    }

    private sealed record Generator() : Forward(0)
    {
        public override EffectPixelRect GetOutputBounds(ReadOnlySpan<EffectPixelRect> inputs) => new(0, 0, 4, 4);

        public override EffectImage AppendPasses(EffectPreparationContext context, Graph plan, ReadOnlySpan<EffectImage> inputs) => Source(plan, 0) with { ColorSemantic = context.ColorSemantic };
    }

    private sealed record Foreign(EffectImage Image) : Forward
    {
        public override EffectImage AppendPasses(EffectPreparationContext context, Graph plan, ReadOnlySpan<EffectImage> inputs) => Image;
    }

    private sealed record Failing(RetryResource Resource) : Forward
    {
        public override EffectImage AppendPasses(EffectPreparationContext context, Graph plan, ReadOnlySpan<EffectImage> inputs)
        {
            context.Own(Resource);
            throw new InvalidOperationException("Injected pipeline failure.");
        }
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
