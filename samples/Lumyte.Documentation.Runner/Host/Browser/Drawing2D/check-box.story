using Lumyte.Mathematics.Colors;
using Lumyte.UI;
using Lumyte.UI.Controls;
using static Lumyte.UI.CoreCompose;
using static Lumyte.UI.Controls.Compose;

return UiPreview.Show(() =>
    CheckBox(isChecked: true, automationName: "確認", with: [Align.Center()],
        style: new CheckBoxStyle
        {
            MarkSize = 22,
            Gap = 0,
            TrackColor = new SRgba<float>(0.03f, 0.49f, 0.45f, 1),
            SelectedTrackColor = Story.Color("accentColor", new SRgba<float>(0.03f, 0.49f, 0.45f, 1)),
            Foreground = new SRgba<float>(0.89f, 0.96f, 0.94f, 1),
        }));
