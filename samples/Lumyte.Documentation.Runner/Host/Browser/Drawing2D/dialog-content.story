using Lumyte.UI;
using Lumyte.UI.Controls;
using static Lumyte.UI.CoreCompose;
using static Lumyte.UI.Controls.Compose;
using static Lumyte.UI.Media.Compose;

return UiPreview.WithLabels((light, dark) =>
    DialogContent(width: 232, height: 96, with: [Align.Center()])[
        DialogContent.Header()[Text(value: Story.Text("heading", "確認"), layoutProvider: dark)],
        DialogContent.Content()[Text(value: Story.Text("body", "下書きを削除しますか？"), layoutProvider: dark)],
        DialogContent.Actions()[Button(width: 88, height: 32)[
            Text(value: "削除", layoutProvider: dark, with: [Align.Center()])]]
    ]);
