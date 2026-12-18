using Lumyte.Composition;

namespace Lumyte.UI.TextEditing;

/// <summary>Provides typed editor factories.</summary>
public static partial class Compose
{
    /// <summary>Contains passive editor declarations.</summary>
    public static partial class Definitions
    {
        /// <summary>A nullable controlled DateOnly editor. Up and Down select one day.</summary>
        [Composable(ExtensionsNamespace = "Lumyte.UI")]
        public partial class DatePicker : TextBox
        {
            /// <summary>Gets or sets the accepted value.</summary>
            [ComposeParameter]
            public DateOnly? Value { get; set; }

            /// <summary>Gets or sets the inclusive minimum.</summary>
            [ComposeParameter]
            public DateOnly Min { get; set; } = DateOnly.MinValue;

            /// <summary>Gets or sets the inclusive maximum.</summary>
            [ComposeParameter]
            public DateOnly Max { get; set; } = DateOnly.MaxValue;

            /// <summary>Gets or sets the accepted value callback.</summary>
            [ComposeParameter]
            public Action<DateOnly?>? OnChanged { get; set; }

            /// <summary>Gets or sets the Enter commit callback.</summary>
            [ComposeParameter]
            public Action<DateOnly?>? OnCommitted { get; set; }

            /// <inheritdoc/>
            protected override UiElement CreateElement() => new DatePickerElement(this);

            /// <inheritdoc/>
            protected override void ValidateDeclaration(UiWidgetValidationContext context)
            {
                if (Min > Max || (Value is { } value && (value < Min || value > Max)))
                {
                    throw new ArgumentOutOfRangeException(nameof(Value));
                }
            }
        }
    }
}
