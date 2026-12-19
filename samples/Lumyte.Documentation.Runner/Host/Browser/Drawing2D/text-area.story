using Lumyte.UI;
using static Lumyte.UI.CoreCompose;
using static Lumyte.UI.TextEditing.Compose;

return UiPreview.WithEditor(editor =>
    TextArea(text: "こんにちは\n複数行の入力", width: 240, height: 112, automationName: "メモ", with: [Align.Center()]));
