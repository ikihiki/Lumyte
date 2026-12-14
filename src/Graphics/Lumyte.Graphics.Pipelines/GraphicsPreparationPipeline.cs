using Lumyte.Pipelines;

namespace Lumyte.Graphics.Pipelines;

/// <summary>Immutable typed component metadata executed inside one graphics preparation boundary.</summary>
/// <typeparam name="TInput">The fresh input type.</typeparam>
/// <typeparam name="TOutput">The exported component result type.</typeparam>
internal sealed class GraphicsPreparationPipeline<TInput, TOutput>
{
    private readonly GraphicsPreparationNode[] _nodes;
    private readonly int _output;
    private readonly PipelineTemplate _template;
    private readonly int[] _boundaries;

    internal GraphicsPreparationPipeline(GraphicsPreparationNode[] nodes, int output)
    {
        _nodes = nodes;
        _output = output;
        _template = new(nodes.Select(node => new PipelineStageDefinition(new LogicalStageKey(node.Name))).ToArray(), Enumerable.Range(1, Math.Max(0, nodes.Length - 1)).Select(index => new PipelineDependency(index - 1, index)).ToArray());
        _boundaries = nodes.Select((node, index) => (node, index)).Where(item => item.node.IsBoundary).Select(item => item.index).ToArray();
    }

    /// <summary>Gets the number of component stages, excluding nested child definitions.</summary>
    public int StageCount => _nodes.Length;

    internal bool IsAsynchronous => _nodes.Any(node => node.IsAsynchronous);

    internal ValueTask<TOutput> ExecuteAsync(GraphicsTemplatePreparationContext context, TInput input, CancellationToken token)
    {
        var plan = new CompiledPipelinePlan<Environment>(_template, _boundaries);
        var environment = new Environment(_nodes, context, input, token);
        return GraphicsPreparationOperation.Map(plan.ExecuteAsync(environment, environment, token), () => (TOutput)environment.Values[_output]!, plan.Dispose);
    }

    private sealed class Environment(GraphicsPreparationNode[] nodes, GraphicsTemplatePreparationContext context, TInput input, CancellationToken token) : IPipelineEnvironmentExecutor<Environment>
    {
        internal object?[] Values { get; } = CreateValues(nodes.Length, input);

        public void Start(LogicalStageKey key, int callSiteId, Environment environment, PipelineStageCompletionToken completion)
            => _ = ExecuteStageAsync(callSiteId, completion);

        public void EnterBoundary(LogicalStageKey key, int callSiteId, Environment environment, PipelineStageCompletionToken completion)
            => _ = ExecuteStageAsync(callSiteId, completion);

        private static object?[] CreateValues(int count, TInput value)
        {
            object?[] values = new object?[count + 1];
            values[0] = value;
            return values;
        }

        private async Task ExecuteStageAsync(int index, PipelineStageCompletionToken completion)
        {
            Task<object?>? work = null;
            try
            {
                work = nodes[index].ExecuteAsync(context, Values[nodes[index].Input], token).AsTask();
                Values[index + 1] = await work.ConfigureAwait(false);
                completion.TryComplete();
            }
            catch (OperationCanceledException) when (work?.IsCanceled == true)
            {
                completion.TryCancel();
            }
            catch (Exception error)
            {
                completion.TryFail(error);
            }
        }
    }
}
