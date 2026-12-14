using System.Diagnostics;
using Lumyte.Graphics.Pipelines;

namespace Lumyte.Graphics.RenderGraph.Tests;

/// <summary>Checks graph profiling follows suspended execution rather than physical threads.</summary>
public sealed partial class RenderGraphProfilingTests
{
    private sealed class SuspendedProfileRun(int outcome)
    {
        private readonly TaskCompletionSource _gate = new();
        private readonly ProfileObservation _observation = new();
        private Thread? _origin;
        private Thread? _release;

        internal TaskCompletionSource Entered { get; } = new(TaskCreationOptions.RunContinuationsAsynchronously);

        internal TaskCompletionSource<ProfileObservation> Finished { get; } = new(TaskCreationOptions.RunContinuationsAsynchronously);

        internal void Start()
        {
            _origin = new Thread(Run);
            _origin.Start();
        }

        internal void Release()
        {
            _release = new Thread(() =>
            {
                _gate.SetResult();
                using GraphicsPipelineProfiling.ProfileScope? probe = GraphicsPipelineProfiling.Log.BeginChild(7);
                _observation.ReleaseThreadAfterCompletion = probe;
            });
            _release.Start();
        }

        internal void Join()
        {
            _origin!.Join();
            _release!.Join();
        }

        private void Run()
        {
            try
            {
                _observation.OriginThread = Environment.CurrentManagedThreadId;
                using var frame = new Activity("async-profile-frame");
                frame.SetCustomProperty("Lumyte.Profiling.RunId", _observation.ProfileId);
                frame.SetCustomProperty("Lumyte.Profiling.FrameId", _observation.FrameId);
                frame.Start();
                using var cancellation = new CancellationTokenSource();
                GraphicsPipelineProfiling.ProfileScope outer = GraphicsPipelineProfiling.Log.Begin(7, default, _observation.ProfileId, _observation.FrameId)!;
                _observation.Outer = outer;
                try
                {
                    var author = new GraphicsPipelineTemplateBuilder();
                    author.AddPassAsync<RetryLifetime>(
                        "suspend",
                        async (_, token) =>
                    {
                        using GraphicsPipelineProfiling.ProfileScope? child = GraphicsPipelineProfiling.Log.BeginChild(7);
                        await _gate.Task.ConfigureAwait(false);
                        _observation.PreparationThread = Environment.CurrentManagedThreadId;
                        GraphicsPipelineProfiling.Count(12, 3);
                        if (outcome == 1)
                        {
                            throw new InvalidOperationException("expected profiling fault");
                        }

                        if (outcome == 2)
                        {
                            cancellation.Cancel();
                            token.ThrowIfCancellationRequested();
                        }

                        child?.Complete();
                        return new RetryLifetime();
                    },
                        (_, _) => { }).KeepAlive();
                    using GraphicsPipelineTemplate template = author.Compile();
                    using var graph = new GraphicsPipelineBuilder();
                    graph.Invoke(template);
                    using CompiledGraphicsPipeline plan = graph.Compile();
                    _observation.RunId = plan.Run.RunId;
                    using var commands = new RecordingCommands();
                    Task work = plan.RecordAsync(commands, cancellation.Token).AsTask();
                    using (GraphicsPipelineProfiling.ProfileScope? probe = GraphicsPipelineProfiling.Log.BeginChild(7))
                    {
                        _observation.OriginParentWhileSuspended = probe?.Parent;
                    }

                    Entered.TrySetResult();
                    try
                    {
                        work.GetAwaiter().GetResult();
                    }
                    catch (Exception error)
                    {
                        _observation.Error = error;
                    }

                    _observation.Canceled = work.IsCanceled;
                    using (GraphicsPipelineProfiling.ProfileScope? probe = GraphicsPipelineProfiling.Log.BeginChild(7))
                    {
                        _observation.OriginParentAfterCompletion = probe?.Parent;
                    }

                    commands.Dispose();
                }
                finally
                {
                    outer.Dispose();
                }

                using GraphicsPipelineProfiling.ProfileScope? final = GraphicsPipelineProfiling.Log.BeginChild(7);
                _observation.OriginAfterOuterDispose = final;
            }
            catch (Exception error)
            {
                _observation.InfrastructureError = error;
                Entered.TrySetException(error);
            }
            finally
            {
                Finished.TrySetResult(_observation);
            }
        }
    }

    private sealed class ProfileObservation
    {
        internal Guid ProfileId { get; } = Guid.NewGuid();

        internal long FrameId { get; } = 841;

        internal Guid RunId { get; set; }

        internal int OriginThread { get; set; }

        internal int PreparationThread { get; set; }

        internal GraphicsPipelineProfiling.ProfileScope? Outer { get; set; }

        internal GraphicsPipelineProfiling.ProfileScope? OriginParentWhileSuspended { get; set; }

        internal GraphicsPipelineProfiling.ProfileScope? OriginParentAfterCompletion { get; set; }

        internal GraphicsPipelineProfiling.ProfileScope? OriginAfterOuterDispose { get; set; }

        internal GraphicsPipelineProfiling.ProfileScope? ReleaseThreadAfterCompletion { get; set; }

        internal Exception? Error { get; set; }

        internal Exception? InfrastructureError { get; set; }

        internal bool Canceled { get; set; }
    }
}
