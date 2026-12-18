using Lumyte.Composition;

namespace Lumyte.UI.Controls;

/// <summary>Provides typed control factories.</summary>
public static partial class Compose
{
    /// <summary>Contains passive declarations.</summary>
    public static partial class Definitions
    {
        /// <summary>Associates an explicit label and editor without mutating either declaration.</summary>
        [Composable(ExtensionsNamespace = "Lumyte.UI")]
        public partial class FormField : Widget
        {
            /// <summary>Initializes a new instance of the <see cref="FormField"/> class.</summary>
            public FormField()
            {
                Role = UiRole.Group;
                Children = CreateChildren(0);
                LabelChildren = CreateChildren(1);
                EditorChildren = CreateChildren(1);
                ValidationChildren = CreateChildren(1);
            }

            /// <summary>Gets the empty ordinary slot.</summary>
            [ComposeContent]
            public WidgetChildren Children { get; }

            /// <summary>Gets the single label slot.</summary>
            public WidgetChildren LabelChildren { get; }

            /// <summary>Gets the single editor slot.</summary>
            public WidgetChildren EditorChildren { get; }

            /// <summary>Gets optional validation content.</summary>
            public WidgetChildren ValidationChildren { get; }

            /// <summary>Gets or sets a value indicating whether application validation failed.</summary>
            [ComposeParameter]
            public bool IsInvalid { get; set; }

            /// <inheritdoc/>
            protected override UiElement CreateElement() => new FormFieldElement(this);

            /// <inheritdoc/>
            protected override void ValidateDeclaration(UiWidgetValidationContext context)
            {
                if (context.GetSlotChildren(LabelChildren).Count != 1 || context.GetSlotChildren(EditorChildren).Count != 1)
                {
                    throw new InvalidOperationException("FormField requires exactly one label and one editor.");
                }
            }

            [ComposeSlot]
            private static void Label(FormField target, Widget[] children) => target.LabelChildren.Initialize(children);

            [ComposeSlot]
            private static void Editor(FormField target, Widget[] children) => target.EditorChildren.Initialize(children);

            [ComposeSlot]
            private static void Validation(FormField target, Widget[] children) => target.ValidationChildren.Initialize(children);
        }

        /// <summary>Application supplied validation content; does not run validation or announce globally.</summary>
        [Composable(ExtensionsNamespace = "Lumyte.UI")]
        public partial class ValidationMessage : Lumyte.UI.CoreCompose.Definitions.Panel
        {
            /// <summary>Initializes a new instance of the <see cref="ValidationMessage"/> class.</summary>
            public ValidationMessage()
            {
                Role = UiRole.Group;
            }

            /// <inheritdoc/>
            protected override UiElement CreateElement() => new ContentSectionsElement(this);
        }
    }
}
