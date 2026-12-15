using static Lumyte.UI.Compose;

namespace Lumyte.UI.Tests;

/// <summary>Checks state identity, preparation and lifecycle independently of rendering services.</summary>
public sealed partial class RebuildTests
{
    private class StatefulPanel : Definitions.Panel
    {
        internal Action? Prepared { get; init; }

        protected override UiElement CreateElement() => new StateElement(this);
    }

    private sealed class StateElement(StatefulPanel widget) : UiElement<StatefulPanel>(widget)
    {
        internal int Count { get; set; }

        internal int Mounts { get; private set; }

        internal int Unmounts { get; private set; }

        protected override Action? PrepareUpdate(StatefulPanel next, UiElementUpdateContext context)
        {
            next.Prepared?.Invoke();
            return null;
        }

        protected override void OnMounted() => Mounts++;

        protected override void OnUnmounted() => Unmounts++;
    }

    private sealed class OtherStatefulPanel : StatefulPanel
    {
    }
}
