using static Lumyte.UI.Compose;
using Widget = Lumyte.UI.Compose.Definitions.Widget;

namespace Lumyte.UI.Tests;

/// <summary>Checks host validation follows required services independently of arbitrary declaration updates.</summary>
public sealed partial class HostValidationTests
{
    private sealed class ThrowingHostWidget(bool requirements, bool fail) : Definitions.Panel
    {
        internal bool Requirements { get; } = requirements;

        internal bool Fail { get; } = fail;

        protected override UiElement CreateElement() => new ThrowingHostElement(this);
    }

    private sealed class ThrowingHostElement(ThrowingHostWidget widget) : UiElement<ThrowingHostWidget>(widget)
    {
        protected override bool RequiresHostValidation => Widget is { Requirements: true, Fail: true } ? throw new InvalidOperationException("registration") : true;

        protected override bool HostServicesChanged(Widget previous, Widget next) => ((ThrowingHostWidget)next).Fail ? throw new InvalidOperationException("requirements") : false;
    }

    private sealed class TrackedWidget : Widget
    {
        internal int Unmounts { get; set; }

        protected override UiElement CreateElement() => new TrackedElement(this);
    }

    private sealed class TrackedElement(TrackedWidget widget) : UiElement<TrackedWidget>(widget)
    {
        protected override void OnUnmounted() => Widget.Unmounts++;
    }

    private sealed class ServiceWidget(string requirement) : Widget
    {
        internal string Requirement { get; } = requirement;

        protected override UiElement CreateElement() => new ServiceElement(this);
    }

    private sealed class ServiceElement(ServiceWidget widget) : UiElement<ServiceWidget>(widget)
    {
        protected override bool RequiresHostValidation => true;

        protected override bool HostServicesChanged(Widget previous, Widget next) => ((ServiceWidget)previous).Requirement != ((ServiceWidget)next).Requirement;
    }
}
