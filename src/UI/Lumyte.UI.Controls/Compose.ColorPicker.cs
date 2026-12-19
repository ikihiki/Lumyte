using Lumyte.Composition;
using Lumyte.Mathematics.Colors;

namespace Lumyte.UI.Controls;

/// <summary>Provides typed control factories.</summary>
public static partial class Compose
{
    /// <summary>Contains passive declarations.</summary>
    public static partial class Definitions
    {
        /// <summary>Edits unit straight-alpha sRGB using retained channel sliders.</summary>
        [Composable(ExtensionsNamespace = "Lumyte.UI")]
        public partial class ColorPicker : Widget
        {
            /// <summary>Initializes a new instance of the <see cref="ColorPicker"/> class.</summary>
            public ColorPicker()
            {
                Role = UiRole.Group;
                ClipToBounds = true;
            }

            /// <summary>Gets or sets the declared unit straight-alpha sRGB color, adopted silently.</summary>
            [ComposeParameter]
            public SRgba<float> Value { get; set; } = new(0, 0, 0, 1);

            /// <summary>Gets or sets a value indicating whether alpha can be edited; hiding it preserves alpha.</summary>
            [ComposeParameter]
            public bool ShowAlpha { get; set; } = true;

            /// <summary>Gets or sets the finite channel step in (0, 1].</summary>
            [ComposeParameter]
            public double Step { get; set; } = 1.0 / 255;

            /// <summary>Gets or sets optional appearance overrides for all channel sliders.</summary>
            [ComposeParameter]
            public SliderStyle? ChannelStyle { get; set; }

            /// <summary>Gets or sets the callback after an accepted user color change.</summary>
            [ComposeParameter]
            public Action<SRgba<float>>? OnChanged { get; set; }

            /// <summary>Gets or sets the callback after a completed channel gesture, including unchanged gestures.</summary>
            [ComposeParameter]
            public Action<SRgba<float>>? OnCommitted { get; set; }

            /// <inheritdoc/>
            protected override bool RebuildsChildren => true;

            /// <inheritdoc/>
            protected override UiElement CreateElement() => new ColorPickerElement(this);

            /// <inheritdoc/>
            protected override void ValidateDeclaration(UiWidgetValidationContext context) => ColorPickerElement.Validate(this);
        }
    }
}
