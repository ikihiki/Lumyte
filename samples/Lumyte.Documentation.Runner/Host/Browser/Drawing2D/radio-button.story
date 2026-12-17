using Lumyte.UI;
using static Lumyte.UI.CoreCompose;
using static Lumyte.UI.Controls.Compose;
using static Lumyte.UI.Media.Compose;

return UiPreview.WithLabels((light, dark) =>
    RadioGroup(selectedKey: "standard", with: [Align.Center()])[
        RadioButton(key: "standard", height: 40)[
            Text(value: Story.Text("label", "標準"), layoutProvider: dark)]
    ]);
