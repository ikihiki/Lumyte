using Lumyte.UI;
using Lumyte.Mathematics.Colors;
using static Lumyte.UI.CoreCompose;
using static Lumyte.UI.Media.Compose;
using static Lumyte.UI.WebView.Compose;

var session = UiPreview.CreateWebViewSession();
return UiPreview.WithLabels((light, dark) =>
{
    var view = WebView(session: session, width: 240, height: 124, automationName: "ヘルプ");
    return Panel(width: view.Width, height: view.Height, isVisible: view.IsVisible,
        with: [Align.Center()])[
        Rectangle(fill: new SRgba<float>(0.84f, 0.95f, 0.94f, 1)),
        Lumyte.UI.Media.UiTextContext.Provide(dark, Text(value: "WebView", with: [Align.Center()])),
        view
    ];
});
