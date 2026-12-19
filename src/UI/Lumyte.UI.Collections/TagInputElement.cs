using System.Numerics;
using Lumyte.TextEditing;
using TagWidget = Lumyte.UI.Collections.Compose.Definitions.TagInput;

namespace Lumyte.UI.Collections;

/// <summary>Owns adopted tags and the editing draft for one mounted input.</summary>
/// <param name="widget">The passive input configuration.</param>
public sealed class TagInputElement(TagWidget widget) : UiElement<TagWidget>(widget)
{
    private string[] _tags = widget.Tags.ToArray();
    private string _draft = string.Empty;

    /// <summary>Gets a detached read-only snapshot of accepted tags.</summary>
    public IReadOnlyList<string> Tags => Array.AsReadOnly((string[])_tags.Clone());

    internal static void Validate(TagWidget declaration)
    {
        ArgumentNullException.ThrowIfNull(declaration.Tags);
        ArgumentNullException.ThrowIfNull(declaration.TagTemplate);
        ArgumentNullException.ThrowIfNull(declaration.AddContent);
        if (declaration.MaxTags is < 1 or > 1024 || declaration.Tags.Count > declaration.MaxTags
            || declaration.Tags.Any(value => string.IsNullOrWhiteSpace(value) || value != TextDocument.Normalize(value).Trim())
            || declaration.Tags.Distinct(StringComparer.Ordinal).Count() != declaration.Tags.Count)
        {
            throw new ArgumentOutOfRangeException(nameof(declaration));
        }
    }

    /// <inheritdoc/>
    protected override UiElementContent? BuildContent(Widget next, UiElementBuildContext context)
    {
        var declaration = (TagWidget)next;
        Validate(declaration);
        string[] tags = ReferenceEquals(next, Widget) ? _tags : declaration.Tags.ToArray();
        string draft = ReferenceEquals(next, Widget) ? _draft : string.Empty;
        Widget[] chips = tags.Select(tag => (Widget)Controls.Compose.Button(key: "tag:" + tag, height: 24, automationName: "Remove " + tag, isEnabled: !declaration.IsReadOnly, onClick: () => Remove(declaration, tag))[declaration.TagTemplate!(tag)]).ToArray();
        var editor = new MediumTextEditor
        {
            Key = "draft",
            Owner = declaration,
            Text = draft,
            Height = 28,
            Style = declaration.EditorStyle,
            IsReadOnly = declaration.IsReadOnly,
            AutomationName = "New tag",
            OnTextChanged = change =>
            {
                if (Current(declaration))
                {
                    _draft = change.Text;
                }
            },
            Submitted = value => Add(declaration, value),
            EmptyBackspace = _ =>
            {
                if (_tags.Length != 0)
                {
                    Remove(declaration, _tags[^1]);
                }
            },
        };
        Widget chipPanel = CoreCompose.Wrap(spacing: 4, runSpacing: 4)[chips];
        Widget inputRow = CoreCompose.Flex(orientation: UiOrientation.Horizontal, spacing: 4)[
            CoreCompose.Panel(with: [CoreCompose.Flex.Expanded()])[editor],
            Controls.Compose.Button(key: "add", width: 40, height: 28, automationName: "Add tag", isEnabled: !declaration.IsReadOnly, onClick: () => Add(declaration, MediumTextEditorElement.Find(this)))[declaration.AddContent!()]];
        return new UiElementContent(CoreCompose.Stack(spacing: 4)[chipPanel, inputRow]);
    }

    /// <inheritdoc/>
    protected override Action? PrepareUpdate(TagWidget next, UiElementUpdateContext context)
    {
        Validate(next);
        if (ReferenceEquals(next, Widget))
        {
            return null;
        }

        string[] tags = next.Tags.ToArray();
        return () =>
        {
            _tags = tags;
            _draft = string.Empty;
        };
    }

    /// <inheritdoc/>
    protected override Vector2 LayoutOverride(UiBoxConstraints constraints)
    {
        float width = constraints.HasBoundedWidth ? constraints.MaxWidth : 280;
        Vector2 size = LayoutChild(Children[0], new(width, width, 0, constraints.MaxHeight));
        SetChildOffset(Children[0], Vector2.Zero);
        return constraints.Constrain(size);
    }

    private bool Current(TagWidget declaration) => IsMounted && ReferenceEquals(Widget, declaration);

    private void Add(TagWidget declaration, MediumTextEditorElement? editor)
    {
        if (!Current(declaration) || declaration.IsReadOnly || editor?.Document.CaptureSnapshot() is not { Composition: null } snapshot)
        {
            return;
        }

        string tag = TextDocument.Normalize(snapshot.CommittedText).Trim();
        if (tag.Length == 0 || _tags.Length >= declaration.MaxTags || _tags.Contains(tag, StringComparer.Ordinal))
        {
            return;
        }

        _tags = [.. _tags, tag];
        editor.SetText(string.Empty);
        if (Current(declaration))
        {
            _draft = string.Empty;
            InvalidateContent();
            declaration.OnTagsChanged?.Invoke(Tags);
        }
    }

    private void Remove(TagWidget declaration, string tag)
    {
        if (!Current(declaration) || declaration.IsReadOnly || !_tags.Contains(tag, StringComparer.Ordinal))
        {
            return;
        }

        _tags = _tags.Where(value => value != tag).ToArray();
        InvalidateContent();
        declaration.OnTagsChanged?.Invoke(Tags);
    }
}
