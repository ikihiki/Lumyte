using Xunit;
using static Lumyte.UI.Controls.Compose;
using static Lumyte.UI.CoreCompose;
using ControlCompose = Lumyte.UI.Controls.Compose;

namespace Lumyte.UI.Controls.Tests;

/// <summary>Tests accepted relationships rather than visual stacking alone.</summary>
public sealed class FormFieldTests
{
    /// <summary>Checks editor, label and error identities survive snapshot detachment.</summary>
    [Fact]
    public void CapturesExplicitRelationships()
    {
        using var surface = new UiSurface(ControlCompose.FormField(isInvalid: true)[
            ControlCompose.FormField.Label()[SizedBox()],
            ControlCompose.FormField.Editor()[Button()],
            ControlCompose.FormField.Validation()[ControlCompose.ValidationMessage()[SizedBox()]]]);
        surface.SetViewport(new(200, 100));
        surface.UpdateLayout();
        UiFormFieldState? field = surface.CaptureAutomationSnapshot().Nodes[0].FormField;
        Assert.NotNull(field);
        Assert.True(field.IsInvalid);
        Assert.NotEqual(field.Label, field.Editor);
        Assert.NotNull(field.Validation);
    }

    /// <summary>Checks incomplete declarations fail before publication.</summary>
    [Fact]
    public void RequiresLabelAndEditor() => Assert.Throws<InvalidOperationException>(() => new UiSurface(ControlCompose.FormField()));

    /// <summary>Checks rejected updates preserve accepted IDs and validation state.</summary>
    [Fact]
    public void RejectedUpdatePreservesRelationships()
    {
        using var surface = new UiSurface(ControlCompose.FormField()[ControlCompose.FormField.Label()[SizedBox()], ControlCompose.FormField.Editor()[Button()]]);
        surface.SetViewport(new(200, 100));
        surface.UpdateLayout();
        UiFormFieldState? before = surface.CaptureAutomationSnapshot().Nodes[0].FormField;
        Assert.Throws<InvalidOperationException>(() =>
        {
            surface.Rebuild(ControlCompose.FormField(isInvalid: true)[ControlCompose.FormField.Label()[SizedBox()], ControlCompose.FormField.Editor()[Array.Empty<Lumyte.UI.Widget>()]]);
            surface.UpdateLayout();
        });
        Assert.False(((ControlCompose.Definitions.FormField)surface.RootElement.Widget).IsInvalid);
        surface.Rebuild(ControlCompose.FormField()[ControlCompose.FormField.Label()[SizedBox()], ControlCompose.FormField.Editor()[Button()]]);
        Assert.Equal(before, surface.CaptureAutomationSnapshot().Nodes[0].FormField);
    }
}
