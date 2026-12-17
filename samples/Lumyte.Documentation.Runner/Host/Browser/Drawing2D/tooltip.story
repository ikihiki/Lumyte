using System.Numerics;
using Lumyte.UI;
using Lumyte.UI.Controls;
using Lumyte.Mathematics.Colors;
using static Lumyte.UI.CoreCompose;
using static Lumyte.UI.Controls.Compose;
using static Lumyte.UI.Media.Compose;

return UiPreview.WithPopup((host, font) =>
    Tooltip(popupHost: UiArgument<IMenuPopupHost?>.Constant(host),
        isOpen: true, width: 156, height: 36, popupSize: new Vector2(156, 36),
        with: [Align.At(0.5f, 0.3f)],
        createPopup: () => Panel()[
            Rectangle(fill: new SRgba<float>(0.84f, 0.95f, 0.94f, 1)),
            Text(value: "変更を保存", layoutProvider: font, with: [Align.Center()])])[
        Text(value: "保存", layoutProvider: font, with: [Align.Center()])
    ]);
