using Lumyte.UI;
using static Lumyte.UI.CoreCompose;
using static Lumyte.UI.Controls.Compose;
using static Lumyte.UI.Media.Compose;

return UiPreview.WithText(font =>
    ValidationMessage(width: 240, height: 40, with: [Align.Center()])[
        Text(value: "名前を入力してください", with: [Align.Center()])]);
