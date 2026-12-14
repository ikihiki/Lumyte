using Lumyte.Mathematics.Colors;

namespace Lumyte.Graphics.Drawing2D.Tests;

/// <summary>Checks atomic asynchronous publication and stale result ownership.</summary>
public sealed partial class AsyncViewportContentTests
{
    private static DrawList2D Box(float size)
    {
        var canvas = new Canvas2D();
        canvas.Begin();
        canvas.FillRect(new(0, 0, size, size), new SRgba<float>(1, 0, 0, 1));
        return canvas.End();
    }

    private sealed class Resource : IDrawingResourceLeaseSource2D
    {
        internal int Live { get; private set; }

        public IDisposable Retain()
        {
            Live++;
            return new Lease(this);
        }

        private sealed class Lease(Resource resource) : IDisposable
        {
            private Resource? _resource = resource;

            public void Dispose()
            {
                if (Interlocked.Exchange(ref _resource, null) is { } owner)
                {
                    owner.Live--;
                }
            }
        }
    }
}
