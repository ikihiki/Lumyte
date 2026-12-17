using Lumyte.UI;
using Lumyte.Mathematics.Colors;
using Lumyte.UI.TextEditing;
using static Lumyte.UI.CoreCompose;
using static Lumyte.UI.TextEditing.Compose;

return UiPreview.WithEditor(editor =>
    TextBox(text: "名前：青木", layoutProvider: editor, width: 208, height: 40,
        with: [Align.Center()])[
        TextBox.Background()[Rectangle(fill: new SRgba<float>(0.87f, 0.95f, 0.94f, 1))]
    ]);
