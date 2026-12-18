using Lumyte.UI;
using Lumyte.Mathematics.Colors;
using static Lumyte.UI.CoreCompose;
using static Lumyte.UI.Controls.Compose;
using static Lumyte.UI.Media.Compose;

return UiPreview.WithLabels((light, dark) =>
    Menu(with: [Align.Center()])[
        MenuItem(key: "notify", isCheckable: true, isChecked: true,
            style: new Lumyte.UI.Controls.MenuItemStyle
            {
                Foreground = new SRgba<float>(0.03f, 0.49f, 0.45f, 1),
            })[
            Lumyte.UI.Media.UiTextContext.Provide(dark, Text(value: Story.Text("label", "通知"), height: 32))]
    ]);
