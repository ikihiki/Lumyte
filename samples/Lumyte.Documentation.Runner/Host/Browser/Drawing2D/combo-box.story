using System.Numerics;
using Lumyte.Mathematics.Colors;
using Lumyte.UI;
using Lumyte.UI.Collections;
using static Lumyte.UI.Collections.Compose;
using static Lumyte.UI.CoreCompose;
using static Lumyte.UI.Media.Compose;

return UiPreview.WithPopup((host, font) =>
    ComboBox<string>(items: new[] { "東京", "大阪", "福岡" }, keySelector: city => city,
        popupHost: UiArgument<ICollectionPopupHost?>.Constant(host),
        selectedKey: "東京", width: 152, height: 36, popupSize: new Vector2(152, 96),
        with: [Align.At(0.5f, 0.15f)],
        selectedItemTemplate: city => Panel(height: 36)[
            Rectangle(fill: new SRgba<float>(0.87f, 0.95f, 0.94f, 1)),
            Text(value: city + "  +", layoutProvider: font, with: [Align.Center()])],
        emptyTemplate: () => Text(value: "選択", layoutProvider: font),
        itemTemplate: city => Text(value: city, height: 30, layoutProvider: font)));
