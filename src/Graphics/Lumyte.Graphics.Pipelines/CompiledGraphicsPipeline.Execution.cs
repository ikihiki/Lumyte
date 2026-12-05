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
        private readonly GraphicsPreparationStep[] _initializers;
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
            var live = owner._passes.Select(pass => pass.Identity).ToHashSet();
            _initializers = preparations.OfType<IGraphicsPipelinePhasedPreparation>().SelectMany(preparation => PreparationSteps(preparation, false, live))
                .Concat(preparations.Where(preparation => preparation is not IGraphicsPipelinePhasedPreparation).Select(preparation => PreparationStep(preparation, false)))
                .Concat(preparations.OfType<IGraphicsPipelinePhasedPreparation>().SelectMany(preparation => PreparationSteps(preparation, true, live))).ToArray();
            IEnumerable<string> names = new[] { "prepare-allocations" }
                .Concat(_initializers.Select((step, index) => $"prepare-{index}-{step.Name}"))
                .Concat(Enumerable.Range(0, owner._passes.Count).Select(index => $"draw-{index}"))
                .Append("exports");
            _root = new(SequentialTemplate(names), budget: ExecutionBudget(checked(_initializers.Length + owner._passes.Count + 2)));
        }

        public void EnterBoundary(LogicalStageKey key, int callSiteId, RecordingEnvironment environment, PipelineStageCompletionToken completion)
            => completion.TryFail(new InvalidOperationException("The compiled graphics execution has no opaque preparation boundaries."));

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
                int drawingIndex = callSiteId - _initializers.Length - 1;
                if (drawingIndex == 0)
                {
                    _context?.Close();
                    _context = null;
                }

                if (drawingIndex < _owner._passes.Count)
                {
                    _owner.RecordPass(_commands, drawingIndex);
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

        private static IEnumerable<GraphicsPreparationStep> PreparationSteps(IGraphicsPipelinePhasedPreparation preparation, bool references, IReadOnlySet<GraphicsPipelinePass> live)
            => preparation is GraphicsPipelineTemplateInstance instance ? instance.Steps(references, live) : [PreparationStep(preparation, references)];

        private static GraphicsPreparationStep PreparationStep(IGraphicsPipelinePreparation preparation, bool references)
            => new(preparation.GetType().Name, (context, asynchronous, token) =>
            {
                if (preparation is IGraphicsPipelinePhasedPreparation phased)
                {
                    return references ? phased.PrepareReferencesAsync(context, token) : phased.PrepareAsync(context, token);
                }

                if (asynchronous && preparation is IGraphicsPipelineAsyncPreparation asyncPreparation)
                {
                    return asyncPreparation.PrepareAsync(context, token);
                }

                preparation.Prepare(context);
                return ValueTask.CompletedTask;
            });

        private async Task CompletePreparationAsync(GraphicsPreparationStep step, PipelineStageCompletionToken completion)
        {
            Task? work = null;
            try
            {
                work = step.Run(_context!, _asynchronous, _token).AsTask();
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
    }
}
