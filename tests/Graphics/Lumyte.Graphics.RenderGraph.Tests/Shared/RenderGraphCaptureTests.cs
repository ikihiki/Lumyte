using Lumyte.Graphics.Pipelines;

namespace Lumyte.Graphics.RenderGraph.Tests;

/// <summary>Checks optional capture does not change execution or retain mutable builder descriptions.</summary>
public sealed partial class RenderGraphCaptureTests
{
    private sealed class DisabledObserver : IGraphicsPipelineObserver
    {
        public bool IsEnabled => false;

        public GraphicsPipelineCaptureOptions? RequestCapture(GraphicsPipelineRun run) => throw new InvalidOperationException();

        public IDisposable? Begin(GraphicsPipelineRun run, string operation) => throw new InvalidOperationException();

        public void Compiled(GraphicsPipelineRun run, GraphicsPipelineStatistics statistics, GraphicsPipelineSnapshot? snapshot, double durationMilliseconds) => throw new InvalidOperationException();

        public void Recorded(GraphicsPipelineRun run, double durationMilliseconds) => throw new InvalidOperationException();

        public void Failed(GraphicsPipelineRun run, string operation, Exception exception) => throw new InvalidOperationException();
    }
}
