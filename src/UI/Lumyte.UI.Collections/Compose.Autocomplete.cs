using System.Numerics;
using Lumyte.Composition;
using Widget = Lumyte.UI.Compose.Definitions.Widget;

namespace Lumyte.UI.Collections;

/// <summary>Provides typed collection factories.</summary>
public static partial class Compose
{
    /// <summary>Contains passive collection declarations.</summary>
    public static partial class Definitions
    {
        /// <summary>An editable string selector with ordinal case-insensitive substring filtering.</summary>
        [Composable]
        public partial class Autocomplete : Lumyte.UI.TextEditing.Compose.Definitions.TextBox
        {
            /// <summary>Gets or sets the finite source candidates.</summary>
            [ComposeParameter]
            public IReadOnlyList<string> Candidates { get; set; } = Array.Empty<string>();

            /// <summary>Gets or sets the borrowed popup host.</summary>
            [ComposeParameter]
            public ICollectionPopupHost? PopupHost { get; set; }

            /// <summary>Gets or sets fresh candidate content.</summary>
            [ComposeParameter]
            public Func<string, Widget>? ItemTemplate { get; set; }

            /// <summary>Gets or sets the maximum realized matches.</summary>
            [ComposeParameter]
            public int MaxSuggestions { get; set; } = 20;

            /// <summary>Gets or sets the positive popup size.</summary>
            [ComposeParameter]
            public Vector2 PopupSize { get; set; } = new(240, 160);

            /// <summary>Gets or sets the accepted candidate callback.</summary>
            [ComposeParameter]
            public Action<string>? OnSelected { get; set; }

            /// <inheritdoc/>
            protected override UiElement CreateElement() => new AutocompleteElement(this);

            /// <inheritdoc/>
            protected override void ValidateDeclaration(UiWidgetValidationContext context)
            {
                ArgumentNullException.ThrowIfNull(Candidates);
                ArgumentNullException.ThrowIfNull(PopupHost);
                ArgumentNullException.ThrowIfNull(ItemTemplate);
                if (MaxSuggestions <= 0 || !float.IsFinite(PopupSize.X) || !float.IsFinite(PopupSize.Y) || PopupSize.X <= 0 || PopupSize.Y <= 0 || Candidates.Any(x => x is null))
                {
                    throw new ArgumentOutOfRangeException(nameof(MaxSuggestions));
                }
            }
        }
    }
}
