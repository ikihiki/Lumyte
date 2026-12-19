using Lumyte.UI;
using Lumyte.UI.Controls;
using static Lumyte.UI.CoreCompose;
using static Lumyte.UI.Media.Compose;
using static Lumyte.UI.Collections.Compose;

return UiPreview.WithEditorPopup((host, font) =>
    SearchBox(query: "Lumyte", searchContent: () => Text(value: "Go"),
        clearContent: () => Text(value: "X"), width: 288, height: 32, with: [Align.Center()]));
