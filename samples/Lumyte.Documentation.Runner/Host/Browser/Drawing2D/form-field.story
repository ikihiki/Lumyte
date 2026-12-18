using Lumyte.UI;
using static Lumyte.UI.CoreCompose;
using static Lumyte.UI.Controls.Compose;
using static Lumyte.UI.TextEditing.Compose;
using static Lumyte.UI.Media.Compose;

return UiPreview.WithEditorPopup((host, font) =>
    FormField(width: 240, height: 128, with: [Align.Center()])[
        FormField.Label()[Lumyte.UI.Media.UiTextContext.Provide(font, Text(value: "名前"))],
        FormField.Editor()[TextBox(text: "青木", width: 240, height: 40, automationName: "名前")],
        FormField.Validation()[ValidationMessage()[Lumyte.UI.Media.UiTextContext.Provide(font, Text(value: "入力済み"))]]
    ]);
