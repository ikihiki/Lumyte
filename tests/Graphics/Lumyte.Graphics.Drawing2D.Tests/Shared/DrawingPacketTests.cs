namespace Lumyte.Graphics.Drawing2D.Tests;

/// <summary>Checks opaque identities, shared analysis, recursive resource leases and retirement.</summary>
public sealed partial class DrawingPacketTests
{
    private sealed class Resource : IDrawingResourceLeaseSource2D
    {
        internal int Live { get; private set; }

        public IDisposable Retain()
        {
            Live++;
            return new Lease(this);
        }

        private sealed class Lease(Resource owner) : IDisposable
        {
            private Resource? _owner = owner;

            public void Dispose()
            {
                if (Interlocked.Exchange(ref _owner, null) is { } current)
                {
                    current.Live--;
                }
            }
        }
    }
}
