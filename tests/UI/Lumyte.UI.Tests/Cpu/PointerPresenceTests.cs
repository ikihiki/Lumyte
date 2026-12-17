using System.Numerics;
using Xunit;
using static Lumyte.UI.CoreCompose;

namespace Lumyte.UI.Tests;

/// <summary>Checks passive mouse presence without changing ordinary input routing.</summary>
public sealed class PointerPresenceTests
{
    /// <summary>Moving across siblings sends local presence updates and ordinary moves only to the hit child.</summary>
    [Fact]
    public void PresenceDoesNotConsumeOrCaptureMoves()
    {
        var first = new Probe();
        var second = new Probe();
        using var surface = new UiSurface(Stack(orientation: UiOrientation.Horizontal)[first, second]);
        surface.SetViewport(new(200, 100));
        surface.UpdateLayout();
        Assert.False(surface.Dispatch(new UiPointerInput(1, UiPointerPhase.Move, new(20, 20))));
        Assert.Equal(new UiPointerPresenceState(1, true, new(20, 20)), Assert.Single(first.Presence));
        Assert.False(surface.Dispatch(new UiPointerInput(1, UiPointerPhase.Move, new(100, 20))));
        Assert.False(first.Presence[^1].IsInside);
        Assert.Equal(new Vector2(20, 20), Assert.Single(second.Presence).Position);
        Assert.Equal(1, first.Moves);
        Assert.Equal(1, second.Moves);
        Assert.False(surface.Dispatch(new UiPointerInput(1, UiPointerPhase.Up, new(250, 20))));
        surface.Dispatch(new UiPointerInput(1, UiPointerPhase.Move, new(250, 20)));
        Assert.False(second.Presence[^1].IsInside);
    }

    /// <summary>Cancellation and focus loss clear presence without needing a final in-bounds move.</summary>
    [Fact]
    public void CancelAndFocusLossClearPresence()
    {
        var probe = new Probe();
        using UiSurface surface = Create(probe);
        surface.Dispatch(new UiPointerInput(1, UiPointerPhase.Move, new(20, 20)));
        surface.Dispatch(new UiPointerInput(1, UiPointerPhase.Cancel, Vector2.Zero));
        Assert.False(probe.Presence[^1].IsInside);
        surface.Dispatch(new UiPointerInput(2, UiPointerPhase.Move, new(20, 20)));
        surface.Dispatch(new UiFocusLostInput());
        Assert.False(probe.Presence[^1].IsInside);
    }

    /// <summary>Touch input does not create mouse presence.</summary>
    [Fact]
    public void TouchDoesNotCreateHover()
    {
        var probe = new Probe();
        using UiSurface surface = Create(probe);
        surface.Dispatch(new UiPointerInput(1, UiPointerPhase.Move, new(20, 20)) { Device = UiPointerDevice.Touch });
        Assert.Empty(probe.Presence);
    }

    /// <summary>Removed and disposed nodes receive their final presence notification.</summary>
    [Fact]
    public void RebuildAndDisposeClearPresence()
    {
        var first = new Probe();
        var second = new Probe();
        using UiSurface surface = Create(first);
        surface.Dispatch(new UiPointerInput(1, UiPointerPhase.Move, new(20, 20)));
        surface.Rebuild(Stack()[second]);
        surface.UpdateLayout();
        Assert.False(first.Presence[^1].IsInside);
        surface.Dispatch(new UiPointerInput(1, UiPointerPhase.Move, new(20, 20)));
        surface.Dispose();
        Assert.False(second.Presence[^1].IsInside);
    }

    /// <summary>Presence exceptions cannot prevent captured pointer cancellation on focus loss.</summary>
    [Fact]
    public void FailingExitStillCancelsCapturedInput()
    {
        var probe = new Probe { Capture = true };
        using UiSurface surface = Create(probe);
        surface.Dispatch(new UiPointerInput(1, UiPointerPhase.Move, new(20, 20)));
        surface.Dispatch(new UiPointerInput(1, UiPointerPhase.Down, new(20, 20)));
        probe.FailExit = true;
        Assert.Throws<InvalidOperationException>(() => surface.Dispatch(new UiFocusLostInput()));
        Assert.Equal(1, probe.Cancellations);
        probe.FailExit = false;
        Assert.False(surface.Dispatch(new UiPointerInput(1, UiPointerPhase.Up, new(250, 20))));
    }

    /// <summary>Reentrant focus loss prevents stale outer entry notifications.</summary>
    [Fact]
    public void ReentrantFocusLossStopsStaleEntry()
    {
        var child = new Probe();
        var parent = new Probe();
        parent.Children.Initialize(child);
        using UiSurface surface = Create(parent);
        child.PresenceChanged = state =>
        {
            if (state.IsInside)
            {
                surface.Dispatch(new UiFocusLostInput());
            }
        };
        surface.Dispatch(new UiPointerInput(1, UiPointerPhase.Move, new(20, 20)));
        Assert.False(child.Presence[^1].IsInside);
        Assert.DoesNotContain(parent.Presence, state => state.IsInside);
    }

    /// <summary>Geometry publication refreshes presence even without another host move.</summary>
    [Fact]
    public void ResizeRefreshesPresence()
    {
        var probe = new Probe();
        using UiSurface surface = Create(probe);
        surface.Dispatch(new UiPointerInput(1, UiPointerPhase.Move, new(20, 20)));
        surface.SetViewport(Vector2.Zero);
        surface.UpdateLayout();
        Assert.False(probe.Presence[^1].IsInside);
    }

    /// <summary>Unrelated retained sibling changes must not reset an active hover path.</summary>
    [Fact]
    public void UnrelatedRebuildPreservesPresence()
    {
        var probe = new Probe();
        using var surface = new UiSurface(Panel()[probe, SizedBox(width: 10, height: 10)]);
        surface.SetViewport(new(100, 100));
        surface.UpdateLayout();
        surface.Dispatch(new UiPointerInput(1, UiPointerPhase.Move, new(20, 20)));
        surface.Rebuild(Panel()[probe, SizedBox(width: 20, height: 10)]);
        surface.UpdateLayout();
        Assert.DoesNotContain(probe.Presence, state => !state.IsInside);
    }

    /// <summary>Host hover exit does not cancel a captured press or consume input.</summary>
    [Fact]
    public void HostPresenceLossPreservesCapturedPress()
    {
        var probe = new Probe { Capture = true };
        using UiSurface surface = Create(probe);
        surface.Dispatch(new UiPointerInput(1, UiPointerPhase.Down, new(20, 20)));
        Assert.False(surface.Dispatch(new UiPointerPresenceLostInput(1)));
        Assert.False(probe.Presence[^1].IsInside);
        Assert.True(surface.Dispatch(new UiPointerInput(1, UiPointerPhase.Up, new(250, 20))));
        Assert.Equal(0, probe.Cancellations);
    }

    /// <summary>Ordinary widgets do not incur presence probing when no observer opted in.</summary>
    [Fact]
    public void PresenceRequiresExplicitOptIn()
    {
        var probe = new Probe { Observe = false };
        using UiSurface surface = Create(probe);
        surface.Dispatch(new UiPointerInput(1, UiPointerPhase.Move, new(20, 20)));
        Assert.Empty(probe.Presence);
        Assert.Equal(1, probe.Moves);
    }

    private static UiSurface Create(Probe probe)
    {
        var surface = new UiSurface(probe);
        surface.SetViewport(new(80, 80));
        surface.UpdateLayout();
        return surface;
    }

    private sealed class Probe : Definitions.Panel
    {
        internal List<UiPointerPresenceState> Presence { get; } = [];

        internal int Moves { get; set; }

        internal int Cancellations { get; set; }

        internal bool Capture { get; set; }

        internal bool Observe { get; set; } = true;

        internal bool FailExit { get; set; }

        internal Action<UiPointerPresenceState>? PresenceChanged { get; set; }

        protected override UiElement CreateElement() => new Element(this);

        private sealed class Element(Probe widget) : UiElement<Probe>(widget)
        {
            protected override bool ObservePointerPresence => Widget.Observe;

            protected override UiInvalidation CompareConfiguration(Probe previous, Probe next) => UiInvalidation.None;

            protected override Vector2 LayoutOverride(UiBoxConstraints constraints)
            {
                Vector2 size = constraints.Constrain(new(80, 80));
                foreach (UiElement child in Children)
                {
                    LayoutChild(child, new(size.X, size.X, size.Y, size.Y));
                    SetChildOffset(child, Vector2.Zero);
                }

                return size;
            }

            protected override void OnPointerPresenceChanged(UiPointerPresenceState state)
            {
                Widget.Presence.Add(state);
                Widget.PresenceChanged?.Invoke(state);
                if (!state.IsInside && Widget.FailExit)
                {
                    throw new InvalidOperationException("Presence callback failed.");
                }
            }

            protected override UiInputResult OnInput(in UiInputContext context)
            {
                if (context.Input is UiPointerInput { Phase: UiPointerPhase.Move })
                {
                    Widget.Moves++;
                }

                if (context.Input is UiPointerInput { Phase: UiPointerPhase.Cancel })
                {
                    Widget.Cancellations++;
                }

                if (Widget.Capture && context.Input is UiPointerInput { Phase: UiPointerPhase.Down })
                {
                    context.CapturePointer();
                    return UiInputResult.Handled;
                }

                return UiInputResult.Unhandled;
            }
        }
    }
}
