using System.Numerics;
using Lumyte.UI;
using Lumyte.UI.Collections;
using static Lumyte.UI.CoreCompose;
using static Lumyte.UI.Collections.Compose;
using static Lumyte.UI.Media.Compose;

return UiPreview.WithEditorPopup((host, font) =>
    Autocomplete(text: "東", candidates: new[] { "東京", "東北", "大阪" },
        popupHost: UiArgument<ICollectionPopupHost?>.Constant(host),
        itemTemplate: city => Lumyte.UI.Media.UiTextContext.Provide(font, Text(value: city, height: 28)),
        popupSize: new Vector2(208, 84), width: 208, height: 40,
        automationName: "都市", with: [Align.At(0.5f, 0.15f)]));
