using System.Numerics;
using Lumyte.Graphics.Drawing2D;
using Lumyte.Graphics.Text;
using Lumyte.TextEditing;
using Lumyte.UI.Styling;

namespace Lumyte.UI.TextEditing;

/// <summary>Owns editing, selection, composition, layout and scrolling across declaration rebuilds.</summary>
public partial class TextBoxElement : UiElement<Compose.Definitions.TextBox>, ITextDocumentNavigator
{
    private readonly UiComponentStyleState<TextBoxStyle> _appearance = new();
    private Lumyte.UI.Styling.TextStyle? _textStyle;
    private IUiTextLayoutProvider? _font;
    private TextDocument? _document;
    private string? _lastDeclaredText;
    private bool _textPending = true;
    private bool _sourceAdoptionRequested;
    private ulong _sourceRevision;
    private TextDocument? _layoutDocument;
    private IUiTextLayoutProvider? _layoutProvider;
    private Lumyte.UI.Styling.TextStyle? _layoutStyle;
    private UiTextLayout? _layout;
    private ulong _layoutRevision = ulong.MaxValue;
    private float _layoutWidth = float.NaN;
    private float _offset;
    private float _verticalOffset;
    private float _availableWidth = float.PositiveInfinity;
    private bool _focused;
    private Rect2D _textViewport;
    private Vector2 _textOrigin;

    /// <summary>Initializes a new instance of the <see cref="TextBoxElement"/> class.</summary>
    /// <param name="widget">The initial controlled editor configuration.</param>
    protected internal TextBoxElement(Compose.Definitions.TextBox widget)
        : base(widget)
    {
    }

    /// <summary>Gets the effective theme typography and inherited local overrides.</summary>
    public Lumyte.UI.Styling.TextStyle TextStyle
    {
        get
        {
            Lumyte.UI.Styling.UiTheme theme = ReadContext(Lumyte.UI.Styling.UiThemeContext.Theme, Lumyte.UI.Styling.StandardThemes.Light);
            return Lumyte.UI.Styling.TextStyle.Resolve(theme, ReadContext(Lumyte.UI.Styling.UiStyleContext.Style, Lumyte.UI.Styling.UiStyle.Empty, static (parent, local) => parent.Overlay(local)));
        }
    }

    /// <summary>Gets the inherited borrowed text service adopted by this element.</summary>
    public IUiTextLayoutProvider? Font => ReadContext(UiEditorTextContext.Font, null);

    /// <summary>Gets the implementation-owned editing document for low-level text integration.</summary>
    public TextDocument Document
    {
        get
        {
            if (_document is null)
            {
                _document = new(DeclaredText, acceptsReturn: AcceptsReturn);
                _lastDeclaredText = DeclaredText;
                _textPending = false;
            }

            return _document;
        }
    }

    /// <summary>Gets the current layout.</summary>
    public UiTextLayout? CurrentLayout => _layout;

    /// <summary>Gets the horizontal offset.</summary>
    public float HorizontalOffset => _offset;

    /// <summary>Gets a value indicating whether Enter inserts a line break.</summary>
    public virtual bool AcceptsReturn => false;

    /// <summary>Gets a value indicating whether clipboard export and diagnostic text inspection are forbidden.</summary>
    public virtual bool IsPassword => false;

    /// <inheritdoc/>
    public bool AllowsClipboardExport => !IsPassword;

    /// <summary>Gets the vertical viewport offset.</summary>
    public float VerticalOffset => _verticalOffset;

    /// <summary>Gets the inner text clip in local content coordinates, excluding theme insets.</summary>
    public Rect2D TextViewport => _textViewport;

    /// <summary>Gets the text-layout origin in local content coordinates, including alignment and scrolling.</summary>
    public Vector2 TextOrigin => _textOrigin;

    internal IUiTextInputHandler? InputHandler => UiTextInputScope.Resolve(Surface);

    internal float NavigationMaxWidth => AcceptsReturn ? _availableWidth : float.PositiveInfinity;

    internal bool SourceUpdatesBlocked { get; set; }

    internal ulong SourceRevision => _sourceRevision;

    internal bool RequiresSourceSessionEnd => _sourceAdoptionRequested;

    internal bool HasSourceValueChange => _sourceAdoptionRequested || ((_textPending || _lastDeclaredText != DeclaredText) && Document.NormalizeInput(DeclaredText) != Document.CaptureSnapshot().CommittedText);

    /// <summary>Gets a value indicating whether an explicit application adoption is awaiting safe source synchronization.</summary>
    protected bool ApplicationTextAdoptionPending => _sourceAdoptionRequested;

    /// <summary>Gets the application text adopted by this editor.</summary>
    protected virtual string DeclaredText => Widget.Text;

    /// <inheritdoc/>
    protected override bool RequiresHostValidation => true;

    /// <inheritdoc/>
    protected override bool PreservePointerGesture => true;

    /// <inheritdoc/>
    protected override bool PreserveRealization => InputHandler?.HasPendingSession(this) == true;

    /// <inheritdoc/>
    protected override bool CacheRetainedDrawing => GetType() == typeof(TextBoxElement);

    /// <inheritdoc/>
    protected override bool UsesDefaultRecordingOrder => GetType() == typeof(TextBoxElement) && GetChildren(Widget.BackgroundChildren).Count == 0;

    /// <inheritdoc/>
    protected override UiAutomationActions AutomationActions => UiAutomationActions.Focus | UiAutomationActions.Edit;

    /// <summary>Gets the shaping width for visual navigation.</summary>
    protected virtual float LayoutMaxWidth => float.PositiveInfinity;

    /// <summary>Navigate.</summary>
    /// <param name = "document">The document.</param>
    /// <param name = "direction">The direction.</param>
    /// <param name = "extend">The extend.</param>
    /// <returns>The operation result.</returns>
    public TextSelection Navigate(TextDocumentSnapshot document, TextNavigation direction, bool extend)
    {
        if (Font is null)
        {
            return document.Selection;
        }

        UiTextLayout layout = Font.CreateLayout(LayoutSnapshot(document), NavigationMaxWidth, TextStyle);
        var current = new UiTextCaret(document.Selection.Active, document.Selection.ActiveAffinity);
        UiTextCaret next = direction switch
        {
            TextNavigation.Previous => layout.MoveCaret(current, false),
            TextNavigation.Next => layout.MoveCaret(current, true),
            TextNavigation.Start => layout.CaretStops.FirstOrDefault(),
            TextNavigation.End => layout.CaretStops.LastOrDefault(),
            _ => throw new ArgumentOutOfRangeException(nameof(direction)),
        };
        if (IsPassword && next.Position > 0 && next.Position < document.Text.Length && char.IsLowSurrogate(document.Text[next.Position]))
        {
            next = next with { Position = direction == TextNavigation.Next ? next.Position + 1 : next.Position - 1 };
        }

        return new(extend ? document.Selection.Anchor : next.Position, next.Position, extend ? document.Selection.AnchorAffinity : next.Affinity, next.Affinity);
    }

    internal void NotifyTextChanged(UiTextChange change) => OnCommittedTextChanged(change);

    internal bool SynchronizeText()
    {
        TextDocument document = Document;
        if (SourceUpdatesBlocked)
        {
            return false;
        }

        if (!_textPending && !_sourceAdoptionRequested && _lastDeclaredText == DeclaredText)
        {
            return true;
        }

        string value = Document.NormalizeInput(DeclaredText);
        TextDocumentSnapshot snapshot = document.CaptureSnapshot();
        if (snapshot.CommittedText != value)
        {
            if (snapshot.Composition is not null)
            {
                return false;
            }

            int Clamp(int position)
            {
                int clamped = Math.Clamp(position, 0, value.Length);
                return clamped > 0 && clamped < value.Length && char.IsLowSurrogate(value[clamped]) ? clamped - 1 : clamped;
            }

            TextSelection selection = snapshot.Selection;
            if (!document.TryReplace(snapshot.Revision, new(0, snapshot.Text.Length), value, new(Clamp(selection.Anchor), Clamp(selection.Active), selection.AnchorAffinity, selection.ActiveAffinity), TextEditOrigin.Application))
            {
                return false;
            }

            _sourceRevision = document.CaptureSnapshot().Revision;
            DocumentChanged();
        }

        if (_sourceAdoptionRequested)
        {
            _sourceRevision = document.CaptureSnapshot().Revision;
        }

        _lastDeclaredText = DeclaredText;
        _textPending = false;
        _sourceAdoptionRequested = false;
        return true;
    }

    internal void DocumentChanged()
    {
        _layoutRevision = ulong.MaxValue;
        InvalidateDrawing();
        InvalidateLayout();
    }

    internal UiTextCaret HitCaret(Vector2 position)
    {
        UiTextCaret caret = _layout?.HitTest(position - _textOrigin) ?? default;
        if (IsPassword)
        {
            string text = Document.CaptureSnapshot().Text;
            if (caret.Position > 0 && caret.Position < text.Length && char.IsLowSurrogate(text[caret.Position]))
            {
                caret = caret with { Position = caret.Position - 1 };
            }
        }

        return caret;
    }

    internal void SetPointerSelection(Vector2 position, bool extend)
    {
        if (Document is null || _layout is null)
        {
            return;
        }

        TextDocumentSnapshot snapshot = Document.CaptureSnapshot();
        UiTextCaret caret = HitCaret(position);
        if (Document.TrySetSelection(snapshot.Revision, new(extend ? snapshot.Selection.Anchor : caret.Position, caret.Position, extend ? snapshot.Selection.AnchorAffinity : caret.Affinity, caret.Affinity), TextEditOrigin.Keyboard))
        {
            DocumentChanged();
        }
    }

    /// <summary>Transforms the snapshot before passing it to a drawing provider.</summary>
    /// <param name="snapshot">The private editing snapshot.</param>
    /// <returns>The snapshot safe for drawing.</returns>
    protected virtual TextDocumentSnapshot LayoutSnapshot(TextDocumentSnapshot snapshot) => snapshot;

    /// <summary>Observes a committed user edit before the application text callback.</summary>
    /// <param name="change">The coalesced edit.</param>
    protected virtual void OnCommittedTextChanged(UiTextChange change) => Widget.OnTextChanged?.Invoke(change);

    /// <summary>Replaces this editor's text without echoing it as a user edit.</summary>
    /// <param name="text">The normalized application text; composition must already have ended.</param>
    protected void ReplaceApplicationText(string text)
    {
        TextDocumentSnapshot snapshot = Document.CaptureSnapshot();
        if (Document.TryReplace(snapshot.Revision, new(0, snapshot.Text.Length), text, new(text.Length, text.Length), TextEditOrigin.Application))
        {
            _sourceRevision = Document.CaptureSnapshot().Revision;
            DocumentChanged();
        }
    }

    /// <summary>Queues adoption of the declared text even when its value matches the previous declaration.</summary>
    /// <remarks>Retires a connected session before changing its source text; equal current values acknowledge pending callbacks without ending input.</remarks>
    protected void RequestApplicationTextAdoption()
    {
        TextDocumentSnapshot snapshot = Document.CaptureSnapshot();
        _sourceRevision = snapshot.Revision;
        if (!_sourceAdoptionRequested && Document.NormalizeInput(DeclaredText) == snapshot.CommittedText)
        {
            return;
        }

        _sourceAdoptionRequested = true;
        _textPending = true;
        SourceUpdatesBlocked |= InputHandler?.HasPendingSession(this) == true;
        InvalidateLayout();
    }

    /// <inheritdoc/>
    protected override Action? PrepareUpdate(Compose.Definitions.TextBox next, UiElementUpdateContext context)
    {
        Action? appearance = _appearance.Prepare(context, next.Style, InvalidateAppearance);
        IUiTextLayoutProvider? font = context.ReadContext(UiEditorTextContext.Font, null);
        Lumyte.UI.Styling.UiTheme theme = context.ReadContext(Lumyte.UI.Styling.UiThemeContext.Theme, Lumyte.UI.Styling.StandardThemes.Light);
        var style = Lumyte.UI.Styling.TextStyle.Resolve(theme, context.ReadContext(Lumyte.UI.Styling.UiStyleContext.Style, Lumyte.UI.Styling.UiStyle.Empty, static (parent, local) => parent.Overlay(local)));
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
    protected override void OnEnabledEnvironmentChanged() => InvalidateDrawing();

    /// <inheritdoc/>
    protected override bool HostServicesChanged(Lumyte.UI.Widget previous, Lumyte.UI.Widget next)
    {
        var before = (Compose.Definitions.TextBox)previous;
        var after = (Compose.Definitions.TextBox)next;
        return before.IsReadOnly != after.IsReadOnly;
    }

    /// <inheritdoc/>
    protected override void ValidateRetainedDrawing()
    {
        if (_layoutRevision != Document.CaptureSnapshot().Revision || (!ReferenceEquals(Font, _layoutProvider) || _layoutStyle != TextStyle)
            || _textPending || _lastDeclaredText != DeclaredText)
        {
            InvalidateLayout();
        }
    }

    /// <inheritdoc/>
    protected override void OnWidgetUpdated(Compose.Definitions.TextBox previous) => _textPending = true;

    /// <summary>Layout Override.</summary>
    /// <param name = "constraints">The constraints.</param>
    /// <returns>The operation result.</returns>
    protected override Vector2 LayoutOverride(UiBoxConstraints constraints)
    {
        Vector2 size = LayoutEditor(constraints);
        foreach (UiElement child in GetChildren(Widget.BackgroundChildren))
        {
            LayoutChild(child, UiBoxConstraints.Tight(size));
            SetChildOffset(child, Vector2.Zero);
        }

        return size;
    }

    /// <summary>On Probe Pointer Down.</summary>
    /// <param name = "localPosition">The local position.</param>
    /// <returns>The operation result.</returns>
    protected override UiInputResult OnProbePointerDown(Vector2 localPosition) => UiInputResult.Handled;

    /// <inheritdoc/>
    protected override UiInputResult OnInput(in UiInputContext context)
    {
        if (context.Input is UiFocusChangedInput focus)
        {
            if (_focused != focus.IsFocused)
            {
                _focused = focus.IsFocused;
                InvalidateDrawing();
            }
        }

        if (AcceptsReturn && context.Input is UiWheelInput wheel && _layout is not null)
        {
            float horizontal = Math.Clamp(_offset + wheel.Delta.X, 0, MathF.Max(0, _layout.Size.X - _textViewport.Width));
            float vertical = Math.Clamp(_verticalOffset + wheel.Delta.Y, 0, MathF.Max(0, _layout.Size.Y - _textViewport.Height));
            if (horizontal == _offset && vertical == _verticalOffset)
            {
                return UiInputResult.Unhandled;
            }

            _offset = horizontal;
            _verticalOffset = vertical;
            UpdateTextOrigin();
            InvalidateDrawing();
            return UiInputResult.Handled;
        }

        if (InputHandler is { } handler)
        {
            return handler.HandleInput(this, context);
        }

        if (context.Input is UiPointerInput pointer)
        {
            if (pointer.Phase == UiPointerPhase.Down)
            {
                context.RequestFocus();
                context.CapturePointer();
                if (Document.CaptureSnapshot().Composition is null && context.PointerPosition is { } position)
                {
                    SetPointerSelection(position, false);
                }
            }
            else if (pointer.Phase == UiPointerPhase.Move && context.IsCaptured
                && Document.CaptureSnapshot().Composition is null && context.PointerPosition is { } position)
            {
                SetPointerSelection(position, true);
            }

            return UiInputResult.Handled;
        }

        return context.Input is UiKeyInput ? UiInputResult.Handled : UiInputResult.Unhandled;
    }

    /// <summary>On Pointer Capture Changed.</summary>
    /// <param name = "state">The state.</param>
    protected override void OnPointerCaptureChanged(UiPointerCaptureState state) => InputHandler?.OnPointerCaptureChanged(this, state);

    /// <inheritdoc/>
    protected override IEnumerable<UiElement> GetInputChildren() => Array.Empty<UiElement>();

    /// <inheritdoc/>
    protected override IEnumerable<UiElement> GetAutomationChildren() => Array.Empty<UiElement>();

    /// <inheritdoc/>
    protected override void RecordOverride(DrawingCanvas2D canvas)
    {
        canvas.Save();
        try
        {
            canvas.ClipRect(new(0, 0, ContentSize.X, ContentSize.Y));
            foreach (UiElement child in GetChildren(Widget.BackgroundChildren))
            {
                RecordChild(child, canvas);
            }
        }
        finally
        {
            canvas.Restore();
        }

        RecordSelf(canvas);
    }

    /// <summary>On Record.</summary>
    /// <param name = "canvas">The canvas.</param>
    protected override void OnRecord(DrawingCanvas2D canvas)
    {
        TextBoxStyle appearance = _appearance.Value;
        RecordChrome(canvas, appearance);
        if (_layout is null || Document is null)
        {
            return;
        }

        TextDocumentSnapshot snapshot = Document.CaptureSnapshot();
        if (_layout.DocumentRevision != snapshot.Revision)
        {
            throw new InvalidOperationException("Layout must be updated after editing before recording.");
        }

        canvas.ClipRect(_textViewport);
        canvas.Translate(_textOrigin);
        int start = Math.Min(snapshot.Selection.Anchor, snapshot.Selection.Active);
        int length = Math.Abs(snapshot.Selection.Active - snapshot.Selection.Anchor);
        foreach (Rect2D rect in _layout.GetRangeBounds(new(start, length)))
        {
            canvas.FillRect(rect, appearance.SelectionBackground!.Value);
        }

        if (snapshot.Composition is { } preedit)
        {
            foreach (TextCompositionSpan selected in preedit.Spans.Where(span => span.Selected))
            {
                foreach (Rect2D rect in _layout.GetRangeBounds(selected.Range))
                {
                    canvas.FillRect(rect, appearance.SelectionBackground!.Value);
                }
            }
        }

        canvas.DrawText(_layout.Drawing);
        if (snapshot.Composition is { } composition)
        {
            foreach (TextCompositionSpan span in composition.Spans)
            {
                if (span.Underline == TextUnderline.None)
                {
                    continue;
                }

                foreach (Rect2D rect in _layout.GetRangeBounds(span.Range))
                {
                    float height = span.Underline == TextUnderline.Thick ? 2 : 1;
                    float y = rect.Y + MathF.Max(0, rect.Height - height);
                    if (span.Underline == TextUnderline.Dotted)
                    {
                        float right = MathF.Min(rect.X + rect.Width, _offset + _textViewport.Width);
                        for (float x = MathF.Max(rect.X, _offset); x < right; x += 4)
                        {
                            canvas.FillRect(new(x, y, MathF.Min(2, right - x), height), appearance.CompositionUnderlineColor!.Value);
                        }
                    }
                    else
                    {
                        canvas.FillRect(new(rect.X, y, rect.Width, height), appearance.CompositionUnderlineColor!.Value);
                    }
                }
            }
        }

        if (_focused)
        {
            canvas.FillRect(_layout.GetCaretBounds(new(snapshot.Selection.Active, snapshot.Selection.ActiveAffinity)), appearance.CaretColor!.Value);
        }
    }

    private Vector2 LayoutEditor(UiBoxConstraints constraints)
    {
        float paddingX = _appearance.Value.ContentPaddingHorizontal ?? 0;
        float paddingY = _appearance.Value.ContentPaddingVertical ?? 0;
        _availableWidth = AcceptsReturn && float.IsFinite(LayoutMaxWidth) ? MathF.Max(0, constraints.MaxWidth - (2 * paddingX)) : LayoutMaxWidth;
        SynchronizeText();
        if (Document is null || Font is null)
        {
            if (_layout is not null)
            {
                _layout = null;
                InvalidateDrawing();
            }

            _layoutProvider = Font;
            _layoutStyle = TextStyle;
            _layoutRevision = Document?.CaptureSnapshot().Revision ?? 0;
            Vector2 emptySize = constraints.Constrain(new(2 * paddingX, 2 * paddingY));
            UpdateTextViewport(emptySize);
            return emptySize;
        }

        TextDocumentSnapshot snapshot = Document.CaptureSnapshot();
        float width = _availableWidth;
        if (_layout is null || _layoutRevision != snapshot.Revision || _layoutWidth != width || !ReferenceEquals(Document, _layoutDocument) || !ReferenceEquals(Font, _layoutProvider) || _layoutStyle != TextStyle)
        {
            UiTextLayout prepared = Font.CreateLayout(LayoutSnapshot(snapshot), width, TextStyle);
            if (prepared.DocumentRevision != snapshot.Revision)
            {
                throw new InvalidOperationException("The text layout does not match the document revision.");
            }

            _layout = prepared;
            _layoutDocument = Document;
            _layoutProvider = Font;
            _layoutStyle = TextStyle;
            _layoutRevision = snapshot.Revision;
            _layoutWidth = width;
            InvalidateDrawing();
        }

        float previousOffset = _offset;
        Vector2 size = constraints.Constrain(_layout.Size + new Vector2(2 * paddingX, 2 * paddingY));
        UpdateTextViewport(size);
        Vector2 textSize = new(_textViewport.Width, _textViewport.Height);
        Rect2D caret = _layout.GetCaretBounds(new(snapshot.Selection.Active, snapshot.Selection.ActiveAffinity));
        float right = caret.X + caret.Width;
        _offset = Math.Clamp(_offset, 0, MathF.Max(0, _layout.Size.X - textSize.X + 1));
        if (right - _offset > textSize.X)
        {
            _offset = MathF.Max(0, right - textSize.X);
        }
        else if (caret.X < _offset)
        {
            _offset = caret.X;
        }

        if (_offset != previousOffset)
        {
            InvalidateDrawing();
        }

        float oldVerticalOffset = _verticalOffset;
        _verticalOffset = Math.Clamp(_verticalOffset, 0, MathF.Max(0, _layout.Size.Y - textSize.Y));
        if (caret.Y + caret.Height - _verticalOffset > textSize.Y)
        {
            _verticalOffset = MathF.Max(0, caret.Y + caret.Height - textSize.Y);
        }
        else if (caret.Y < _verticalOffset)
        {
            _verticalOffset = caret.Y;
        }

        if (oldVerticalOffset != _verticalOffset)
        {
            InvalidateDrawing();
        }

        UpdateTextOrigin();
        return size;
    }

    private void InvalidateAppearance()
    {
        InvalidateLayout();
        InvalidateDrawing();
    }
}
