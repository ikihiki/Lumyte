using Lumyte.Composition;

namespace Lumyte.UI.Controls;

/// <summary>Provides typed control factories.</summary>
public static partial class Compose
{
    /// <summary>Contains passive declarations.</summary>
    public static partial class Definitions
    {
        /// <summary>Composes bounded navigation using ordinary input controls.</summary>
        [Composable(ExtensionsNamespace = "Lumyte.UI")]
        public partial class Pagination : Widget
        {
            /// <summary>Initializes a new instance of the <see cref="Pagination"/> class.</summary>
            public Pagination()
            {
                Role = UiRole.Group;
                ClipToBounds = true;
            }

            /// <summary>Gets or sets the nonnegative number of pages; zero represents an empty result.</summary>
            [ComposeParameter]
            public int PageCount { get; set; }

            /// <summary>Gets or sets the nonnegative declared zero-based page, clamped silently on adoption.</summary>
            [ComposeParameter]
            public int PageIndex { get; set; }

            /// <summary>Gets or sets the page-button window size, from 1 through 31.</summary>
            [ComposeParameter]
            public int VisiblePages { get; set; } = 7;

            /// <summary>Gets or sets fresh content for a zero-based page button.</summary>
            [ComposeParameter]
            public Func<int, Widget>? PageTemplate { get; set; }

            /// <summary>Gets or sets fresh content for the previous-page button.</summary>
            [ComposeParameter]
            public Func<Widget>? PreviousContent { get; set; }

            /// <summary>Gets or sets fresh content for the next-page button.</summary>
            [ComposeParameter]
            public Func<Widget>? NextContent { get; set; }

            /// <summary>Gets or sets the callback after an accepted user page change.</summary>
            [ComposeParameter]
            public Action<int>? OnPageChanged { get; set; }

            /// <inheritdoc/>
            protected override bool RebuildsChildren => true;

            /// <inheritdoc/>
            protected override UiElement CreateElement() => new PaginationElement(this);

            /// <inheritdoc/>
            protected override void ValidateDeclaration(UiWidgetValidationContext context) => PaginationElement.Validate(this);
        }
    }
}
