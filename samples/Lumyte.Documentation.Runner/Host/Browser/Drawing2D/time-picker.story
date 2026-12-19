using Lumyte.UI;
using static Lumyte.UI.CoreCompose;
using static Lumyte.UI.TextEditing.Compose;

return UiPreview.WithEditor(editor =>
    TimePicker(value: new System.TimeOnly(9, 30), width: 208, height: 40, automationName: "時刻", with: [Align.Center()]));
