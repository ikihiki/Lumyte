using Lumyte.UI;
using Lumyte.Mathematics.Colors;
using static Lumyte.UI.CoreCompose;

return UiPreview.Show(() =>
    SplitView(width: 280, height: 128, dividerThickness: 4, minimumHitSize: 8, with: [Align.Center()])[
        Panel(key: "left")[Rectangle(fill: new SRgba<float>(0.1f, 0.5f, 0.48f, 1))],
        Panel(key: "right")[Rectangle(fill: new SRgba<float>(0.4f, 0.7f, 0.68f, 1))]
    ]);
