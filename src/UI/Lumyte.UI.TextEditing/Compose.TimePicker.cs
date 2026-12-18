using Lumyte.Composition;

namespace Lumyte.UI.TextEditing;

/// <summary>Provides typed editor factories.</summary>
public static partial class Compose
{
    /// <summary>Contains passive editor declarations.</summary>
    public static partial class Definitions
    {
        /// <summary>A nullable controlled TimeOnly editor. Up and Down select one minute.</summary>
        [Composable(ExtensionsNamespace = "Lumyte.UI")]
        public partial class TimePicker : TextBox
        {
            /// <summary>Gets or sets the accepted value.</summary>
            [ComposeParameter]
            public TimeOnly? Value { get; set; }

            /// <summary>Gets or sets the inclusive minimum.</summary>
            [ComposeParameter]
            public TimeOnly Min { get; set; } = TimeOnly.MinValue;

            /// <summary>Gets or sets the inclusive maximum.</summary>
            [ComposeParameter]
            public TimeOnly Max { get; set; } = new(23, 59);

            /// <summary>Gets or sets the accepted value callback.</summary>
            [ComposeParameter]
            public Action<TimeOnly?>? OnChanged { get; set; }

            /// <summary>Gets or sets the Enter commit callback.</summary>
            [ComposeParameter]
            public Action<TimeOnly?>? OnCommitted { get; set; }

            /// <inheritdoc/>
            protected override UiElement CreateElement() => new TimePickerElement(this);

            /// <inheritdoc/>
            protected override void ValidateDeclaration(UiWidgetValidationContext context)
            {
                if (Min > Max || Min.Ticks % TimeSpan.TicksPerMinute != 0 || Max.Ticks % TimeSpan.TicksPerMinute != 0
                    || (Value is { } value && (value < Min || value > Max || value.Ticks % TimeSpan.TicksPerMinute != 0)))
                {
                    throw new ArgumentOutOfRangeException(nameof(Value));
                }
            }
        }
    }
}
