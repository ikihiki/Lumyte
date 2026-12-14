using Lumyte.Graphics.Pipelines;

namespace Lumyte.Graphics.RenderGraph.Tests;

/// <summary>Verifies external ownership without referencing a resource manager.</summary>
public sealed partial class RenderGraphLifetimeTests
{
    private sealed class Lifetime : IGraphicsPipelineLifetime
    {
        internal bool Valid { get; set; } = true;

        internal bool Disposed { get; private set; }

        public void Validate()
        {
            if (!Valid)
            {
                throw new InvalidOperationException("Expired ownership.");
            }
        }

        public void Dispose() => Disposed = true;
    }
}
