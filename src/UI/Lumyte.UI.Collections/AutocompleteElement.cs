using Lumyte.Input.Abstractions;
using Lumyte.TextEditing;
using Lumyte.UI.TextEditing;

namespace Lumyte.UI.Collections;

/// <summary>Owns a text input and one cancellable filtered suggestion popup.</summary>
/// <param name="widget">The declaration.</param>
public sealed class AutocompleteElement(Compose.Definitions.Autocomplete widget) : TextBoxElement(widget)
{
    private IDisposable? _popup;
    private long _generation;
    private string[] _matches = [];
    private int _active = -1;
    private string[] _candidates = [];
    private SuggestionListElement? _list;
    private bool _selecting;

    /// <summary>Gets a value indicating whether suggestions are open.</summary>
    public bool IsExpanded => _popup is not null;

    /// <summary>Gets a copied filtered candidate snapshot.</summary>
    public IReadOnlyList<string> Suggestions => Array.AsReadOnly((string[])_matches.Clone());

    private Compose.Definitions.Autocomplete Configuration => (Compose.Definitions.Autocomplete)Widget;

    /// <inheritdoc/>
    protected override void OnCommittedTextChanged(UiTextChange change)
    {
        Compose.Definitions.Autocomplete declaration = Configuration;
        if (Document.CaptureSnapshot().Composition is null)
        {
            Open(change.Text);
        }

        if (IsMounted && ReferenceEquals(declaration, Widget) && Document.CaptureSnapshot().Revision == change.Revision)
        {
            base.OnCommittedTextChanged(change);
        }
    }

    /// <inheritdoc/>
    protected override Action? PrepareUpdate(Lumyte.UI.TextEditing.Compose.Definitions.TextBox next, UiElementUpdateContext context)
    {
        Action? textUpdate = base.PrepareUpdate(next, context);
        if (ReferenceEquals(next, Widget))
        {
            return textUpdate;
        }

        string[] candidates = ((Compose.Definitions.Autocomplete)next).Candidates.ToArray();
        context.CancelInput();
        return () =>
        {
            textUpdate?.Invoke();
            Close();
            _candidates = candidates;
        };
    }

    /// <inheritdoc/>
    protected override void OnUnmounted() => Close();

    /// <inheritdoc/>
    protected override void OnMounted() => _candidates = Configuration.Candidates.ToArray();

    /// <inheritdoc/>
    protected override UiInputResult OnInput(in UiInputContext context)
    {
        if (context.IsFocused && !Widget.IsReadOnly && Document.CaptureSnapshot().Composition is null && context.Input is UiKeyInput { IsDown: true, Modifiers: UiModifiers.None } key)
        {
            if (key.Key == Key.Escape)
            {
                Close();
                return UiInputResult.Handled;
            }

            if (key.Key is Key.ArrowDown or Key.ArrowUp)
            {
                if (!IsExpanded)
                {
                    Open(Document.CaptureSnapshot().CommittedText);
                }
                else if (_matches.Length > 0)
                {
                    _active = (_active + (key.Key == Key.ArrowDown ? 1 : _matches.Length - 1)) % _matches.Length;
                    _list?.RefreshSelection();
                }

                return UiInputResult.Handled;
            }

            if (key.Key == Key.Enter && !key.IsRepeat && IsExpanded && _active >= 0)
            {
                Select(_generation, _matches[_active], TextEditOrigin.Keyboard);
                return UiInputResult.Handled;
            }
        }

        return base.OnInput(in context);
    }

    private void Open(string query)
    {
        Close();
        Compose.Definitions.Autocomplete declaration = Configuration;
        _matches = _candidates.Where(x => x.Contains(query, StringComparison.OrdinalIgnoreCase)).Distinct(StringComparer.Ordinal).Take(declaration.MaxSuggestions).ToArray();
        _active = _matches.Length == 0 ? -1 : 0;
        if (!IsMounted || _matches.Length == 0)
        {
            return;
        }

        long generation = _generation;
        string[] matches = _matches;
        IDisposable request = declaration.PopupHost!.Open(
            this,
            declaration.PopupSize,
            () => new SuggestionList(element =>
            {
                if (generation == _generation)
                {
                    _list = element;
                }
            })
            {
                Items = matches,
                KeySelector = x => "candidate:" + x,
                ItemTemplate = declaration.ItemTemplate,
                Height = declaration.PopupSize.Y,
                SelectedKey = "candidate:" + matches[0],
                SelectionValue = () => generation != _generation || _active < 0 ? null : "candidate:" + matches[_active],
                ItemInvoked = value => Select(generation, value["candidate:".Length..]),
            },
            () =>
        {
            if (generation == _generation)
            {
                _popup = null;
                _list = null;
                ++_generation;
            }
        });
        if (generation == _generation && IsMounted && ReferenceEquals(declaration, Widget))
        {
            _popup = request;
        }
        else
        {
            request.Dispose();
        }
    }

    private void Select(long generation, string value, TextEditOrigin origin = TextEditOrigin.Platform)
    {
        if (_selecting || !IsMounted || Widget.IsReadOnly || Document.CaptureSnapshot().Composition is not null || generation != _generation || !_matches.Contains(value, StringComparer.Ordinal))
        {
            return;
        }

        _selecting = true;
        try
        {
            Compose.Definitions.Autocomplete declaration = Configuration;
            Close();
            long closedGeneration = _generation;
            if (!IsMounted || !ReferenceEquals(declaration, Widget))
            {
                return;
            }

            string accepted = Document.NormalizeInput(value);
            if (!TextEditingCommands.ReplaceAll(Document, accepted, origin))
            {
                return;
            }

            // Adopt the accepted revision to suppress a later input-connection echo.
            ReplaceApplicationText(accepted);
            ulong revision = Document.CaptureSnapshot().Revision;
            base.OnCommittedTextChanged(new(accepted, revision, origin));
            if (IsMounted && ReferenceEquals(declaration, Widget) && Document.CaptureSnapshot().Revision == revision && closedGeneration == _generation)
            {
                declaration.OnSelected?.Invoke(value);
            }
        }
        finally
        {
            _selecting = false;
        }
    }

    private void Close()
    {
        ++_generation;
        IDisposable? popup = _popup;
        _popup = null;
        _list = null;
        popup?.Dispose();
    }

    private sealed class SuggestionList(Action<SuggestionListElement> adopt) : Compose.Definitions.ListBox<string>
    {
        /// <inheritdoc/>
        protected override UiElement CreateElement()
        {
            var element = new SuggestionListElement(this);
            adopt(element);
            return element;
        }
    }

    private sealed class SuggestionListElement(Compose.Definitions.ListBox<string> declaration) : ListBoxElement<string>(declaration)
    {
        /// <summary>Publishes shared selection changes to the popup surface.</summary>
        public void RefreshSelection()
        {
            InvalidateDrawing();
            InvalidateLayout();
            InvalidateInput();
        }
    }
}
