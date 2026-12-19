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
        public partial class Stepper : Widget
        {
            /// <summary>Initializes a new instance of the <see cref="Stepper"/> class.</summary>
            public Stepper()
            {
                Role = UiRole.Group;
                ClipToBounds = true;
            }

            /// <summary>Gets or sets the copied ordered steps, at most 128 entries with ordinal-unique keys.</summary>
            [ComposeParameter]
            public IReadOnlyList<NavigationItem> Items { get; set; } = Array.Empty<NavigationItem>();

            /// <summary>Gets or sets the nonnegative declared zero-based step, clamped silently on adoption.</summary>
            [ComposeParameter]
            public int StepIndex { get; set; }

            /// <summary>Gets or sets a value indicating whether later steps may be chosen without application intervention.</summary>
            [ComposeParameter]
            public bool AllowFutureNavigation { get; set; } = true;

            /// <summary>Gets or sets a value indicating whether all step navigation is disabled.</summary>
            [ComposeParameter]
            public bool IsReadOnly { get; set; }

            /// <summary>Gets or sets fresh content describing current and preceding steps.</summary>
            [ComposeParameter]
            public Func<StepContext, Widget>? StepTemplate { get; set; }

            /// <summary>Gets or sets the callback after an accepted user step change.</summary>
            [ComposeParameter]
            public Action<int>? OnStepChanged { get; set; }

            /// <inheritdoc/>
            protected override bool RebuildsChildren => true;

            /// <inheritdoc/>
            protected override UiElement CreateElement() => new StepperElement(this);

            /// <inheritdoc/>
            protected override void ValidateDeclaration(UiWidgetValidationContext context) => StepperElement.Validate(this);
        }
    }
}
