namespace Lumyte.Graphics.Drawing2D.Tests;

/// <summary>Checks failure owners remain reachable before any prepared batch is published.</summary>
public sealed partial class DrawingResourceCleanupTests
{
    private sealed class ThrowOnce(Action onRetry) : IDisposable
    {
        internal int Attempts { get; private set; }

        public void Dispose()
        {
            Attempts++;
            if (Attempts == 1)
            {
                throw new InvalidOperationException("Injected root disposal failure.");
            }

            onRetry();
        }
    }
}
