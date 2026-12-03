using Lumyte.Pipelines;
using RenderGraphBuilder = Lumyte.Graphics.RenderGraph.RenderGraph;

namespace Lumyte.Graphics.ImageEffects;

/// <summary>Reusable analyzed CPU effect topology, lowered through the common pipeline into a caller-owned RenderGraph.</summary>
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

    internal EffectImage Append(RenderGraphBuilder graph, EffectPreparationContext context, ReadOnlySpan<EffectImage> inputs)
    {
        if (inputs.Length != InputCount)
        {
            throw new ArgumentException("The image count must match the pipeline input count.", nameof(inputs));
        }

        ImageEffectRenderGraphExtensions.ValidateContext(graph, context, inputs.IsEmpty ? context.ColorSemantic : inputs[0].ColorSemantic);
        foreach (EffectImage input in inputs)
        {
            ValidateImage(graph, input);
            if (input.ColorSemantic != context.ColorSemantic)
            {
                throw new ArgumentException("Pipeline inputs must use the context color semantic.", nameof(inputs));
            }
        }

        var environment = new Environment(graph, context, inputs.ToArray(), new EffectImage[_operations.Length]);
        using var plan = new CompiledPipelinePlan<Environment>(_template, budget: _budget);
        try
        {
            ValueTask execution = plan.ExecuteAsync(new Executor(_operations), environment);
            if (!execution.IsCompleted)
            {
                throw new InvalidOperationException("Effect pass declaration must finish inline.");
            }

            execution.GetAwaiter().GetResult();
            return environment.Results[^1];
        }
        catch
        {
            context.Close();
            throw;
        }
    }

    private static void ValidateImage(RenderGraphBuilder graph, EffectImage image)
    {
        ImageEffectRenderGraphExtensions.ValidateImage(image);
        if (!ReferenceEquals(image.Texture.Owner, graph))
        {
            throw new ArgumentException("Effect images must belong to the destination graph.", nameof(image));
        }
    }

    private sealed record Operation(ImageEffectDefinition? Definition, int[] Inputs, int Source);

    private sealed record Environment(RenderGraphBuilder Graph, EffectPreparationContext Context, EffectImage[] Inputs, EffectImage[] Results);

    private sealed class Executor(Operation[] operations) : IPipelineEnvironmentExecutor<Environment>
    {
        public void EnterBoundary(LogicalStageKey key, int callSiteId, Environment environment, PipelineStageCompletionToken completion) => throw new InvalidOperationException("Effect declaration has no Command boundaries.");

        public void Start(LogicalStageKey key, int callSiteId, Environment environment, PipelineStageCompletionToken completion)
        {
            Operation operation = operations[callSiteId];
            EffectImage output;
            if (operation.Definition is ImageEffectDefinition effect)
            {
                if (effect.InputCount != operation.Inputs.Length)
                {
                    throw new InvalidOperationException("An analyzed effect changed its input count.");
                }

                var images = new EffectImage[operation.Inputs.Length];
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

                output = effect.AppendPasses(environment.Context.WithColorSemantic(semantic), environment.Graph, images);
                if (output.Bounds != expected || output.ColorSemantic != effect.GetOutputColorSemantic(semantic))
                {
                    throw new InvalidOperationException("An effect must match its declared output bounds and color semantic.");
                }
            }
            else
            {
                output = environment.Inputs[operation.Source];
            }

            ValidateImage(environment.Graph, output);
            environment.Results[callSiteId] = output;
            completion.TryComplete();
        }
    }
}
