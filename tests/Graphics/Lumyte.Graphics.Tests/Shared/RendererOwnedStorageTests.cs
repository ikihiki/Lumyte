namespace Lumyte.Graphics.Tests;

/// <summary>Proves direct typed allocation capacity and absence of renderer signature/cache machinery.</summary>
public sealed partial class RendererOwnedStorageTests
{
    private sealed class FailingRelease : IDisposable
    {
        internal int Attempts { get; private set; }

        public void Dispose()
        {
            if (++Attempts == 1)
            {
                throw new InvalidOperationException("injected native release failure");
            }
        }
    }
}
