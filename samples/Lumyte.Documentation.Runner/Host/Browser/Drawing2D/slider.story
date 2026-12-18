using Lumyte.Mathematics.Colors;
using Lumyte.UI;
using Lumyte.UI.Controls;
using static Lumyte.UI.CoreCompose;
using static Lumyte.UI.Controls.Compose;

return UiPreview.Show(() =>
    Slider(value: 0.65, width: 210, height: 24, automationName: "音量", with: [Align.Center()],
        style: new SliderStyle
        {
            TrackColor = new SRgba<float>(0.64f, 0.70f, 0.73f, 1),
            ThumbColor = Story.Color("accentColor", new SRgba<float>(0.03f, 0.49f, 0.45f, 1)),
        }));
