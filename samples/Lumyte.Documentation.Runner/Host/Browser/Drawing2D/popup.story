using Lumyte.UI;
using Lumyte.Mathematics.Colors;
using Lumyte.UI.Windowing;
using static Lumyte.UI.CoreCompose;
using static Lumyte.UI.Media.Compose;
using static Lumyte.UI.Windowing.Compose;

return UiPreview.WithLabels((light, dark) =>
{
    var popup = Popup(key: "menu", anchor: "trigger", isOpen: true)[
        Lumyte.UI.Media.UiTextContext.Provide(dark, Text(value: "保存", with: [Align.Center()]))];
    var (x, y) = popup.Placement switch {
        PopupPlacement.TopStart => (0.42f, 0.22f),
        PopupPlacement.TopEnd => (0.58f, 0.22f),
        PopupPlacement.BottomEnd => (0.58f, 0.78f),
        PopupPlacement.LeftStart => (0.08f, 0.5f),
        PopupPlacement.RightStart => (0.92f, 0.5f),
        _ => (0.42f, 0.78f)
    };
    return Panel()[
        Panel(key: "trigger", width: 112, height: 36, with: [Align.Center()])[
            Rectangle(fill: new SRgba<float>(0.03f, 0.49f, 0.45f, 1)),
            Text(value: "メニュー", with: [Align.Center()])],
        popup,
        Panel(width: 72, height: 34, with: [Align.At(x, y)],
            isVisible: popup.IsOpen && popup.IsVisible && popup.Anchor == "trigger"
                && popup.Presentation != PopupPresentation.NativeRequired)[
            Rectangle(fill: new SRgba<float>(0.84f, 0.95f, 0.94f, 1)),
            popup.Content[0]]
    ];
});
