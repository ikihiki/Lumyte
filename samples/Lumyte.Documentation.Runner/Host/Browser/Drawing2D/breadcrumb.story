using Lumyte.UI;
using Lumyte.UI.Controls;
using static Lumyte.UI.CoreCompose;
using static Lumyte.UI.Media.Compose;
using static Lumyte.UI.Controls.Compose;

return UiPreview.WithText(font =>
    Breadcrumb(items: new[] { new NavigationItem("home", "Home"), new NavigationItem("docs", "Docs"), new NavigationItem("page", "Page") },
        itemTemplate: item => Text(value: item.Label), width: 288, height: 28, with: [Align.Center()]));
