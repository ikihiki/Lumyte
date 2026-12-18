using Lumyte.UI;
using static Lumyte.UI.CoreCompose;
using static Lumyte.UI.TextEditing.Compose;

return UiPreview.WithEditor(editor =>
    PasswordBox(text: "secret123", width: 208, height: 40, automationName: "パスワード", with: [Align.Center()]));
