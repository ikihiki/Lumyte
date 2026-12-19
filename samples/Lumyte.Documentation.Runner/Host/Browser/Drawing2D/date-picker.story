using Lumyte.UI;
using static Lumyte.UI.CoreCompose;
using static Lumyte.UI.TextEditing.Compose;

return UiPreview.WithEditor(editor =>
    DatePicker(value: new System.DateOnly(2026, 12, 18), width: 208, height: 40, automationName: "日付", with: [Align.Center()]));
