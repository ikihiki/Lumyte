using Lumyte.Graphics.Benchmarks.Testing;
using Lumyte.Graphics.Drawing2D;
using Lumyte.Mathematics.Colors;

namespace Lumyte.Graphics.Tests;

/// <summary>Checks page expansion preserves culling and retryable ownership on cancellation.</summary>
public sealed partial class Drawing2DTests
{
    private static PartitionDevice PageBudgetManagedDevice(CpuGraphicsDevice native)
        => new(native, native.Caps with { MaxStorageBufferBindingSize = 256, ArgumentTableBindingLimits = native.Caps.ArgumentTableBindingLimits with { BufferSlots = 2, BuffersPerDraw = 2, CombinedBindings = 2, MaximumBufferRangeBytes = 256 } });

    private static DrawList2D PageBudgetSolidCommands()
    {
        var canvas = new Canvas2D();
        canvas.Begin();
        for (int index = 0; index < 12; index++)
        {
            canvas.FillRect(new(index, 0, 1, 4), new SRgba<float>(1, 0, 0, 1));
        }

        return canvas.End();
    }

    private sealed class PageBudgetOwner : IDisposable
    {
        internal int Attempts { get; private set; }

        internal bool Returned { get; private set; }

        public void Dispose()
        {
            Attempts++;
            if (Attempts == 1)
            {
                throw new InvalidOperationException("retry page owner cleanup");
            }

            Returned = true;
        }
    }
}
