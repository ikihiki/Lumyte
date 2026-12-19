using Lumyte.UI;
using Lumyte.UI.Controls;
using static Lumyte.UI.CoreCompose;
using static Lumyte.UI.Media.Compose;
using System.Globalization;
using static Lumyte.UI.Controls.Compose;

return UiPreview.WithText(font =>
    Pagination(pageCount: 12, pageIndex: 2, visiblePages: 5,
        pageTemplate: page => Text(value: (page + 1).ToString(CultureInfo.InvariantCulture)),
        previousContent: () => Text(value: "<"), nextContent: () => Text(value: ">"),
        width: 304, height: 28, with: [Align.Center()]));
