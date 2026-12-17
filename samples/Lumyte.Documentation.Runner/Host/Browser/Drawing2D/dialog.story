using Lumyte.UI;
using System.Numerics;
using Lumyte.Mathematics.Colors;
using Lumyte.UI.Windowing;
using static Lumyte.UI.CoreCompose;
using static Lumyte.UI.Media.Compose;
using static Lumyte.UI.Windowing.Compose;

return UiPreview.WithLabels((light, dark) =>
{
    var dialog = Dialog(key: "draft", title: "確認", isOpen: true,
        initialClientSize: new Vector2(228, 96))[
        Lumyte.UI.Media.UiTextContext.Provide(dark, Text(value: "下書きを削除しますか？", with: [Align.Center()]))];
    if (!dialog.IsOpen || !dialog.IsVisible || dialog.Presentation == DialogPresentation.NativeRequired)
        return Panel()[dialog, Lumyte.UI.Media.UiTextContext.Provide(dark, Text(value: "Dialog", with: [Align.Center()]))];

    return Panel()[
        dialog,
        Rectangle(isVisible: dialog.IsModal, fill: new SRgba<float>(0.84f, 0.95f, 0.94f, 1)),
        Panel(width: dialog.InitialClientSize.X, height: dialog.InitialClientSize.Y,
            with: [Align.Center()])[
            Rectangle(fill: new SRgba<float>(0.96f, 0.98f, 1, 1)),
            Lumyte.UI.Media.UiTextContext.Provide(dark, Text(value: dialog.Title)),
            dialog.Content[0]]
    ];
});
