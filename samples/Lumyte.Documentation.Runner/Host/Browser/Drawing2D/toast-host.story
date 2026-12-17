using System;
using Lumyte.Core.Time;
using Lumyte.Mathematics.Colors;
using Lumyte.UI;
using Lumyte.UI.Controls;
using static Lumyte.UI.CoreCompose;
using static Lumyte.UI.Controls.Compose;
using static Lumyte.UI.Media.Compose;

var notices = new ToastController(new ManualClock());
return UiPreview.WithLabels((light, dark) =>
{
    if (notices.CaptureSnapshot().Count == 0)
        notices.Enqueue(() => Toast()[
            Toast.Content()[Panel(height: 36)[
                Rectangle(fill: new SRgba<float>(0.03f, 0.49f, 0.45f, 1)),
                Text(value: "保存しました", layoutProvider: light, with: [Align.Center()])]]
        ], TimeSpan.Zero);
    return ToastHost(controller: notices, width: 208, height: 64, with: [Align.Center()]);
}, resource: notices);
