using Lumyte.UI;
using Lumyte.UI.Controls;
using static Lumyte.UI.CoreCompose;
using static Lumyte.UI.Controls.Compose;
using static Lumyte.UI.Media.Compose;

return UiPreview.WithLabels((light, dark) =>
    TabView(selectedKey: "account", headerWidth: 120, headerHeight: 40,
        width: 260, height: 60, with: [Align.Center()])[
        TabItem(key: "account")[
            TabItem.Header()[Lumyte.UI.Media.UiTextContext.Provide(dark, Text(value: Story.Text("label", "アカウント")))],
            TabItem.Content()[Lumyte.UI.Media.UiTextContext.Provide(dark, Text(value: Story.Text("content", "名前：青木")))]]
    ]);
