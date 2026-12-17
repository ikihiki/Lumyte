using System.Numerics;
using Lumyte.Input.Abstractions;
using Lumyte.Mathematics.Colors;
using Lumyte.Platform.Tests;
using Lumyte.UI.IntegrationTests;
using static Lumyte.UI.CoreCompose;

namespace Lumyte.UI.Application.Tests;

/// <summary>Exercises the production application's ordered wheel routing, not the legacy sample router.</summary>
public sealed partial class WheelHostRoutingTests
{
    private sealed class WheelWidget(List<UiWheelInput> events, List<UiPointerInput>? pointerEvents) : Lumyte.UI.CoreCompose.Definitions.Panel
    {
        internal List<UiWheelInput> Events { get; } = events;

        internal List<UiPointerInput>? PointerEvents { get; } = pointerEvents;

        protected override UiElement CreateElement() => new WheelElement(this);
    }

    private sealed class WheelElement(WheelWidget widget) : PanelElement(widget)
    {
        protected override UiInputResult OnInput(in UiInputContext context)
        {
            if (context.Input is UiPointerInput pointer && widget.PointerEvents is { } pointers)
            {
                pointers.Add(pointer);
                if (pointer.Phase == UiPointerPhase.Down)
                {
                    context.CapturePointer();
                }

                return UiInputResult.Handled;
            }

            if (context.Input is not UiWheelInput wheel)
            {
                return UiInputResult.Unhandled;
            }

            widget.Events.Add(wheel);
            return UiInputResult.Handled;
        }
    }

    private sealed class Host : IDisposable
    {
        private ulong _sequence;
        private ulong _capture;

        internal Host(bool attach = true, List<UiWheelInput>? wheelEvents = null, List<UiPointerInput>? pointerEvents = null)
        {
            Window = (TestWindow)Platform.CreateWindow(new() { ClientSize = new(100, 100) });
            Window.Show();
            Platform.PumpEvents();
            Source.Windows.Add(Window.Id, Origin);
            Router = new(Source, Source);
            Lumyte.UI.Controls.Compose.Definitions.Button declaration = Lumyte.UI.Controls.Compose.Button(onClick: () => Clicks++)[Rectangle(width: 100, height: 100, fill: new SRgba<float>(1, 1, 1, 1))];
            if (wheelEvents is not null || pointerEvents is not null)
            {
                declaration = Lumyte.UI.Controls.Compose.Button(onClick: () => Clicks++)[new WheelWidget(wheelEvents ?? [], pointerEvents) { Width = 100, Height = 100 }];
            }

            Surface = new(declaration);
            Button = (ButtonElement)Surface.RootElement;
            Surface.SetViewport(new(100, 100));
            Surface.UpdateLayout();
            if (attach)
            {
                Router.Attach(Window, Surface);
            }
        }

        internal TestPlatform Platform { get; } = new();

        internal TestWindow Window { get; }

        internal OrderedFixture Source { get; } = new();

        internal UiHostInputRouter Router { get; }

        internal InputWindowId Origin { get; } = new(Guid.NewGuid());

        internal ButtonElement Button { get; }

        internal UiSurface Surface { get; }

        internal int Clicks { get; private set; }

        public void Dispose()
        {
            Router.Detach(Surface);
            Surface.Dispose();
            Window.Dispose();
            Platform.Dispose();
        }

        internal bool Mouse(bool down, Vector2 point)
        {
            ulong capture = ++_capture;
            Send(new MouseMoveData(point), capture: capture);
            return Send(new MouseButtonData(MouseButton.Left, down), capture: capture);
        }

        internal bool Wheel(Vector2 point, Vector2 delta)
        {
            ulong capture = ++_capture;
            Send(new MouseMoveData(point), capture: capture);
            return Send(new MouseWheelData(delta), capture: capture);
        }

        internal bool Move(Vector2 point) => Send(new MouseMoveData(point));

        internal bool Send(InputData data, ulong? capture = null, InputWindowId? origin = null)
        {
            ulong cause = capture ?? ++_capture;
            return Router.Dispatch(new(new(1), ++_sequence, default, data)
            {
                WindowId = origin ?? Origin,
                StateWindowId = Origin,
                Capture = new(Source.StreamId, cause),
            });
        }
    }
}
