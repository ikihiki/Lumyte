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
                var boundary = new BoundaryCompletion(target, key, callSiteId, environment, completion);
                try
                {
                    target.EnterBoundary(key, callSiteId, environment, new PipelineStageCompletionToken(boundary, callSiteId));
                }
                catch (Exception error)
                {
                    boundary.End(callSiteId, error, false, false);
                    throw;
                }
            }
            else
            {
                target.Start(key, callSiteId, environment, completion);
            }
        }
    }

    private sealed class BoundaryCompletion(IPipelineEnvironmentExecutor<TEnvironment> target, LogicalStageKey key, int id, TEnvironment environment, PipelineStageCompletionToken outer) : IPipelineCompletionSink
    {
        private IPipelineEnvironmentExecutor<TEnvironment>? _target = target;
        private TEnvironment? _environment = environment;
        private PipelineStageCompletionToken _outer = outer;
        private int _observed;

        public bool End(int stage, Exception? error, bool canceled, bool port)
        {
            if (Interlocked.Exchange(ref _observed, 1) != 0)
            {
                return false;
            }

            IPipelineEnvironmentExecutor<TEnvironment> receiver = Interlocked.Exchange(ref _target, null)!;
            TEnvironment incoming = _environment!;
            _environment = default;
            PipelineStageCompletionToken completion = _outer;
            _outer = default;
            try
            {
                receiver.ExitBoundary(key, id, incoming, new PipelineBoundaryOutcome(error, canceled, port));
            }
            catch (Exception hookError)
            {
                error ??= hookError;
            }

            return error is not null ? completion.TryFail(error) : canceled ? completion.TryCancel() : completion.TryComplete(port);
        }
    }
}
