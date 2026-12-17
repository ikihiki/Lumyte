using Lumyte.UI;
using Lumyte.UI.Controls;
using static Lumyte.UI.CoreCompose;
using static Lumyte.UI.Controls.Compose;
using static Lumyte.UI.Media.Compose;

return UiPreview.WithLabels((light, dark) =>
    DialogContent(width: 232, height: 96, with: [Align.Center()])[
        DialogContent.Header()[Lumyte.UI.Media.UiTextContext.Provide(dark, Text(value: Story.Text("heading", "確認")))],
        DialogContent.Content()[Lumyte.UI.Media.UiTextContext.Provide(dark, Text(value: Story.Text("body", "下書きを削除しますか？")))],
        DialogContent.Actions()[Button(width: 88, height: 32)[
            Lumyte.UI.Media.UiTextContext.Provide(dark, Text(value: "削除", with: [Align.Center()]))]]
    ]);
