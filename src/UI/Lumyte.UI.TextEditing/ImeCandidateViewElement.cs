using System.Numerics;
using Lumyte.Graphics.Drawing2D;
using Lumyte.Graphics.Text;
using Lumyte.Mathematics.Geometry;
using Lumyte.TextEditing;
using Lumyte.UI.Styling;

namespace Lumyte.UI.TextEditing;

/// <summary>Owns candidate layout and pointer state without taking keyboard focus.</summary>
public class ImeCandidateViewElement : UiElement<Compose.Definitions.ImeCandidateView>
{
    private readonly UiComponentStyleState<ImeCandidateStyle> _appearance = new();
    private readonly List<Row> _rows = [];
    private Lumyte.UI.Styling.TextStyle? _textStyle;
    private IUiTextLayoutProvider? _font;
    private ImeCandidateSnapshot? _candidates;
    private ImeCandidateAction? _pressed;

    /// <summary>Initializes a new instance of the <see cref="ImeCandidateViewElement"/> class.</summary>
    /// <param name="widget">The initial configuration.</param>
    protected internal ImeCandidateViewElement(Compose.Definitions.ImeCandidateView widget)
        : base(widget)
    {
    }

    /// <summary>Gets the effective theme typography and inherited local overrides.</summary>
    public Lumyte.UI.Styling.TextStyle TextStyle
    {
        get
        {
            Lumyte.UI.Styling.UiTheme theme = ReadContext(Lumyte.UI.Styling.UiThemeContext.Theme, Lumyte.UI.Styling.StandardThemes.Light);
            return (Lumyte.UI.Styling.ThemeTypography.Default.Body with { Foreground = theme.Colors.OnSurface }).Overlay(theme.Typography.Body).Overlay(ReadContext(Lumyte.UI.Styling.UiStyleContext.Style, Lumyte.UI.Styling.UiStyle.Empty, static (parent, local) => parent.Overlay(local)).Text);
        }
    }

    /// <summary>Gets the inherited borrowed text service adopted by this element.</summary>
    public IUiTextLayoutProvider? Font => ReadContext(UiEditorTextContext.Font, null);

    /// <summary>Gets the currently copied candidates.</summary>
    public ImeCandidateSnapshot? Candidates => _candidates;

    /// <summary>Gets a value indicating whether this option is enabled.</summary>
    protected sealed override bool CanReceiveFocus => false;

    /// <summary>Gets the automation actions.</summary>
    protected sealed override UiAutomationActions AutomationActions => UiAutomationActions.None;

    /// <summary>Gets the automation exposure.</summary>
    protected sealed override UiAutomationExposure AutomationExposure => UiAutomationExposure.RedactedSubtree;

    private ImeCandidateStyle Appearance => UiComponentStyleState<ImeCandidateStyle>.Resolve(
        ReadContext(UiThemeContext.Theme, StandardThemes.Light),
        ReadContext(UiStyleContext.Style, UiStyle.Empty, static (parent, local) => parent.Overlay(local)),
        Widget.Style);

    internal void SetCandidates(ImeCandidateSnapshot? snapshot)
    {
        _candidates = snapshot is null ? null : ImeCandidateValidation.Copy(snapshot);
        _pressed = null;
        InvalidateLayout();
        InvalidateInput();
    }

    /// <inheritdoc/>
    protected override Action? PrepareUpdate(Compose.Definitions.ImeCandidateView next, UiElementUpdateContext context)
    {
        Action? appearance = _appearance.Prepare(context, next.Style, InvalidateAppearance);
        IUiTextLayoutProvider? font = context.ReadContext(UiEditorTextContext.Font, null);
        Lumyte.UI.Styling.UiTheme theme = context.ReadContext(Lumyte.UI.Styling.UiThemeContext.Theme, Lumyte.UI.Styling.StandardThemes.Light);
        Lumyte.UI.Styling.TextStyle style = (Lumyte.UI.Styling.ThemeTypography.Default.Body with { Foreground = theme.Colors.OnSurface }).Overlay(theme.Typography.Body).Overlay(context.ReadContext(Lumyte.UI.Styling.UiStyleContext.Style, Lumyte.UI.Styling.UiStyle.Empty, static (parent, local) => parent.Overlay(local)).Text);
        if (ReferenceEquals(_font, font) && _textStyle == style)
        {
            return appearance;
        }

        if (!ReferenceEquals(_font, font))
        {
            context.CancelInput();
        }

        return () =>
        {
            appearance?.Invoke();
            _font = font;
            _textStyle = style;
            InvalidateLayout();
            InvalidateDrawing();
        };
    }

    /// <inheritdoc/>
    protected override void OnMounted() => SetCandidates(Widget.Candidates);

    /// <inheritdoc/>
    protected override void OnWidgetUpdated(Compose.Definitions.ImeCandidateView previous)
    {
        if (!Equals(previous.Candidates, Widget.Candidates))
        {
            SetCandidates(Widget.Candidates);
        }
    }

    /// <summary>On Probe Pointer Down.</summary>
    /// <param name = "localPosition">The local position.</param>
    /// <returns>The operation result.</returns>
    protected override UiInputResult OnProbePointerDown(Vector2 localPosition) => UiInputResult.Handled;

    /// <summary>On Input.</summary>
    /// <param name = "context">The context.</param>
    /// <returns>The operation result.</returns>
    protected override UiInputResult OnInput(in UiInputContext context)
    {
        if (context.Input is not UiPointerInput pointer)
        {
            return UiInputResult.Unhandled;
        }

        if (pointer.Phase == UiPointerPhase.Down)
        {
            _pressed = context.PointerPosition is { } at ? ActionAt(at) : null;
            context.CapturePointer();
        }
        else if (pointer.Phase == UiPointerPhase.Up && context.IsCaptured)
        {
            ImeCandidateAction? pressed = _pressed;
            _pressed = null;
            ImeCandidateAction? current = context.PointerPosition is { } at ? ActionAt(at) : null;
            if (pressed is not null && pressed == current)
            {
                Widget.OnAction?.Invoke(pressed);
            }
        }
        else if (pointer.Phase == UiPointerPhase.Cancel)
        {
            _pressed = null;
        }

        return UiInputResult.Handled;
    }

    /// <summary>Layout Override.</summary>
    /// <param name = "constraints">The constraints.</param>
    /// <returns>The operation result.</returns>
    protected override Vector2 LayoutOverride(UiBoxConstraints constraints)
    {
        ImeCandidateStyle appearance = Appearance;
        _rows.Clear();
        if (!float.IsFinite(appearance.Padding!.Value) || appearance.Padding!.Value < 0 || !float.IsFinite(appearance.RowSpacing!.Value) || appearance.RowSpacing!.Value < 0)
        {
            throw new ArgumentException("Candidate spacing must be finite and nonnegative.");
        }

        if (_candidates is null || Font is null)
        {
            return constraints.Constrain(Vector2.Zero);
        }

        float width = float.IsFinite(constraints.MaxWidth) ? constraints.MaxWidth : 320;
        float height = float.IsFinite(constraints.MaxHeight) ? constraints.MaxHeight : 240;
        float y = appearance.Padding!.Value;
        float contentWidth = MathF.Max(0, width - (appearance.Padding!.Value * 2));
        int page = _candidates.CurrentPage ?? 0;
        int start = _candidates.PageStarts.Count == 0 ? 0 : _candidates.PageStarts[page];
        int end = page + 1 < _candidates.PageStarts.Count ? _candidates.PageStarts[page + 1] : _candidates.Items.Count;
        for (int index = start; index < end; index++)
        {
            string text = _candidates.Items[index].Text;
            UiTextLayout layout = Font.CreateLayout(new(0, text, text, default, null), float.PositiveInfinity, TextStyle);
            float rowHeight = MathF.Max(20, layout.Size.Y);
            if (y + rowHeight > height - appearance.Padding!.Value - 26)
            {
                break;
            }

            _rows.Add(new(new(appearance.Padding!.Value, y, contentWidth, rowHeight), layout, ImeCandidateActionKind.Select, index));
            y += rowHeight + appearance.RowSpacing!.Value;
        }

        string[] labels = ["前", "次", "確定", "取消"];
        ImeCandidateActionKind[] kinds = [ImeCandidateActionKind.Page, ImeCandidateActionKind.Page, ImeCandidateActionKind.Finalize, ImeCandidateActionKind.Abort];
        int?[] indices = [page - 1, page + 1, null, null];
        float footerWidth = contentWidth / 4;
        for (int part = 0; part < 4; part++)
        {
            UiTextLayout layout = Font.CreateLayout(new(0, labels[part], labels[part], default, null), float.PositiveInfinity, TextStyle);
            _rows.Add(new(new(appearance.Padding!.Value + (footerWidth * part), y, footerWidth, MathF.Max(22, layout.Size.Y)), layout, kinds[part], indices[part]));
        }

        return constraints.Constrain(new(width, y + 26 + appearance.Padding!.Value));
    }

    /// <summary>On Record.</summary>
    /// <param name = "canvas">The canvas.</param>
    protected override void OnRecord(DrawingCanvas2D canvas)
    {
        canvas.FillRect(new(0, 0, ContentSize.X, ContentSize.Y), _appearance.Value.Background!.Value);
        foreach (Row row in _rows)
        {
            bool selected = row.Kind == ImeCandidateActionKind.Select && _candidates?.SelectedIndex == row.Index;
            if (selected)
            {
                canvas.FillRect(row.Bounds, _appearance.Value.SelectedBackground!.Value);
            }

            canvas.Save();
            try
            {
                canvas.Translate(new(row.Bounds.X, row.Bounds.Y));
                foreach (TextDrawing2D drawing in row.Layout.Drawing.Drawings)
                {
                    if (drawing is TextGeometry2D glyph)
                    {
                        canvas.FillPath(glyph.Path, selected ? _appearance.Value.SelectedForeground!.Value : _appearance.Value.Foreground!.Value);
                    }
                    else if (drawing is TextPaintGeometry2D paint)
                    {
                        canvas.FillRect(paint.Bounds, paint.Paint);
                    }
                }
            }
            finally
            {
                canvas.Restore();
            }
        }
    }

    private ImeCandidateAction? ActionAt(Vector2 point)
    {
        if (_candidates is not { } candidates)
        {
            return null;
        }

        Row? row = _rows.FirstOrDefault(r => Bounds2D<float>.FromOriginSize(r.Bounds.X, r.Bounds.Y, r.Bounds.Width, r.Bounds.Height).Contains(point.X, point.Y));
        if (row is null)
        {
            return null;
        }

        ImeCandidateOperations operation = row.Kind switch
        {
            ImeCandidateActionKind.Select => ImeCandidateOperations.Select,
            ImeCandidateActionKind.Page => ImeCandidateOperations.Page,
            ImeCandidateActionKind.Finalize => ImeCandidateOperations.Finalize,
            _ => ImeCandidateOperations.Abort,
        };
        if ((candidates.Operations & operation) == 0 || (row.Kind == ImeCandidateActionKind.Page && (row.Index < 0 || row.Index >= candidates.PageStarts.Count)) || (row.Kind == ImeCandidateActionKind.Finalize && candidates.SelectedIndex is null))
        {
            return null;
        }

        return new(candidates.Id, candidates.Revision, row.Kind, row.Index);
    }

    private void InvalidateAppearance()
    {
        InvalidateLayout();
        InvalidateDrawing();
    }

    private sealed record Row(Rect2D Bounds, UiTextLayout Layout, ImeCandidateActionKind Kind, int? Index);
}
