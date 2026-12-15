using System.Runtime.CompilerServices;
using Xunit;

namespace Lumyte.Signals.Tests;

/// <summary>Checks dependency ownership and reference release when evaluation storage is reused.</summary>
public sealed partial class DependencyLifetimeTests
{
    [MethodImpl(MethodImplOptions.NoInlining)]
    private static (SignalEffect Effect, WeakReference Payload) CreateDisposedEffect()
    {
        object payload = new();
        var source = Signal.Create(payload);
        SignalEffect effect = Signal.Effect(() => _ = source.Value);
        effect.Dispose();
        return (effect, new WeakReference(payload));
    }

    [MethodImpl(MethodImplOptions.NoInlining)]
    private static WeakReference CreateFailedEffect()
    {
        object payload = new();
        var source = Signal.Create(payload);
        Assert.Throws<ArithmeticException>(() => Signal.Effect(() =>
        {
            _ = source.Value;
            throw new ArithmeticException();
        }));
        return new WeakReference(payload);
    }

    [MethodImpl(MethodImplOptions.NoInlining)]
    private static (SignalEffect Effect, WeakReference Payload) CreateSwitchedGraph()
    {
        object payload = new();
        var current = Signal.Create(payload);
        var trigger = Signal.Create(0);
        Computed<int> computed = Signal.Computed(() =>
        {
            _ = current.Value;
            return trigger.Value;
        });
        SignalEffect effect = Signal.Effect(() => _ = computed.Value);
        current = Signal.Create(new object());
        trigger.Value = 1;
        return (effect, new WeakReference(payload));
    }

    private static void Collect()
    {
        GC.Collect();
        GC.WaitForPendingFinalizers();
        GC.Collect();
    }
}
