using Lumyte.Mathematics.Colors;
using Lumyte.UI;
using static Lumyte.UI.CoreCompose;
using static Lumyte.UI.Controls.Compose;

return UiPreview.WithText(font =>
    Button(width: 86, height: 38, automationName: "保存", with: [Align.Center()])[
        Button.Background()[Rectangle(fill: Story.Color("fill", new SRgba<float>(0.03f, 0.49f, 0.45f, 1)))],
        UiPreview.ButtonLabel(font, Story.Text("label", "保存"), Story.Boolean("hasIcon", false), Story.Number("padding", 0f))]);
