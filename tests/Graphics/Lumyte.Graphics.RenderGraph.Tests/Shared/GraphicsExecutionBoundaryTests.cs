using Lumyte.Graphics.Abstractions;
using Lumyte.Graphics.Pipelines;
using Xunit;

namespace Lumyte.Graphics.RenderGraph.Tests;

/// <summary>Checks owned command execution, GPU completion, cancellation and retryable native retirement.</summary>
public sealed partial class GraphicsExecutionBoundaryTests
{
    private sealed class RecordObserver : IGraphicsPipelineObserver
    {
        public bool IsEnabled => true;

        internal int Recordings { get; private set; }

        public GraphicsPipelineCaptureOptions? RequestCapture(GraphicsPipelineRun run) => null;

        public IDisposable? Begin(GraphicsPipelineRun run, string operation) => null;

        public void Compiled(GraphicsPipelineRun run, GraphicsPipelineStatistics statistics, GraphicsPipelineSnapshot? snapshot, double durationMilliseconds)
        {
        }

        public void Recorded(GraphicsPipelineRun run, double durationMilliseconds) => Recordings++;

        public void Failed(GraphicsPipelineRun run, string operation, Exception exception)
        {
        }
    }

    private sealed record HistorySample(GraphicsResourceValue<IGraphicsTexture> Image);

    private sealed class AllocatingDefinition(IGraphicsTexture? intermediate = null) : IGraphicsPipelineDefinition<int>
    {
        public void AppendTo(GraphicsPipelineBuilder builder, int input, CancellationToken cancellationToken = default)
        {
            GraphicsPipelineBuffer<int> buffer = builder.CreateBuffer<int>(new() { Count = 4, Usage = BufferUsage.CopyDestination });
            builder.AddPass("write", _ => { }).UseBuffer(buffer, new(PipelineStage.Copy, ResourceAccess.CopyWrite)).KeepAlive();
            if (intermediate is not null)
            {
                GraphicsPipelineTexture target = builder.ImportTexture(intermediate, TextureState.ColorAttachment, default);
                builder.AddPass("map", _ => { }).UseTexture(target, TextureState.ColorAttachment, new(PipelineStage.ColorOutput, ResourceAccess.ColorWrite)).KeepAlive();
            }
        }
    }

    private sealed class Definition(bool fail = false) : IGraphicsPipelineDefinition<int>
    {
        public void AppendTo(GraphicsPipelineBuilder builder, int input, CancellationToken cancellationToken = default)
            => builder.AddPass("work", _ =>
            {
                if (fail)
                {
                    throw new InvalidOperationException("record");
                }
            }).KeepAlive();
    }

    private sealed class Device : TestDevice
    {
        private IGraphicsQueue? _queue;

        public override IGraphicsQueue Queue => _queue ??= new Queue(this);

        internal List<string> Trace { get; } = [];

        internal TaskCompletionSource Completion { get; } = new(TaskCreationOptions.RunContinuationsAsynchronously);

        internal Action? OnSubmit { get; set; }

        internal bool Delayed { get; set; }

        internal string? Failure { get; set; }

        internal int WaitFailures { get; set; }

        internal int CommandsDisposals { get; set; }

        internal int SubmissionDisposals { get; set; }

        internal Commands? Commands { get; private set; }

        public override IGraphicsCommandBuffer CreateCommandBuffer(CommandBufferDesc desc)
        {
            Trace.Add("create");
            return Commands = new(this);
        }
    }

    private sealed class Commands(Device owner) : RecordingCommands
    {
        public override void Finish()
        {
            owner.Trace.Add("finish");
            if (owner.Failure == "finish")
            {
                throw new InvalidOperationException("finish");
            }

            base.Finish();
        }

        public override void Dispose()
        {
            if (State == CommandBufferState.Disposed)
            {
                return;
            }

            if (owner.Failure == "commands.dispose")
            {
                throw new InvalidOperationException("commands.dispose");
            }

            owner.Trace.Add("commands.dispose");
            owner.CommandsDisposals++;
            base.Dispose();
        }
    }

    private sealed class Queue(Device owner) : IGraphicsQueue
    {
        public IGraphicsSubmission Submit(IReadOnlyList<IGraphicsCommandBuffer> commandBuffers)
        {
            owner.Trace.Add("submit");
            if (owner.Failure == "submit")
            {
                throw new InvalidOperationException("submit");
            }

            Commands commands = Assert.IsType<Commands>(Assert.Single(commandBuffers));
            commands.Submit();
            owner.OnSubmit?.Invoke();
            if (owner.Failure == "submit.accepted")
            {
                throw new InvalidOperationException("submit.accepted");
            }

            return new Submission(owner, commands);
        }

        public IGraphicsSubmission Submit(QueueSubmitDesc desc) => Submit(desc.CommandBuffers);
    }

    private sealed class Submission(Device owner, Commands commands) : IGraphicsSubmission
    {
        public SubmissionStatus Status { get; private set; } = SubmissionStatus.Pending;

        public async ValueTask WaitAsync(CancellationToken cancellationToken = default)
        {
            Assert.False(cancellationToken.CanBeCanceled);
            owner.Trace.Add("wait");
            if (owner.Failure == "gpu")
            {
                Status = SubmissionStatus.Failed;
                commands.Fault();
                throw new InvalidOperationException("gpu");
            }

            if (owner.WaitFailures-- > 0)
            {
                throw new InvalidOperationException("wait");
            }

            if (owner.Delayed)
            {
                await owner.Completion.Task;
            }

            owner.Trace.Add("gpu");
            commands.Complete();
            Status = SubmissionStatus.Completed;
        }

        public void Dispose()
        {
            if (Status == SubmissionStatus.Disposed)
            {
                return;
            }

            if (owner.Failure == "submission.dispose")
            {
                throw new InvalidOperationException("submission.dispose");
            }

            owner.Trace.Add("submission.dispose");
            owner.SubmissionDisposals++;
            Status = SubmissionStatus.Disposed;
        }
    }
}
