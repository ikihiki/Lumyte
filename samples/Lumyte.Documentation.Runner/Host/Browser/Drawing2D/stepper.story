using Lumyte.UI;
using Lumyte.UI.Controls;
using static Lumyte.UI.CoreCompose;
using static Lumyte.UI.Media.Compose;
using static Lumyte.UI.Controls.Compose;

return UiPreview.WithText(font =>
    Stepper(items: new[] { new NavigationItem("input", "Input"), new NavigationItem("review", "Review"), new NavigationItem("done", "Done") }, stepIndex: 1,
        stepTemplate: step => Text(value: (step.IsCompleted ? "Done " : step.IsCurrent ? "Now " : "") + step.Item.Label),
        width: 288, height: 28, with: [Align.Center()]));
