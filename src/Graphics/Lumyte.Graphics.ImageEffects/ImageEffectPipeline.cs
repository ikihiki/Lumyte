using Lumyte.Graphics.Abstractions;
using Lumyte.Graphics.Pipelines;
using Lumyte.Pipelines;
using PipelineBuilder = Lumyte.Graphics.Pipelines.GraphicsPipelineBuilder;

namespace Lumyte.Graphics.ImageEffects;

/// <summary>Reusable effect topology specialized into canonical graphics templates before final GPU planning.</summary>
/// <remarks>Contains no graph-local images, prepared resources or execution state. Effect definitions remain borrowed immutable author data.</remarks>
public sealed class ImageEffectPipeline
{
    private const int MaxStages = 4096;
    private const int MaxOperands = 262144;
    private readonly Operation[] _operations;
    private readonly PipelineTemplate _template;
    private readonly PipelineBudget _budget = new() { MaxStages = MaxStages, MaxEdges = MaxOperands, MaxControls = MaxStages };

    private ImageEffectPipeline(Operation[] operations, int inputCount)
    {
        _operations = operations;
        InputCount = inputCount;
        var stages = new PipelineStageDefinition[operations.Length];
        var edges = new List<PipelineDependency>();
        for (int i = 0; i < operations.Length; i++)
        {
            stages[i] = new(new LogicalStageKey($"image-effect/{i}"));
            foreach (int predecessor in operations[i].Inputs.Distinct())
            {
                edges.Add(new(predecessor, i));
            }
        }

        _template = new PipelineTemplate(stages, edges.ToArray(), _budget);
    }

    /// <summary>Gets the number of source and operation stages in the analyzed definition.</summary>
    public int StageCount => _operations.Length;

    /// <summary>Gets the required ordered input count; graph-derived pipelines bind one source image.</summary>
    public int InputCount { get; }

    /// <summary>Analyzes one effect with independently bound ordered inputs, including zero-input generators.</summary>
    /// <param name="effect">The borrowed immutable effect.</param>
    /// <returns>A reusable definition, not a submitted or prepared GPU plan.</returns>
    public static ImageEffectPipeline Create(ImageEffectDefinition effect)
    {
        ArgumentNullException.ThrowIfNull(effect);
        int count = effect.InputCount;
        if (count < 0 || count >= MaxStages)
        {
            throw new ArgumentOutOfRangeException(nameof(effect), "Effect inputs and result must fit 4096 stages.");
        }

        var operations = new Operation[count + 1];
        for (int i = 0; i < count; i++)
        {
            operations[i] = new(null, [], i);
        }

        operations[count] = new(effect, Enumerable.Range(0, count).ToArray(), -1);
        return new(operations, count);
    }

    /// <summary>Freezes actual GPU recipes for checked image metadata without binding any execution handles.</summary>
    /// <param name="inputs">The exact input descriptor, bounds and semantic contracts.</param>
    /// <param name="generatorSemantic">The interpretation used by zero-input generators.</param>
    /// <returns>A reusable graphics template for this metadata specialization.</returns>
    /// <remarks>No specialization cache is retained. Different origins or semantics specialize again at Append, before final compile or Record.</remarks>
    public ImageEffectGraphicsTemplate Specialize(ReadOnlySpan<EffectImageSchema> inputs, EffectColorSemantic generatorSemantic = EffectColorSemantic.DisplayLinear)
    {
        if (inputs.Length != InputCount)
        {
            throw new ArgumentException("The input schema count must match the topology.", nameof(inputs));
        }

        if (!Enum.IsDefined(generatorSemantic))
        {
            throw new ArgumentException("Unknown generator color interpretation.", nameof(generatorSemantic));
        }

        var builder = new GraphicsPipelineTemplateBuilder();
        EffectImageSchema[] schemas = inputs.ToArray();
        var native = new GraphicsLinkedTextureField<ImageEffectFrame>[schemas.Length];
        var logical = new GraphicsResourceField<EffectStageData, IGraphicsTexture>[schemas.Length];
        var origins = new GraphicsResourceOrigin[schemas.Length];
        for (int index = 0; index < schemas.Length; index++)
        {
            EffectImageSchema schema = schemas[index];
            ArgumentNullException.ThrowIfNull(schema.Description);
            if (schema.Bounds.IsEmpty || !Enum.IsDefined(schema.ColorSemantic) || schema.Description.Width != schema.Bounds.Width || schema.Description.Height != schema.Bounds.Height || schema.Description.Format != TextureFormat.Rgba16Float || schema.Description.MipLevels != 1 || schema.Description.ArrayLayers != 1 || (schema.Description.Usage & TextureUsage.Sampled) == 0)
            {
                throw new ArgumentException("Input schema must describe a sampled Rgba16Float image matching positive bounds.", nameof(inputs));
            }

            int slot = index;
            var descriptor = GraphicsResourceDescriptor.Texture(schema.Description);
            native[index] = new($"effect-input-{index}", descriptor, frame => frame.Inputs[slot].Texture);
            logical[index] = new($"effect-input-{index}", descriptor, data => data.Images[slot]);
            origins[index] = new(logical[index], GraphicsResourceSource.Field(native[index]));
        }

        var services = new GraphicsInputField<ImageEffectFrame, (IGraphicDevice Device, ImageEffectShaders? Shaders)>("services", frame => (frame.Device, frame.Shaders));
        var rootContract = new GraphicsStageContract<ImageEffectFrame, EffectStageData>(
            new([.. native, services]),
            new(logical),
            origins,
            [],
            GraphicsStageEffects.None,
            inputProjection: projection =>
        {
            (IGraphicDevice device, ImageEffectShaders? shaders) = projection.Value(services);
            return new(device, shaders, native.Select(projection.Resource).ToArray());
        },
            validateInput: frame =>
        {
            if (frame.Inputs.Count != schemas.Length)
            {
                throw new ArgumentException("Effect input count differs from specialization.");
            }

            for (int index = 0; index < schemas.Length; index++)
            {
                EffectImage image = frame.Inputs[index];
                ImageEffectPipelineExtensions.ValidateImage(image);
                if (image.Bounds != schemas[index].Bounds || image.ColorSemantic != schemas[index].ColorSemantic || !ReferenceEquals(image.Texture.Owner.Device, frame.Device))
                {
                    throw new ArgumentException("Effect input metadata or device differs from specialization.");
                }
            }
        });
        GraphicsValue<EffectStageData> root = builder.Input(new GraphicsInputStage<ImageEffectFrame, EffectStageData>(rootContract));
        EffectTemplateImage[] symbols = logical.Select((field, index) => EffectTemplateImage.FromStage(root, field, schemas[index].Bounds, schemas[index].ColorSemantic)).ToArray();
        var environment = new Environment(builder, new EffectTemplateContext(generatorSemantic, root), symbols, new EffectTemplateImage[_operations.Length]);
        using var plan = new CompiledPipelinePlan<Environment>(_template, budget: _budget);
        {
            ValueTask execution = plan.ExecuteAsync(new Executor(_operations), environment);
            if (!execution.IsCompleted)
            {
                throw new InvalidOperationException("Effect pass declaration must finish inline.");
            }

            execution.GetAwaiter().GetResult();
            EffectTemplateImage output = environment.Results[^1];
            return new(builder.Compile<ImageEffectFrame, EffectStageData>(output.Value), symbols, output);
        }
    }

    /// <summary>Composes this immutable topology through existing typed stage inputs and services.</summary>
    /// <param name="builder">The common typed definition author.</param>
    /// <param name="context">The CPU-service producer and color interpretation.</param>
    /// <param name="inputs">Exact typed logical image producers in source order.</param>
    /// <returns>The checked typed logical output of the composed effect stages.</returns>
    public EffectTemplateImage Compose(GraphicsPipelineTemplateBuilder builder, EffectTemplateContext context, ReadOnlySpan<EffectTemplateImage> inputs)
    {
        ArgumentNullException.ThrowIfNull(builder);
        ArgumentNullException.ThrowIfNull(context);
        if (inputs.Length != InputCount)
        {
            throw new ArgumentException("Effect input count differs from the frozen topology.", nameof(inputs));
        }

        foreach (EffectTemplateImage input in inputs)
        {
            if (input.Field is null)
            {
                throw new ArgumentException("Composition requires a declared typed image producer.", nameof(inputs));
            }

            _ = input.Value.Resource(input.Field);
        }

        var environment = new Environment(builder, context, inputs.ToArray(), new EffectTemplateImage[_operations.Length]);
        using var plan = new CompiledPipelinePlan<Environment>(_template, budget: _budget);
        ValueTask execution = plan.ExecuteAsync(new Executor(_operations), environment);
        if (!execution.IsCompleted)
        {
            throw new InvalidOperationException("Effect declaration must complete inline.");
        }

        execution.GetAwaiter().GetResult();
        return environment.Results[^1];
    }

    internal static ImageEffectPipeline FromGraph(ImageEffectGraph graph)
    {
        var operations = new List<Operation>();
        var indices = new Dictionary<ImageEffectNode, int>(ReferenceEqualityComparer.Instance);
        int operands = 0;
        Visit(graph.Root);
        return new(operations.ToArray(), 1);

        int Visit(ImageEffectNode node)
        {
            if (indices.TryGetValue(node, out int existing))
            {
                return existing;
            }

            Operation result;
            if (node is SourceEffectNode)
            {
                result = new(null, [], 0);
            }
            else if (node is EffectOperationNode operation)
            {
                if (operation.Inputs.Count > MaxOperands - operands)
                {
                    throw new NotSupportedException("An effect pipeline supports at most 262144 input operands.");
                }

                operands += operation.Inputs.Count;
                int[] inputs = new int[operation.Inputs.Count];
                for (int i = 0; i < inputs.Length; i++)
                {
                    inputs[i] = Visit(operation.Inputs[i]);
                }

                result = new(operation.Definition, inputs, -1);
            }
            else
            {
                throw new NotSupportedException("Unknown effect operation.");
            }

            if (operations.Count >= MaxStages)
            {
                throw new NotSupportedException("An effect pipeline supports at most 4096 distinct stages.");
            }

            int index = operations.Count;
            operations.Add(result);
            indices.Add(node, index);
            return index;
        }
    }

    internal EffectImage Append(PipelineBuilder graph, EffectPreparationContext context, ReadOnlySpan<EffectImage> inputs)
    {
        if (inputs.Length != InputCount)
        {
            throw new ArgumentException("The image count must match the pipeline input count.", nameof(inputs));
        }

        ImageEffectPipelineExtensions.ValidateContext(graph, context, inputs.IsEmpty ? context.ColorSemantic : inputs[0].ColorSemantic);
        foreach (EffectImage input in inputs)
        {
            ValidateImage(graph, input);
            if (input.ColorSemantic != context.ColorSemantic)
            {
                throw new ArgumentException("Pipeline inputs must use the context color semantic.", nameof(inputs));
            }
        }

        try
        {
            using ImageEffectGraphicsTemplate specialized = Specialize(inputs.ToArray().Select(input => new EffectImageSchema(input.Bounds, input.ColorSemantic, input.Texture.Description)).ToArray(), context.ColorSemantic);
            return specialized.Invoke(graph, inputs, context.Shaders);
        }
        catch
        {
            context.Close();
            throw;
        }
    }

    private static void ValidateImage(PipelineBuilder graph, EffectImage image)
    {
        ImageEffectPipelineExtensions.ValidateImage(image);
        if (!ReferenceEquals(image.Texture.Owner, graph))
        {
            throw new ArgumentException("Effect images must belong to the destination graph.", nameof(image));
        }
    }

    private sealed record Operation(ImageEffectDefinition? Definition, int[] Inputs, int Source);

    private sealed record Environment(GraphicsPipelineTemplateBuilder Graph, EffectTemplateContext Context, EffectTemplateImage[] Inputs, EffectTemplateImage[] Results);

    private sealed class Executor(Operation[] operations) : IPipelineEnvironmentExecutor<Environment>
    {
        public void EnterBoundary(LogicalStageKey key, int callSiteId, Environment environment, PipelineStageCompletionToken completion) => throw new InvalidOperationException("Effect declaration has no Command boundaries.");

        public void Start(LogicalStageKey key, int callSiteId, Environment environment, PipelineStageCompletionToken completion)
        {
            Operation operation = operations[callSiteId];
            EffectTemplateImage output;
            if (operation.Definition is ImageEffectDefinition effect)
            {
                if (effect.InputCount != operation.Inputs.Length)
                {
                    throw new InvalidOperationException("An analyzed effect changed its input count.");
                }

                var images = new EffectTemplateImage[operation.Inputs.Length];
                var bounds = new EffectPixelRect[images.Length];
                EffectColorSemantic semantic = images.Length == 0 ? environment.Context.ColorSemantic : environment.Results[operation.Inputs[0]].ColorSemantic;
                for (int i = 0; i < images.Length; i++)
                {
                    images[i] = environment.Results[operation.Inputs[i]];
                    bounds[i] = images[i].Bounds;
                    if (images[i].ColorSemantic != semantic)
                    {
                        throw new InvalidOperationException("Effect inputs must use the same color semantic.");
                    }
                }

                EffectPixelRect expected = effect.GetOutputBounds(bounds);
                if (expected.IsEmpty)
                {
                    throw new InvalidOperationException("An effect must declare positive output dimensions.");
                }

                output = effect.DeclarePasses(environment.Context.WithColorSemantic(semantic), environment.Graph, images);
                if (output.Bounds != expected || output.ColorSemantic != effect.GetOutputColorSemantic(semantic))
                {
                    throw new InvalidOperationException("An effect must match its declared output bounds and color semantic.");
                }
            }
            else
            {
                output = environment.Inputs[operation.Source];
            }

            if (output.Texture is null || output.Bounds.IsEmpty || !Enum.IsDefined(output.ColorSemantic))
            {
                throw new InvalidOperationException("Effect declaration returned an invalid image schema.");
            }

            environment.Graph.Check(output.Texture);
            TextureDesc description = output.Texture.Description;
            if (description.Width != output.Bounds.Width || description.Height != output.Bounds.Height || description.Format != TextureFormat.Rgba16Float || description.MipLevels != 1 || description.ArrayLayers != 1 || (description.Usage & TextureUsage.Sampled) == 0)
            {
                throw new InvalidOperationException("Effect output must be a sampled, single-mip/layer Rgba16Float texture matching its declared bounds.");
            }

            environment.Results[callSiteId] = output;
            completion.TryComplete();
        }
    }
}
