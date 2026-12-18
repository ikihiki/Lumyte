using Lumyte.Graphics.Drawing2D;

namespace Lumyte.UI.TextEditing.Tests;

/// <summary>Exercises chrome without replacing the editing owner.</summary>
public sealed partial class VisualSlotTests
{
    private static DrawList2D Record(UiSurface surface)
    {
        var canvas = new Canvas2D();
        canvas.Begin();
        surface.Record(canvas);
        return canvas.End();
    }

    private sealed class OrderedEditor : Compose.Definitions.TextBox
    {
        public required List<string> Order { get; init; }

        protected override UiElement CreateElement() => new OrderedEditorElement(this);
    }

    private sealed class OrderedEditorElement(OrderedEditor widget) : TextBoxElement(widget)
    {
        protected override void OnRecord(DrawingCanvas2D canvas)
        {
            widget.Order.Add("editor");
            base.OnRecord(canvas);
        }
    }

    private sealed class OrderedBackground : Lumyte.UI.CoreCompose.Definitions.Panel
    {
        public required List<string> Order { get; init; }

        protected override UiElement CreateElement() => new OrderedBackgroundElement(this);
    }

    private sealed class OrderedBackgroundElement(OrderedBackground widget) : UiElement<OrderedBackground>(widget)
    {
        protected override void OnRecord(DrawingCanvas2D canvas) => Widget.Order.Add("background");
    }

    private sealed class InvalidPart : Lumyte.UI.CoreCompose.Definitions.Panel
    {
        protected override void ValidateDeclaration(UiWidgetValidationContext context) => throw new ArgumentOutOfRangeException(nameof(context));
    }
}
