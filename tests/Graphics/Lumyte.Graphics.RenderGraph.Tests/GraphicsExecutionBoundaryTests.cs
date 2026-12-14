using Lumyte.Graphics.Abstractions;
using Lumyte.Graphics.Pipelines;
using Xunit;

namespace Lumyte.Graphics.RenderGraph.Tests;

/// <summary>Checks owned command execution, GPU completion, cancellation and retryable native retirement.</summary>
public sealed class GraphicsExecutionBoundaryTests
{
    /// <summary>The public graphics boundary accepts no caller-owned command buffer or record operation.</summary>
    [Fact]
    public void PublicSurfaceHasOnlyOwnedExecution()
    {
        foreach (Type type in new[] { typeof(CompiledGraphicsPipeline), typeof(CompiledRenderGraph), typeof(GraphicsPipelineSession) })
        {
            Assert.DoesNotContain(type.GetMethods(), method => method.Name is "Record" or "RecordAsync");
            Assert.All(type.GetMethods().Where(method => method.Name == "ExecuteAsync"), method =>
                Assert.DoesNotContain(method.GetParameters(), parameter => parameter.ParameterType == typeof(IGraphicsCommandBuffer)));
        }
    }

    /// <summary>Execution waits for GPU success and releases submission before commands exactly once.</summary>
    /// <returns>The completed execution checks.</returns>
    [Fact]
    public async Task OwnsExecutionInOrderAsync()
    {
        var device = new Device();
        using var graph = new GraphicsPipelineBuilder(device);
        graph.AddPass("work", _ => device.Trace.Add("record")).KeepAlive();
        using CompiledGraphicsPipeline plan = graph.Compile();
        await plan.ExecuteAsync();
        Assert.Equal(new[] { "create-commands", "prepare-allocations", "draw-0", "exports", "finish-commands", "submit", "gpu-wait", "publish", "cleanup" }, plan.ExecutionStages);
        Assert.Equal(new[] { "create", "record", "finish", "submit", "wait", "gpu", "submission.dispose", "commands.dispose" }, device.Trace);
        await Assert.ThrowsAsync<InvalidOperationException>(() => plan.ExecuteAsync().AsTask());
        plan.Dispose();
        Assert.Equal(1, device.CommandsDisposals);
        Assert.Equal(1, device.SubmissionDisposals);
    }

    /// <summary>Missing devices and pre-cancellation fail before command creation or callbacks.</summary>
    /// <returns>The completed admission checks.</returns>
    [Fact]
    public async Task RejectsBeforeMutationAsync()
    {
        using var missing = new GraphicsPipelineBuilder();
        missing.AddPass("unreachable", _ => throw new InvalidOperationException()).KeepAlive();
        using CompiledGraphicsPipeline unbound = missing.Compile();
        await Assert.ThrowsAsync<InvalidOperationException>(() => unbound.ExecuteAsync().AsTask());
        var device = new Device();
        using var graph = new GraphicsPipelineBuilder(device);
        graph.AddPass("work", _ => device.Trace.Add("record")).KeepAlive();
        using CompiledGraphicsPipeline plan = graph.Compile();
        await Assert.ThrowsAnyAsync<OperationCanceledException>(() => plan.ExecuteAsync(new(true)).AsTask());
        Assert.Empty(device.Trace);
        await plan.ExecuteAsync();
    }

    /// <summary>Post-submit cancellation drains without cancellation, keeps the session busy, and publishes completed GPU state.</summary>
    /// <returns>The completed wait checks.</returns>
    [Fact]
    public async Task CancellationDrainsGpuAndKeepsSessionBusyAsync()
    {
        var device = new Device { Delayed = true };
        await using var session = new GraphicsPipelineSession(device, new GraphicsSessionLayoutBuilder().Build(), new());
        using var cancellation = new CancellationTokenSource();
        var definition = new Definition();
        Task execution = session.ExecuteAsync(definition, 0, cancellation.Token).AsTask();
        Assert.False(execution.IsCompleted);
        cancellation.Cancel();
        Assert.False(execution.IsCompleted);
        await Assert.ThrowsAsync<InvalidOperationException>(() => session.ResetAsync().AsTask());
        await Assert.ThrowsAsync<InvalidOperationException>(() => session.DisposeAsync().AsTask());
        await Assert.ThrowsAsync<InvalidOperationException>(() => session.ExecuteAsync(definition, 1).AsTask());
        Assert.Equal(0, device.CommandsDisposals);
        device.Completion.SetResult();
        await Assert.ThrowsAnyAsync<OperationCanceledException>(() => execution);
        Assert.Equal(1, device.CommandsDisposals);
        device.Delayed = false;
        await session.ExecuteAsync(definition, 2);
    }

    /// <summary>Presentation can follow map work on the same queue while the session still owns its GPU resources.</summary>
    /// <returns>The submission ordering and lifetime checks.</returns>
    [Fact]
    public async Task PresentationCanSubmitBeforeMapCompletionAsync()
    {
        var device = new Device { Delayed = true };
        using IGraphicsTexture intermediate = device.CreateTexture(new() { Width = 4, Height = 4, Format = TextureFormat.Rgba8Unorm, Usage = TextureUsage.RenderAttachment | TextureUsage.Sampled });
        await using var session = new GraphicsPipelineSession(device, new GraphicsSessionLayoutBuilder().Build(), new());
        GraphicsPipelineSubmission map = await session.SubmitLabeledAsync(new AllocatingDefinition(intermediate), 0, "map-frame").AsTask().WaitAsync(TimeSpan.FromSeconds(5));
        Commands mapCommands = device.Commands!;
        Assert.Equal(CommandBufferState.Submitted, mapCommands.State);
        Assert.False(map.Completion.IsCompleted);
        await Assert.ThrowsAsync<InvalidOperationException>(() => session.ResetAsync().AsTask());
        await Assert.ThrowsAsync<InvalidOperationException>(() => session.SubmitLabeledAsync(new Definition(), 1, "next-frame").AsTask());

        using IGraphicsCommandBuffer present = device.CreateCommandBuffer(new() { Label = "ui-present" });
        present.Barrier(new TextureBarrierDesc
        {
            Texture = intermediate,
            Range = new(0, 1, 0, 1),
            BeforeState = TextureState.ColorAttachment,
            AfterState = TextureState.Sampled,
            Before = new(PipelineStage.ColorOutput, ResourceAccess.ColorWrite),
            After = new(PipelineStage.FragmentShader, ResourceAccess.ShaderRead),
        });
        present.Finish();
        using IGraphicsSubmission presentation = device.Queue.Submit([present]);
        Assert.Equal(CommandBufferState.Submitted, present.State);
        Assert.Equal(CommandBufferState.Submitted, mapCommands.State);
        Assert.DoesNotContain("gpu", device.Trace);
        Assert.DoesNotContain("buffer", device.Lifetime);
        Assert.Equal(0, device.SubmissionDisposals);
        device.Completion.SetResult();
        await map.Completion.WaitAsync(TimeSpan.FromSeconds(5));
        Assert.Equal(CommandBufferState.Disposed, mapCommands.State);
        Assert.Equal(1, device.SubmissionDisposals);
        Assert.Equal(CommandBufferState.Submitted, present.State);
        await presentation.WaitAsync();
        Assert.Equal(CommandBufferState.Completed, present.State);
    }

    /// <summary>Checks a default receipt cannot be mistaken for a completed submission.</summary>
    [Fact]
    public void EmptySubmissionHasNoCompletion()
        => Assert.Throws<InvalidOperationException>(() => { _ = default(GraphicsPipelineSubmission).Completion; });

    /// <summary>Checks acceptance and completion remain separate for an unlabeled submission.</summary>
    /// <returns>The submission and lifetime checks.</returns>
    [Fact]
    public async Task SubmissionReceiptSurvivesCallerFailureAsync()
    {
        var device = new Device { Delayed = true };
        await using var session = new GraphicsPipelineSession(device, new GraphicsSessionLayoutBuilder().Build(), new());
        var attempt = new GraphicsSubmissionAttempt();
        GraphicsPipelineSubmission receipt = await session.SubmitAsync(new Definition(), 0, attempt: attempt);
        Assert.Equal(GraphicsSubmissionState.Accepted, attempt.State);
        Assert.Same(receipt.Completion, attempt.Submission?.Completion);
        Assert.False(receipt.Completion.IsCompleted);
        device.Completion.SetResult();
        await receipt.Completion.WaitAsync(TimeSpan.FromSeconds(5));
        await Assert.ThrowsAsync<InvalidOperationException>(() => session.SubmitAsync(new Definition(), 0, attempt: attempt).AsTask());
        Assert.Same(receipt.Completion, attempt.Submission?.Completion);
    }

    /// <summary>Checks rejection before a queue call and native work without a receipt are distinguishable.</summary>
    /// <param name="phase">The operation where execution fails.</param>
    /// <param name="expected">The boundary reached by the attempt.</param>
    /// <returns>The queue outcome checks.</returns>
    [Theory]
    [InlineData("record", GraphicsSubmissionState.NotSubmitted)]
    [InlineData("finish", GraphicsSubmissionState.NotSubmitted)]
    [InlineData("submit", GraphicsSubmissionState.Unknown)]
    [InlineData("submit.accepted", GraphicsSubmissionState.Unknown)]
    public async Task SubmissionTracksQueueBoundaryAsync(string phase, GraphicsSubmissionState expected)
    {
        var device = new Device { Failure = phase };
        await using var session = new GraphicsPipelineSession(device, new GraphicsSessionLayoutBuilder().Build(), new());
        var attempt = new GraphicsSubmissionAttempt();
        await Assert.ThrowsAsync<InvalidOperationException>(() => session.SubmitAsync(new Definition(phase == "record"), 0, attempt: attempt).AsTask());
        Assert.Equal(expected, attempt.State);
        Assert.Null(attempt.Submission);
        if (phase == "submit.accepted")
        {
            Assert.Equal(0, device.CommandsDisposals);
            device.Commands!.Complete();
        }
    }

    /// <summary>Failures before queue acceptance reach the caller without waiting for a submission signal.</summary>
    /// <param name="phase">The failing operation.</param>
    /// <returns>The failed submission checks.</returns>
    [Theory]
    [InlineData("record")]
    [InlineData("submit")]
    public async Task FailedSubmissionReportsFailureWithoutGpuWaitAsync(string phase)
    {
        var device = new Device { Failure = phase, Delayed = true };
        await using var session = new GraphicsPipelineSession(device, new GraphicsSessionLayoutBuilder().Build(), new());
        await Assert.ThrowsAsync<InvalidOperationException>(() => session.SubmitLabeledAsync(new Definition(phase == "record"), 0, "map-frame").AsTask().WaitAsync(TimeSpan.FromSeconds(5)));
        Assert.DoesNotContain("wait", device.Trace);
        Assert.Equal(1, device.CommandsDisposals);
    }

    /// <summary>Cancellation after submission reaches the completion task only once the GPU drains.</summary>
    /// <returns>The post-submit cancellation checks.</returns>
    [Fact]
    public async Task SubmittedCancellationDrainsBeforeCompletingAsync()
    {
        var device = new Device { Delayed = true };
        await using var session = new GraphicsPipelineSession(device, new GraphicsSessionLayoutBuilder().Build(), new());
        using var cancellation = new CancellationTokenSource();
        GraphicsPipelineSubmission map = await session.SubmitLabeledAsync(new Definition(), 0, "map-frame", cancellation.Token).AsTask().WaitAsync(TimeSpan.FromSeconds(5));
        cancellation.Cancel();
        Assert.False(map.Completion.IsCompleted);
        Assert.Equal(0, device.CommandsDisposals);
        device.Completion.SetResult();
        await Assert.ThrowsAnyAsync<OperationCanceledException>(() => map.Completion.WaitAsync(TimeSpan.FromSeconds(5)));
        Assert.Equal(1, device.CommandsDisposals);
        Assert.Equal(1, device.SubmissionDisposals);
        await session.ExecuteAsync(new Definition(), 1);
    }

    /// <summary>Known pre-submit failures dispose owned commands and fault the session until reset.</summary>
    /// <param name="phase">The failure boundary.</param>
    /// <returns>The completed failure checks.</returns>
    [Theory]
    [InlineData("record")]
    [InlineData("finish")]
    [InlineData("submit")]
    [InlineData("gpu")]
    public async Task PreCompletionFailuresAreResettableAsync(string phase)
    {
        var device = new Device { Failure = phase };
        await using var session = new GraphicsPipelineSession(device, new GraphicsSessionLayoutBuilder().Build(), new());
        await Assert.ThrowsAsync<InvalidOperationException>(() => session.ExecuteAsync(new Definition(phase == "record"), 0).AsTask());
        Assert.Equal(1, device.CommandsDisposals);
        await Assert.ThrowsAsync<InvalidOperationException>(() => session.ExecuteAsync(new Definition(), 0).AsTask());
        device.Failure = null;
        await session.ResetAsync();
        await session.ExecuteAsync(new Definition(), 0);
    }

    /// <summary>Unknown wait completion retains native handles and blocks synchronous disposal until asynchronous drain succeeds.</summary>
    /// <returns>The completed retry checks.</returns>
    [Fact]
    public async Task UncertainCompletionRetainsHandlesForAsyncRetryAsync()
    {
        var device = new Device { WaitFailures = 1 };
        using var graph = new GraphicsPipelineBuilder(device);
        graph.AddPass("work", _ => { }).KeepAlive();
        CompiledGraphicsPipeline plan = graph.Compile();
        await Assert.ThrowsAsync<InvalidOperationException>(() => plan.ExecuteAsync().AsTask());
        Assert.Equal(0, device.CommandsDisposals);
        Assert.Equal(CommandBufferState.Submitted, device.Commands!.State);
        Assert.Throws<InvalidOperationException>(plan.Dispose);
        await plan.DisposeAsync();
        Assert.Equal(1, device.CommandsDisposals);
        Assert.Equal(1, device.SubmissionDisposals);
    }

    /// <summary>Completed cleanup failures retain the failed owner so the same session can retry retirement.</summary>
    /// <param name="phase">The failing cleanup operation.</param>
    /// <returns>The completed cleanup checks.</returns>
    [Theory]
    [InlineData("submission.dispose")]
    [InlineData("commands.dispose")]
    public async Task CompletedCleanupIsRetryableAsync(string phase)
    {
        var device = new Device { Failure = phase };
        var session = new GraphicsPipelineSession(device, new GraphicsSessionLayoutBuilder().Build(), new());
        await Assert.ThrowsAsync<InvalidOperationException>(() => session.ExecuteAsync(new Definition(), 0).AsTask());
        device.Failure = null;
        await session.DisposeAsync();
        await session.DisposeAsync();
        Assert.Equal(1, device.CommandsDisposals);
        Assert.Equal(1, device.SubmissionDisposals);
    }

    /// <summary>A session keeps submitted resources alive until a reset successfully drains uncertain completion.</summary>
    /// <returns>The completed session retry checks.</returns>
    [Fact]
    public async Task SessionResetDrainsBeforeReleasingAllocationsAsync()
    {
        var device = new Device { WaitFailures = 1 };
        var session = new GraphicsPipelineSession(device, new GraphicsSessionLayoutBuilder().Build(), new());
        await Assert.ThrowsAsync<InvalidOperationException>(() => session.ExecuteAsync(new AllocatingDefinition(), 0).AsTask());
        Assert.Equal(0, device.CommandsDisposals);
        Assert.DoesNotContain("buffer", device.Lifetime);
        await Assert.ThrowsAsync<InvalidOperationException>(() => session.ExecuteAsync(new Definition(), 0).AsTask());
        await session.ResetAsync();
        Assert.Equal(1, device.CommandsDisposals);
        Assert.Contains("buffer", device.Lifetime);
        await session.ExecuteAsync(new Definition(), 0);
        await session.DisposeAsync();
    }

    /// <summary>Cancellation requested by recording never reaches Submit.</summary>
    /// <returns>The completed cancellation checks.</returns>
    [Fact]
    public async Task CancellationBeforeSubmitPreventsGpuWorkAsync()
    {
        var device = new Device();
        using var cancellation = new CancellationTokenSource();
        using var graph = new GraphicsPipelineBuilder(device);
        graph.AddPass("cancel", _ => cancellation.Cancel()).KeepAlive();
        using CompiledGraphicsPipeline plan = graph.Compile();
        await Assert.ThrowsAnyAsync<OperationCanceledException>(() => plan.ExecuteAsync(cancellation.Token).AsTask());
        Assert.DoesNotContain("submit", device.Trace);
        Assert.Equal(1, device.CommandsDisposals);
    }

    /// <summary>A throwing Submit cannot orphan commands already accepted by the queue.</summary>
    /// <returns>The completed uncertain-submit checks.</returns>
    [Fact]
    public async Task ThrowingAcceptedSubmitRetainsCommandsAsync()
    {
        var device = new Device { Failure = "submit.accepted" };
        using var graph = new GraphicsPipelineBuilder(device);
        graph.AddPass("work", _ => { }).KeepAlive();
        CompiledGraphicsPipeline plan = graph.Compile();
        await Assert.ThrowsAsync<InvalidOperationException>(() => plan.ExecuteAsync().AsTask());
        Assert.Equal(0, device.CommandsDisposals);
        Assert.Throws<InvalidOperationException>(plan.Dispose);
        await Assert.ThrowsAsync<InvalidOperationException>(() => plan.DisposeAsync().AsTask());
        device.Commands!.Complete(); // Simulate the backend later observing actual GPU completion.
        await plan.DisposeAsync();
        Assert.Equal(1, device.CommandsDisposals);
    }

    /// <summary>A canceled caller still observes publication of successfully completed GPU history.</summary>
    /// <returns>The completed history checks.</returns>
    [Fact]
    public async Task PostSubmitCancellationPublishesCompletedHistoryAsync()
    {
        var device = new Device { Delayed = true };
        var layout = new GraphicsSessionLayoutBuilder();
        TextureDesc description = new() { Width = 4, Height = 4, Format = TextureFormat.Rgba8Unorm, Usage = TextureUsage.CopyDestination };
        GraphicsHistoryTextureSlot history = layout.HistoryTexture("completed", description);
        await using var session = new GraphicsPipelineSession(device, layout.Build(), new());
        var reads = new List<bool>();
        var descriptor = GraphicsResourceDescriptor.Texture(description);
        IGraphicsTexture Target(GraphicsStateInput<int> frame)
        {
            reads.Add(frame.State.Read(history).HasValue);
            return frame.State.WriteTarget(history).Texture;
        }

        var native = new GraphicsNativeResourceField<GraphicsStateInput<int>, IGraphicsTexture>("history", descriptor, Target, frame => new(frame.State.WriteTarget(history).State, frame.State.WriteTarget(history).Scope));
        var field = new GraphicsResourceField<HistorySample, IGraphicsTexture>("history", descriptor, sample => sample.Image);
        var shape = new GraphicsShape<HistorySample>([field]);
        var root = new GraphicsStageContract<GraphicsStateInput<int>, HistorySample>(new([native]), shape, [new(field, GraphicsResourceSource.Field(native))], [], GraphicsStageEffects.None, inputProjection: projection => new(projection.Resource(native)));
        var write = new GraphicsStageContract<HistorySample, HistorySample>(shape, shape, [new(field, GraphicsResourceSource.Field(field))], [new(field, GraphicsAccessKind.Write, TextureState.CopyDestination, new(PipelineStage.Copy, ResourceAccess.CopyWrite), GraphicsResourceRange.Whole, discard: true)], GraphicsStageEffects.None);
        var author = new GraphicsPipelineTemplateBuilder();
        GraphicsValue<HistorySample> input = author.Input(new GraphicsInputStage<GraphicsStateInput<int>, HistorySample>(root));
        GraphicsValue<HistorySample> output = author.Stage("write", input, new GraphicsRecordingStage<HistorySample, HistorySample>(write, (_, value) => value));
        using GraphicsPipelineTemplate<GraphicsStateInput<int>, HistorySample> template = author.Compile<GraphicsStateInput<int>, HistorySample>(output);
        using var cancellation = new CancellationTokenSource();
        Task execution = session.ExecuteAsync(template, 0, cancellation.Token).AsTask();
        Assert.Equal(new[] { false }, reads);
        cancellation.Cancel();
        Assert.False(execution.IsCompleted);
        device.Completion.SetResult();
        await Assert.ThrowsAnyAsync<OperationCanceledException>(() => execution);
        device.Delayed = false;
        await session.ExecuteAsync(template, 1);
        Assert.Equal(new[] { false, true }, reads);
    }

    /// <summary>Recording success cannot expose GPU outputs after failed submit, uncertain wait or failed GPU completion.</summary>
    /// <param name="phase">The failed GPU boundary.</param>
    /// <returns>The completed output safety checks.</returns>
    [Theory]
    [InlineData("submit")]
    [InlineData("wait")]
    [InlineData("gpu")]
    public async Task FailedGpuExecutionCannotExposeOutputsAsync(string phase)
    {
        var device = new Device { Failure = phase == "wait" ? null : phase, WaitFailures = phase == "wait" ? 1 : 0 };
        using var graph = new GraphicsPipelineBuilder(device);
        GraphicsPipelineBuffer<int> buffer = graph.CreateBuffer<int>(new() { Count = 4, Usage = BufferUsage.CopyDestination });
        graph.AddPass("write", _ => { }).UseBuffer(buffer, new(PipelineStage.Copy, ResourceAccess.CopyWrite));
        graph.MarkOutput(buffer);
        CompiledGraphicsPipeline plan = graph.Compile();
        await Assert.ThrowsAsync<InvalidOperationException>(() => plan.ExecuteAsync().AsTask());
        try
        {
            Assert.Throws<InvalidOperationException>(() => plan.GetBuffer(buffer));
        }
        finally
        {
            device.Failure = null;
            await plan.DisposeAsync();
        }
    }

    /// <summary>Cancellation exactly at Submit cannot suppress the Core wait/publication/cleanup tail.</summary>
    /// <returns>The completed stage sequencing checks.</returns>
    [Fact]
    public async Task CoreTailDrainsAfterSubmitCancellationAsync()
    {
        using var cancellation = new CancellationTokenSource();
        var device = new Device { Delayed = true, OnSubmit = cancellation.Cancel };
        var observer = new RecordObserver();
        using var graph = new GraphicsPipelineBuilder(device, observer: observer);
        graph.AddPass("work", _ => { }).KeepAlive();
        using CompiledGraphicsPipeline plan = graph.Compile();
        Task execution = plan.ExecuteAsync(cancellation.Token).AsTask();
        Assert.False(execution.IsCompleted);
        Assert.Equal("gpu-wait", plan.ExecutionStages[^1]);
        Assert.DoesNotContain("publish", plan.ExecutionStages);
        Assert.Equal(0, device.CommandsDisposals);
        bool recordedBeforeGpu = observer.Recordings == 1;
        device.Completion.SetResult();
        await Assert.ThrowsAnyAsync<OperationCanceledException>(() => execution);
        Assert.True(recordedBeforeGpu);
        Assert.Equal(new[] { "gpu-wait", "publish", "cleanup" }, plan.ExecutionStages.TakeLast(3));
        Assert.Equal(1, device.CommandsDisposals);
        Assert.Equal(1, device.SubmissionDisposals);
    }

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
