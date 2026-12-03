namespace Lumyte.Pipelines;

/// <summary>A one-shot plan with a typed environment and explicit boundary dispatch metadata.</summary>
/// <remarks>Shares the non-generic plan's dependency engine, cancellation and drain semantics; contains no application work.</remarks>
/// <typeparam name="TEnvironment">The execution environment passed to ordinary stages and boundary entry.</typeparam>
public sealed class CompiledPipelinePlan<TEnvironment> : IDisposable
{
    private readonly CompiledPipelinePlan _plan;
    private readonly bool[] _boundaries;

    /// <summary>Initializes a new instance of the <see cref="CompiledPipelinePlan{TEnvironment}"/> class.</summary>
    /// <param name="template">Immutable dispatch graph.</param>
    /// <param name="boundaryStages">Unique dispatch indices which enter a boundary instead of starting a stage.</param>
    /// <param name="budget">Finite graph capacities.</param>
    public CompiledPipelinePlan(PipelineTemplate template, ReadOnlySpan<int> boundaryStages = default, PipelineBudget? budget = null)
    {
        ArgumentNullException.ThrowIfNull(template);
        _plan = new CompiledPipelinePlan(template, budget);
        _boundaries = new bool[_plan.StageCount];
        foreach (int stage in boundaryStages)
        {
            if ((uint)stage >= (uint)_boundaries.Length || _boundaries[stage])
            {
                throw new ArgumentException("Boundary indices must be unique and inside the dispatch graph.", nameof(boundaryStages));
            }

            _boundaries[stage] = true;
        }
    }

    /// <summary>Gets the number of dispatch stages.</summary>
    public int StageCount => _plan.StageCount;

    /// <summary>Claims execution with a typed incoming environment.</summary>
    /// <param name="executor">Borrowed stage and boundary implementation.</param>
    /// <param name="environment">Incoming environment retained until execution drains.</param>
    /// <param name="cancellationToken">Suppresses unstarted work; started boundaries still drain.</param>
    /// <returns>Completion after all started work has drained.</returns>
    public ValueTask ExecuteAsync(IPipelineEnvironmentExecutor<TEnvironment> executor, TEnvironment environment, CancellationToken cancellationToken = default)
    {
        ArgumentNullException.ThrowIfNull(executor);
        return _plan.ExecuteAsync(new Executor(executor, _boundaries), environment, cancellationToken);
    }

    /// <inheritdoc/>
    public void Dispose() => _plan.Dispose();

    private sealed class Executor(IPipelineEnvironmentExecutor<TEnvironment> target, bool[] boundaries) : IPipelineStageExecutor<TEnvironment>
    {
        public void Start(LogicalStageKey key, int callSiteId, TEnvironment environment, PipelineStageCompletionToken completion)
        {
            if (boundaries[callSiteId])
            {
                target.EnterBoundary(key, callSiteId, environment, completion);
            }
            else
            {
                target.Start(key, callSiteId, environment, completion);
            }
        }
    }
}
