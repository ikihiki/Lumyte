using Lumyte.Graphics.Abstractions;

namespace Lumyte.Graphics.Drawing2D.Tests;

/// <summary>Checks failed batch returns can be retried without returning successful pools twice.</summary>
public sealed partial class PreparedDrawCleanupTests
{
    private sealed class Batch(bool fail) : IPreparedCommandBatch2D
    {
        internal int Disposals { get; private set; }

        public void DeclareResources(IDrawingResourceDeclarations2D resources) => throw new NotSupportedException();

        public void Record(IGraphicsCommandBuffer commands, IGraphicsTextureView target) => throw new NotSupportedException();

        public void Dispose()
        {
            Disposals++;
            if (fail && Disposals == 1)
            {
                throw new InvalidOperationException("Retry cleanup.");
            }
        }
    }
}
