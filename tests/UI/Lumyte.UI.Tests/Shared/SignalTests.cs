using Lumyte.Graphics.Drawing2D;
using Lumyte.Signals;
using static Lumyte.UI.Compose;

namespace Lumyte.UI.Tests;

/// <summary>Exercises static argument sources and declaration reconciliation at real surface boundaries.</summary>
public sealed partial class SignalTests
{
    private sealed class RecordNotifier(Action recorded) : Definitions.Widget
    {
        internal Action Recorded { get; } = recorded;

        protected override UiElement CreateElement() => new RecordNotifierElement(this);
    }

    private sealed class RecordNotifierElement(RecordNotifier widget) : UiElement<RecordNotifier>(widget)
    {
        protected override void OnRecord(DrawingCanvas2D canvas) => Widget.Recorded();
    }

    private sealed class FailingSource : IReadSignal<float?>
    {
        public float? Value => throw new ArithmeticException("Observer preparation failed.");

        public float? Peek() => 10;
    }

    private sealed class ReentrantPanel : Definitions.Panel
    {
        internal Action? Prepared { get; init; }

        protected override UiElement CreateElement() => new ReentrantPanelElement(this);
    }

    private sealed class ReentrantPanelElement : PanelElement
    {
        internal ReentrantPanelElement(ReentrantPanel widget)
            : base(widget)
        {
        }

        protected override Action? PrepareUpdate(Definitions.Panel next, UiElementUpdateContext context) => ((ReentrantPanel)next).Prepared;
    }
}
