using Lumyte.UI;
using Lumyte.UI.Controls;
using static Lumyte.UI.CoreCompose;
using static Lumyte.UI.Media.Compose;
using static Lumyte.UI.Collections.Compose;

return UiPreview.WithEditorPopup((host, font) =>
    TagInput(tags: new[] { "red", "blue" }, maxTags: 4,
        tagTemplate: tag => Text(value: tag + " X"), addContent: () => Text(value: "+"),
        width: 288, height: 100, with: [Align.Center()]));
