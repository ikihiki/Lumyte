using Lumyte.Mathematics.Colors;
using Lumyte.UI;
using Lumyte.UI.Controls;
using static Lumyte.UI.CoreCompose;
using static Lumyte.UI.Controls.Compose;

return UiPreview.Show(() =>
    Switch(isOn: true, automationName: "通知", with: [Align.Center()],
        style: new SwitchStyle
        {
            SelectedTrackColor = Story.Color("accentColor", Lumyte.UI.Styling.StandardThemes.Light.Colors.Primary),
        }));
