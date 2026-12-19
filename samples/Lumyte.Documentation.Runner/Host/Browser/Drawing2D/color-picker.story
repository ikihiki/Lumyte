using Lumyte.Mathematics.Colors;
using Lumyte.UI;
using static Lumyte.UI.CoreCompose;
using static Lumyte.UI.Controls.Compose;

return UiPreview.Show(() =>
    ColorPicker(value: new SRgba<float>(0.2f, 0.5f, 0.8f, 0.7f),
        width: 240, height: 144, automationName: "RGBA", with: [Align.Center()]));
