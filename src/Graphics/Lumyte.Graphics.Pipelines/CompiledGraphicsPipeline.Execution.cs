using Lumyte.Graphics.Abstractions;
using Lumyte.Pipelines;

namespace Lumyte.Graphics.Pipelines;

/// <summary>Compiles preparation and ordered drawing into neutral execution boundaries.</summary>
public sealed partial class CompiledGraphicsPipeline
{
    private static PipelineTemplate SequentialTemplate(IEnumerable<string> names)
    {
        PipelineStageDefinition[] stages = names.Select(name => new PipelineStageDefinition(new LogicalStageKey(name))).ToArray();
        PipelineDependency[] edges = Enumerable.Range(1, Math.Max(0, stages.Length - 1)).Select(index => new PipelineDependency(index - 1, index)).ToArray();
        return new(stages, edges, ExecutionBudget(stages.Length));
    }

    private static PipelineBudget ExecutionBudget(int stages) => new() { MaxStages = Math.Max(1, stages), MaxEdges = Math.Max(1, stages - 1), MaxControls = Math.Max(1, stages) };

    private void RecordPass(IGraphicsCommandBuffer commands, int index)
    {
        CompiledPass pass = _passes[index];
        RecordBarriers(commands, pass.Barriers);
        var context = new GraphicsPipelineContext(commands, pass.Uses, this, pass.Identity);
        using GraphicsPipelineProfiling.ProfileScope? profile = GraphicsPipelineProfiling.Log.BeginChild(8, index);
        Exception? callbackError = null;
        try
        {
            pass.Callback(context);
            if (commands.State != CommandBufferState.Recording)
            {
                throw new InvalidOperationException("A graph callback must leave the command buffer recording.");
            }

            GraphicsPipelineProfiling.Count(8);
            profile?.Complete();
        }
        catch (Exception error)
        {
            callbackError = error;
            profile?.Fail(error);
            throw;
        }
        finally
        {
            context.Close(callbackError);
        }
    }

    // The neutral engine owns dispatch/drain state. This environment owns only fresh run data;
    // it neither creates a scheduler nor submits/finishes the caller's command buffer.
    private sealed class RecordingEnvironment : IDisposable, IPipelineEnvironmentExecutor<RecordingEnvironment>
    {
        private readonly CompiledGraphicsPipeline _owner;
        private readonly IGraphicsCommandBuffer _commands;
        private readonly bool _asynchronous;
        private readonly CancellationToken _token;
        private readonly CompiledPipelinePlan<RecordingEnvironment> _root;
        private readonly CompiledPipelinePlan<RecordingEnvironment> _preparation;
        private readonly CompiledPipelinePlan<RecordingEnvironment> _drawing;
        private readonly (IGraphicsPipelinePreparation Owner, bool References)[] _initializers;
        private readonly GraphicsPipelineTemplateInstance[] _instances;
        private int _entered;
        private GraphicsPipelinePreparationContext? _context;

        internal RecordingEnvironment(CompiledGraphicsPipeline owner, IGraphicsCommandBuffer commands, bool asynchronous, CancellationToken token)
        {
            _owner = owner;
            _commands = commands;
            _asynchronous = asynchronous;
            _token = token;
            IGraphicsPipelinePreparation[] preparations = Preparations(owner._lifetimes ?? []).ToArray();
            _instances = preparations.OfType<GraphicsPipelineTemplateInstance>().ToArray();
            _initializers = preparations.OfType<IGraphicsPipelinePhasedPreparation>().Select(preparation => ((IGraphicsPipelinePreparation)preparation, false))
                .Concat(preparations.Where(preparation => preparation is not IGraphicsPipelinePhasedPreparation).Select(preparation => (preparation, false)))
                .Concat(preparations.OfType<IGraphicsPipelinePhasedPreparation>().Select(preparation => ((IGraphicsPipelinePreparation)preparation, true))).ToArray();
            _root = new(SequentialTemplate(["preparation", "drawing"]), [0, 1], ExecutionBudget(2));
            _preparation = new(SequentialTemplate(Enumerable.Range(0, _initializers.Length + 1).Select(index => $"prepare-{index}")), budget: ExecutionBudget(_initializers.Length + 1));
            _drawing = new(SequentialTemplate(Enumerable.Range(0, owner._passes.Count).Select(index => $"draw-{index}").Append("exports")), budget: ExecutionBudget(owner._passes.Count + 1));
        }

        public void EnterBoundary(LogicalStageKey key, int callSiteId, RecordingEnvironment environment, PipelineStageCompletionToken completion)
            => _ = CompleteBoundaryAsync(callSiteId == 0 ? _preparation : _drawing, completion);

        public void ExitBoundary(LogicalStageKey key, int callSiteId, RecordingEnvironment environment, PipelineBoundaryOutcome outcome)
        {
            if (callSiteId == 0)
            {
                _context?.Close();
                _context = null;
            }
        }

        public void Start(LogicalStageKey key, int callSiteId, RecordingEnvironment environment, PipelineStageCompletionToken completion)
        {
            if (key.Id.StartsWith("prepare-", StringComparison.Ordinal))
            {
                if (callSiteId == 0)
                {
                    foreach (GraphicsPipelineResource resource in _owner._passes.SelectMany(pass => pass.Uses).Select(use => use.Resource).Distinct())
                    {
                        _owner.EnsureAllocation(resource);
                    }

                    _context = new(_owner, Array.AsReadOnly(_owner._passes.Select(pass => pass.Identity).ToArray()), _owner._passes.ToDictionary(pass => pass.Identity, pass => pass.Uses));
                    completion.TryComplete();
                }
                else
                {
                    _ = CompletePreparationAsync(_initializers[callSiteId - 1], completion);
                }
            }
            else
            {
                if (callSiteId < _owner._passes.Count)
                {
                    _owner.RecordPass(_commands, callSiteId);
                }
                else
                {
                    _owner.RecordBarriers(_commands, _owner._exports);
                }

                completion.TryComplete();
            }
        }

        public void Dispose()
        {
            _root.Dispose();
            _preparation.Dispose();
            _drawing.Dispose();
            _context?.Close();
            while (_entered != 0)
            {
                _instances[--_entered].ExitRun();
            }
        }

        internal ValueTask ExecuteAsync()
        {
            foreach (GraphicsPipelineTemplateInstance instance in _instances)
            {
                instance.EnterRun(_commands);
                _entered++;
            }

            return _root.ExecuteAsync(this, this, _token);
        }

        private static IEnumerable<IGraphicsPipelinePreparation> Preparations(IEnumerable<IGraphicsPipelineLifetime> lifetimes)
        {
            foreach (IGraphicsPipelineLifetime lifetime in lifetimes)
            {
                if (lifetime is IGraphicsPipelinePreparationGroup group)
                {
                    foreach (IGraphicsPipelinePreparation preparation in Preparations(group.Members))
                    {
                        yield return preparation;
                    }
                }
                else if (lifetime is IGraphicsPipelinePreparation preparation)
                {
                    yield return preparation;
                }
            }
        }

        private async Task CompleteBoundaryAsync(CompiledPipelinePlan<RecordingEnvironment> child, PipelineStageCompletionToken completion)
        {
            Task? work = null;
            try
            {
                work = child.ExecuteAsync(this, this, _token).AsTask();
                await work.ConfigureAwait(false);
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

        private async Task CompletePreparationAsync((IGraphicsPipelinePreparation Owner, bool References) step, PipelineStageCompletionToken completion)
        {
            Task? work = null;
            try
            {
                IGraphicsPipelinePreparation initializer = step.Owner;
                if (initializer is IGraphicsPipelinePhasedPreparation phased)
                {
                    work = (step.References ? phased.PrepareReferencesAsync(_context!, _token) : phased.PrepareAsync(_context!, _token)).AsTask();
                    await work.ConfigureAwait(false);
                }
                else if (_asynchronous && initializer is IGraphicsPipelineAsyncPreparation asynchronous)
                {
                    work = asynchronous.PrepareAsync(_context!, _token).AsTask();
                    await work.ConfigureAwait(false);
                }
                else
                {
                    initializer.Prepare(_context!);
                }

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
