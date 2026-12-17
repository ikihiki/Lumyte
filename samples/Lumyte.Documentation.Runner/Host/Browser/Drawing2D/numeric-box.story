using Lumyte.UI;
using Lumyte.Mathematics.Colors;
using Lumyte.UI.TextEditing;
using static Lumyte.UI.CoreCompose;
using static Lumyte.UI.TextEditing.Compose;

return UiPreview.WithEditor(editor =>
    NumericBox(value: 42, min: 0, max: 100, layoutProvider: editor,
        width: 144, height: 40, with: [Align.Center()])[
        NumericBox.Background()[Rectangle(fill: new SRgba<float>(0.87f, 0.95f, 0.94f, 1))]
    ]);
