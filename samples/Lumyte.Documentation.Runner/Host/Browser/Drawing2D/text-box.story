using Lumyte.UI;
using Lumyte.Mathematics.Colors;
using Lumyte.UI.TextEditing;
using static Lumyte.UI.CoreCompose;
using static Lumyte.UI.TextEditing.Compose;

return UiPreview.WithEditor(editor =>
    TextBox(text: "名前：青木", width: 208, height: 40,
        with: [Align.Center()]));
