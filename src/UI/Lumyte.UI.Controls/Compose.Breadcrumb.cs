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
        public partial class Breadcrumb : Widget
        {
            /// <summary>Initializes a new instance of the <see cref="Breadcrumb"/> class.</summary>
            public Breadcrumb()
            {
                Role = UiRole.Group;
                ClipToBounds = true;
            }

            /// <summary>Gets or sets the copied ordered path, at most 128 entries with unique nonempty keys.</summary>
            [ComposeParameter]
            public IReadOnlyList<NavigationItem> Items { get; set; } = Array.Empty<NavigationItem>();

            /// <summary>Gets or sets fresh content for each path entry.</summary>
            [ComposeParameter]
            public Func<NavigationItem, Widget>? ItemTemplate { get; set; }

            /// <summary>Gets or sets the requested ancestor key; the current last entry never navigates.</summary>
            [ComposeParameter]
            public Action<string>? OnNavigate { get; set; }

            /// <inheritdoc/>
            protected override bool RebuildsChildren => true;

            /// <inheritdoc/>
            protected override UiElement CreateElement() => new BreadcrumbElement(this);

            /// <inheritdoc/>
            protected override void ValidateDeclaration(UiWidgetValidationContext context) => BreadcrumbElement.Validate(this);
        }
    }
}
