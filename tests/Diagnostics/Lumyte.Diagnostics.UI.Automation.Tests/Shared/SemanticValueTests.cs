using Lumyte.UI;
using Widget = Lumyte.UI.Compose.Definitions.Widget;

namespace Lumyte.Diagnostics.UI.Automation.Tests;

/// <summary>Checks read-only media semantics through runtime mapping and the typed wire client.</summary>
public sealed partial class SemanticValueTests
{
    private sealed class SemanticWidget : Widget
    {
        internal UiAutomationActions Actions { get; init; }

        internal bool? Checked { get; init; }

        internal bool? Selected { get; init; }

        internal UiAutomationId? Group { get; init; }

        internal string? Option { get; init; }

        internal string? Selection { get; init; }

        internal double? Value { get; init; }

        internal bool Indeterminate { get; init; }

        protected override UiElement CreateElement() => new SemanticElement(this);
    }

    private sealed class SemanticElement(SemanticWidget widget) : UiElement<SemanticWidget>(widget)
    {
        protected override UiAutomationActions AutomationActions => Widget.Actions;

        protected override bool? AutomationChecked => Widget.Checked;

        protected override bool? AutomationSelected => Widget.Selected;

        protected override UiAutomationId? AutomationSelectionGroup => Widget.Group;

        protected override string? AutomationOptionKey => Widget.Option;

        protected override string? AutomationSelectedKey => Widget.Selection;

        protected override double? AutomationValue => Widget.Value;

        protected override bool IsAutomationIndeterminate => Widget.Indeterminate;
    }
}
