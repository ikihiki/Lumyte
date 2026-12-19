using Lumyte.Composition;
using Lumyte.UI.TextEditing;

namespace Lumyte.UI.Collections;

/// <summary>Typed collection and input composition factories.</summary>
public static partial class Compose
{
    /// <summary>Passive declarations.</summary>
    public static partial class Definitions
    {
        /// <summary>A search editor composed with explicit search and clear buttons.</summary>
        [Composable(ExtensionsNamespace = "Lumyte.UI")]
        public partial class SearchBox : Widget
        {
            /// <summary>Initializes a new instance of the <see cref="SearchBox"/> class.</summary>
            public SearchBox()
            {
                Role = UiRole.Group;
                ClipToBounds = true;
            }

            /// <summary>Gets or sets the initial single-line query, adopted silently on replacement.</summary>
            [ComposeParameter]
            public string Query { get; set; } = string.Empty;

            /// <summary>Gets or sets fresh content for the search button.</summary>
            [ComposeParameter]
            public Func<Widget>? SearchContent { get; set; }

            /// <summary>Gets or sets fresh content for the clear button.</summary>
            [ComposeParameter]
            public Func<Widget>? ClearContent { get; set; }

            /// <summary>Gets or sets a value indicating whether query edits and clearing are disabled.</summary>
            [ComposeParameter]
            public bool IsReadOnly { get; set; }

            /// <summary>Gets or sets appearance overrides for the input editor.</summary>
            [ComposeParameter]
            public TextBoxStyle? EditorStyle { get; set; }

            /// <summary>Gets or sets the callback after an accepted query edit.</summary>
            [ComposeParameter]
            public Action<string>? OnQueryChanged { get; set; }

            /// <summary>Gets or sets the callback for explicit Enter or button submission.</summary>
            [ComposeParameter]
            public Action<string>? OnSearch { get; set; }

            /// <inheritdoc/>
            protected override bool RebuildsChildren => true;

            /// <inheritdoc/>
            protected override UiElement CreateElement() => new SearchBoxElement(this);

            /// <inheritdoc/>
            protected override void ValidateDeclaration(UiWidgetValidationContext context)
            {
                ArgumentNullException.ThrowIfNull(Query);
                ArgumentNullException.ThrowIfNull(SearchContent);
                ArgumentNullException.ThrowIfNull(ClearContent);
            }
        }
    }
}
