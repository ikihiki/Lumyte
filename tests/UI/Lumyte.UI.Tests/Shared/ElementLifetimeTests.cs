using static Lumyte.UI.Compose;

namespace Lumyte.UI.Tests;

/// <summary>Checks resource notifications begin after publication and cleanup survives callback failures.</summary>
public sealed partial class ElementLifetimeTests
{
    private sealed class LifetimeWidget(List<LifetimeElement> instances) : Definitions.Widget
    {
        internal bool RejectMount { get; init; }

        internal bool RejectUnmount { get; init; }

        internal bool DisposeAtMount { get; init; }

        protected override UiElement CreateElement()
        {
            var element = new LifetimeElement(this);
            instances.Add(element);
            return element;
        }
    }

    private sealed class LifetimeElement(LifetimeWidget widget) : UiElement<LifetimeWidget>(widget)
    {
        internal int Mounts { get; private set; }

        internal int Unmounts { get; private set; }

        protected override void OnMounted()
        {
            Mounts++;
            if (Widget.RejectMount)
            {
                throw new InvalidOperationException("Failed start.");
            }

            if (Widget.DisposeAtMount)
            {
                Surface!.Dispose();
            }
        }

        protected override void OnUnmounted()
        {
            Unmounts++;
            if (Widget.RejectUnmount)
            {
                throw new InvalidOperationException("Failed cleanup.");
            }
        }
    }
}
