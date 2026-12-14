using Lumyte.Graphics.Text;

namespace Lumyte.Maps.Session.Tests;

/// <summary>Checks explicit asynchronous text preparation on the actual GPU device.</summary>
public sealed partial class SceneRasterizationGpuTests
{
    private sealed class QueuedUnicodeSource(GlyphShape2D shape, ManualResetEventSlim gate) : UnicodeGlyphSource2D
    {
        private int _calls;

        internal int Calls => Volatile.Read(ref _calls);

        public override IReadOnlyList<GlyphShape2D?> LoadRange(int firstScalar, int count)
        {
            if (!gate.Wait(TimeSpan.FromSeconds(10)))
            {
                throw new InvalidOperationException("Generation gate timed out.");
            }

            Interlocked.Increment(ref _calls);
            var result = new GlyphShape2D?[count];
            result[0] = shape;
            return result;
        }
    }
}
