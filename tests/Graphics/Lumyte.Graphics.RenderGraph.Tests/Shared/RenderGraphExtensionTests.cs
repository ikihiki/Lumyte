using Lumyte.Graphics.Pipelines;
using Xunit;

namespace Lumyte.Graphics.RenderGraph.Tests;

/// <summary>Verifies typed extension composition and frame ownership without a resource manager.</summary>
public sealed partial class RenderGraphExtensionTests
{
    private sealed record SharedState(int Number);

    private sealed record DrawingState(SharedState Shared);

    private sealed class UnregisteredState;

    private sealed class DisposableState : IDisposable
    {
        internal bool Disposed { get; private set; }

        public void Dispose() => Disposed = true;
    }

    private sealed class ClosingLifetime(GraphicsPipelineBuilder graph) : IGraphicsPipelineLifetime
    {
        internal bool Disposed { get; private set; }

        public void Validate() => graph.Dispose();

        public void Dispose() => Disposed = true;
    }

    private sealed class Lifetime(string name, List<string> releases, bool failOnce = false) : IGraphicsPipelineLifetime
    {
        private bool _failed;

        internal bool Valid { get; set; } = true;

        public void Validate()
        {
            if (!Valid)
            {
                throw new InvalidOperationException("Expired owner.");
            }
        }

        public void Dispose()
        {
            releases.Add(name);
            if (failOnce && !_failed)
            {
                _failed = true;
                throw new InvalidOperationException("Try disposal again.");
            }
        }
    }

    private sealed class FailingObserver(bool failScope) : IGraphicsPipelineObserver
    {
        public bool IsEnabled => true;

        internal GraphicsPipelineBuilder Graph { get; set; } = null!;

        public GraphicsPipelineCaptureOptions? RequestCapture(GraphicsPipelineRun run)
        {
            Assert.False(Graph.IsBuilding);
            Assert.Throws<InvalidOperationException>(() => Graph.Compile());
            Assert.Throws<InvalidOperationException>(() => Graph.AddPass("reentered", _ => { }));
            Assert.Throws<InvalidOperationException>(() => Graph.Dispose());
            return null;
        }

        public IDisposable? Begin(GraphicsPipelineRun run, string operation) => failScope ? new FailingScope() : null;

        public void Compiled(GraphicsPipelineRun run, GraphicsPipelineStatistics statistics, GraphicsPipelineSnapshot? snapshot, double durationMilliseconds)
        {
            if (!failScope)
            {
                throw new InvalidOperationException("Observer failed.");
            }
        }

        public void Recorded(GraphicsPipelineRun run, double durationMilliseconds)
        {
        }

        public void Failed(GraphicsPipelineRun run, string operation, Exception exception)
        {
        }

        private sealed class FailingScope : IDisposable
        {
            public void Dispose() => throw new InvalidOperationException("Diagnostic scope failed.");
        }
    }
}
