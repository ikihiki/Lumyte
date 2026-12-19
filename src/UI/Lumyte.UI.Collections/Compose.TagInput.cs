using Lumyte.Composition;
using Lumyte.UI.TextEditing;

namespace Lumyte.UI.Collections;

/// <summary>Typed collection and input composition factories.</summary>
public static partial class Compose
{
    /// <summary>Passive declarations.</summary>
    public static partial class Definitions
    {
        /// <summary>A finite, ordered set of removable tags with an ordinary text draft.</summary>
        [Composable(ExtensionsNamespace = "Lumyte.UI")]
        public partial class TagInput : Widget
        {
            /// <summary>Initializes a new instance of the <see cref="TagInput"/> class.</summary>
            public TagInput()
            {
                Role = UiRole.Group;
                ClipToBounds = true;
            }

            /// <summary>Gets or sets the tags copied at adoption; values must be trimmed, nonempty, and ordinal-unique.</summary>
            [ComposeParameter]
            public IReadOnlyList<string> Tags { get; set; } = Array.Empty<string>();

            /// <summary>Gets or sets fresh label content for each removable tag button.</summary>
            [ComposeParameter]
            public Func<string, Widget>? TagTemplate { get; set; }

            /// <summary>Gets or sets fresh content for the add button.</summary>
            [ComposeParameter]
            public Func<Widget>? AddContent { get; set; }

            /// <summary>Gets or sets the positive finite tag limit, at most 1024.</summary>
            [ComposeParameter]
            public int MaxTags { get; set; } = 32;

            /// <summary>Gets or sets a value indicating whether tag and draft edits are disabled.</summary>
            [ComposeParameter]
            public bool IsReadOnly { get; set; }

            /// <summary>Gets or sets optional editor appearance overrides.</summary>
            [ComposeParameter]
            public TextBoxStyle? EditorStyle { get; set; }

            /// <summary>Gets or sets the callback after an accepted tag addition or removal.</summary>
            [ComposeParameter]
            public Action<IReadOnlyList<string>>? OnTagsChanged { get; set; }

            /// <inheritdoc/>
            protected override bool RebuildsChildren => true;

            /// <inheritdoc/>
            protected override UiElement CreateElement() => new TagInputElement(this);

            /// <inheritdoc/>
            protected override void ValidateDeclaration(UiWidgetValidationContext context) => TagInputElement.Validate(this);
        }
    }
}
