using System.Diagnostics;
using System.Text;
using System.Text.Json;
using Lumyte.Graphics.Abstractions;
using Lumyte.Pipelines;

namespace Lumyte.Graphics.Pipelines;

/// <summary>Compiles preparation and ordered drawing into neutral execution boundaries.</summary>
public sealed partial class CompiledGraphicsPipeline
{
    private static PipelineTemplate SequentialTemplate(IEnumerable<string> names, bool owned = false)
    {
        PipelineStageDefinition[] stages = names.Select(name => new PipelineStageDefinition(new LogicalStageKey(name), cleanup: owned && IsRetirementStage(name))).ToArray();
        PipelineDependency[] edges = Enumerable.Range(1, Math.Max(0, stages.Length - 1)).Select(index => new PipelineDependency(index - 1, index, condition: owned && IsRetirementStage(stages[index].Key.Id) ? PipelineCondition.Always : PipelineCondition.Success)).ToArray();
        return new(stages, edges, ExecutionBudget(stages.Length));
    }

    private static bool IsRetirementStage(string name) => name is "gpu-wait" or "publish" or "cleanup";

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
    // Core dispatches both recording and owned native lifecycle actions; no second scheduler is created.
    private sealed class RecordingEnvironment : IDisposable, IPipelineEnvironmentExecutor<RecordingEnvironment>
    {
        private static readonly object _diagnosticLock = new();
        private readonly CompiledGraphicsPipeline _owner;
        private readonly IGraphicsCommandBuffer? _borrowedCommands;
        private readonly GraphicsOwnedExecution? _owned;
        private readonly Action<IGraphicsCommandBuffer>? _completed;
        private readonly Action? _recorded;
        private readonly bool _asynchronous;
        private readonly CancellationToken _token;
        private readonly CompiledPipelinePlan<RecordingEnvironment> _root;
        private readonly GraphicsPreparationStep[] _initializers;
        private readonly GraphicsPipelineTemplateInstance[] _instances;
        private readonly string? _diagnosticPath = Environment.GetEnvironmentVariable("LUMYTE_GRAPH_RECORD_DIAGNOSTICS");
        private readonly List<(string Kind, string Name, double Milliseconds)> _diagnosticSteps = [];
        private int _entered;
        private GraphicsPipelinePreparationContext? _context;

        internal RecordingEnvironment(CompiledGraphicsPipeline owner, IGraphicsCommandBuffer? commands, bool asynchronous, CancellationToken token, GraphicsOwnedExecution? owned = null, Action<IGraphicsCommandBuffer>? completed = null, Action? recorded = null)
        {
            _owner = owner;
            _borrowedCommands = commands;
            _owned = owned;
            _completed = completed;
            _recorded = recorded;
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
            if (owned is not null)
            {
                names = new[] { "create-commands" }.Concat(names).Concat(new[] { "finish-commands", "submit", "gpu-wait", "publish", "cleanup" });
            }

            _root = new(SequentialTemplate(names, owned is not null), budget: ExecutionBudget(checked(_initializers.Length + owner._passes.Count + 8)));
        }

        private IGraphicsCommandBuffer Commands => _owned?.Commands ?? _borrowedCommands!;

        public void EnterBoundary(LogicalStageKey key, int callSiteId, RecordingEnvironment environment, PipelineStageCompletionToken completion)
            => completion.TryFail(new InvalidOperationException("The compiled graphics execution has no opaque preparation boundaries."));

        public void Start(LogicalStageKey key, int callSiteId, RecordingEnvironment environment, PipelineStageCompletionToken completion)
        {
            _owner.ExecutionStages.Add(key.Id);
            if (_owned is not null)
            {
                switch (key.Id)
                {
                    case "create-commands":
                        _token.ThrowIfCancellationRequested();
                        _owned.Create();
                        _owner._commands = Commands;
                        EnterInstances();
                        completion.TryComplete();
                        return;
                    case "finish-commands":
                        _token.ThrowIfCancellationRequested();
                        _owned.Finish();
                        completion.TryComplete();
                        return;
                    case "submit":
                        _token.ThrowIfCancellationRequested();
                        _owned.Submit();
                        completion.TryComplete();
                        return;
                    case "gpu-wait":
                        _ = CompleteGpuWaitAsync(completion);
                        return;
                    case "publish":
                        if (_owned.GpuCompleted)
                        {
                            _completed?.Invoke(Commands);
                        }

                        completion.TryComplete();
                        return;
                    case "cleanup":
                        _owned.Dispose();
                        completion.TryComplete();
                        return;
                }

                _token.ThrowIfCancellationRequested();
                callSiteId--;
            }

            if (key.Id.StartsWith("prepare-", StringComparison.Ordinal))
            {
                if (callSiteId == 0)
                {
                    long diagnosticStarted = _diagnosticPath is null ? 0 : Stopwatch.GetTimestamp();
                    foreach (GraphicsPipelineResource resource in _owner._passes.SelectMany(pass => pass.Uses).Select(use => use.Resource).Distinct())
                    {
                        _owner.EnsureAllocation(resource);
                    }

                    _context = new(_owner, Array.AsReadOnly(_owner._passes.Select(pass => pass.Identity).ToArray()), _owner._passes.ToDictionary(pass => pass.Identity, pass => pass.Uses));
                    TraceStep("allocate", "resources", diagnosticStarted);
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
                    long diagnosticStarted = _diagnosticPath is null ? 0 : Stopwatch.GetTimestamp();
                    _owner.RecordPass(Commands, drawingIndex);
                    TraceStep("record", _owner._passes[drawingIndex].Identity.Name, diagnosticStarted);
                }
                else
                {
                    _owner.RecordBarriers(Commands, _owner._exports);
                    _recorded?.Invoke();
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

            if (_diagnosticPath is not null)
            {
                using var stream = new MemoryStream();
                using (var writer = new Utf8JsonWriter(stream))
                {
                    writer.WriteStartObject();
                    writer.WriteNumber("completedTimestamp", Stopwatch.GetTimestamp());
                    writer.WriteStartArray("steps");
                    foreach ((string Kind, string Name, double Milliseconds) step in _diagnosticSteps)
                    {
                        writer.WriteStartObject();
                        writer.WriteString("kind", step.Kind);
                        writer.WriteString("name", step.Name);
                        writer.WriteNumber("milliseconds", step.Milliseconds);
                        writer.WriteEndObject();
                    }

                    writer.WriteEndArray();
                    writer.WriteEndObject();
                }

                string line = Encoding.UTF8.GetString(stream.ToArray()) + Environment.NewLine;
                lock (_diagnosticLock)
                {
                    File.AppendAllText(_diagnosticPath, line);
                }
            }
        }

        internal ValueTask ExecuteAsync()
        {
            if (_owned is null)
            {
                EnterInstances();
            }

            // Core cancellation must not suppress the irrevocable submitted tail.
            // Explicit pre-submit gates and preparation tokens still observe caller cancellation.
            return _root.ExecuteAsync(this, this, _owned is null ? _token : CancellationToken.None);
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

        private void EnterInstances()
        {
            foreach (GraphicsPipelineTemplateInstance instance in _instances)
            {
                instance.EnterRun(Commands);
                _entered++;
            }
        }

        private async Task CompleteGpuWaitAsync(PipelineStageCompletionToken completion)
        {
            try
            {
                await _owned!.WaitAsync().ConfigureAwait(false);
                completion.TryComplete();
            }
            catch (Exception error)
            {
                completion.TryFail(error);
            }
        }

        private async Task CompletePreparationAsync(GraphicsPreparationStep step, PipelineStageCompletionToken completion)
        {
            Task? work = null;
            long diagnosticStarted = _diagnosticPath is null ? 0 : Stopwatch.GetTimestamp();
            try
            {
                work = step.Run(_context!, _asynchronous, _token).AsTask();
                await work.ConfigureAwait(false);
                TraceStep("prepare", step.Name, diagnosticStarted);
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

        private void TraceStep(string kind, string name, long started)
        {
            if (_diagnosticPath is not null)
            {
                _diagnosticSteps.Add((kind, name, Stopwatch.GetElapsedTime(started).TotalMilliseconds));
            }
        }
    }
}
