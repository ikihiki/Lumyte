using Lumyte.Mathematics.Colors;
using Lumyte.UI;
using Lumyte.UI.Controls;
using static Lumyte.UI.CoreCompose;
using static Lumyte.UI.Controls.Compose;

return UiPreview.Show(() =>
    Switch(isOn: true, automationName: "通知", with: [Align.Center()],
        style: new SwitchStyle
        {
            MarkSize = 40,
            Gap = 0,
            TrackColor = new SRgba<float>(0.03f, 0.49f, 0.45f, 1),
            SelectedTrackColor = Story.Color("accentColor", new SRgba<float>(0.03f, 0.49f, 0.45f, 1)),
            Foreground = new SRgba<float>(0.14f, 0.23f, 0.29f, 1),
        }));
