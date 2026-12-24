namespace Lumyte.UI.Controls;

/// <summary>Builds an optional ordinary close button that routes to the enclosing presentation owner.</summary>
public class DialogContentElement : ContentSectionsElement
{
    private readonly ControlSurfaceAppearance _appearance = new();

    /// <summary>Initializes a new instance of the <see cref="DialogContentElement"/> class.</summary>
    /// <param name="widget">The passive content declaration.</param>
    protected internal DialogContentElement(Compose.Definitions.DialogContent widget)
        : base(widget)
    {
    }

    /// <inheritdoc/>
    protected override Action? PrepareUpdate(Widget next, UiElementUpdateContext context) =>
        _appearance.Prepare(context, ControlSurfaceStyle.DialogContentKey, ((Compose.Definitions.DialogContent)next).Style, InvalidateDrawing);

    /// <inheritdoc/>
    protected override void OnRecord(Lumyte.Graphics.Drawing2D.DrawingCanvas2D canvas) =>
        _appearance.Record(canvas, new(0, 0, ContentSize.X, ContentSize.Y), IsEffectivelyEnabled);

    /// <inheritdoc/>
    protected override void OnEnabledEnvironmentChanged() => InvalidateDrawing();

    /// <inheritdoc/>
    protected override UiElementContent? BuildContent(Widget next, UiElementBuildContext context)
    {
        var declaration = (Compose.Definitions.DialogContent)next;
        if (declaration.CloseChildren.Count == 0)
        {
            return null;
        }

        ArgumentException.ThrowIfNullOrWhiteSpace(declaration.CloseName);
        Lumyte.UI.Controls.Compose.Definitions.Button close = Lumyte.UI.Controls.Compose.Button(
            width: 24,
            height: 24,
            automationName: declaration.CloseName,
            onClick: () =>
            {
                if (IsMounted)
                {
                    Surface?.RequestClose();
                }
            });
        close.Children.Initialize(declaration.CloseChildren.ToArray());
        Compose.Definitions.DialogContent actions = Compose.DialogContent(style: ControlSurfaceStyle.Transparent);
        actions.ContentChildren.Initialize(declaration.ActionsChildren.ToArray());
        actions.ActionsChildren.Initialize(close);
        Compose.Definitions.DialogContent sections = Compose.DialogContent(style: ControlSurfaceStyle.Transparent);
        sections.HeaderChildren.Initialize(declaration.HeaderChildren.ToArray());
        sections.ContentChildren.Initialize(declaration.ContentChildren.ToArray());
        sections.ActionsChildren.Initialize(actions);
        return new(sections);
    }
}
