using Lumyte.Documentation.Examples;
using Lumyte.Input.Abstractions;
using Lumyte.UI;
using Lumyte.UI.Collections;
using Xunit;

namespace Lumyte.Documentation.Tests.Drawing2D;

/// <summary>Checks raw editor input and popup pointer routing through the real preview host.</summary>
public sealed class PriorityPopupHostTests
{
    /// <summary>The popup consumes its pointer sequence and notifies the selected candidate.</summary>
    [Fact]
    public void EditorPopupRoutesCandidateClicks()
    {
        string? selected = null;
        using DrawingExample2D example = UiPreview.WithEditorPopup((host, font) =>
            Lumyte.UI.Collections.Compose.Autocomplete(
                text: "東",
                candidates: new[] { "東京", "東北", "大阪" },
                popupHost: UiArgument<ICollectionPopupHost?>.Constant(host),
                itemTemplate: city => Lumyte.UI.Media.UiTextContext.Provide(font, Lumyte.UI.Media.Compose.Text(value: city, height: 28)),
                popupSize: new System.Numerics.Vector2(208, 84),
                width: 208,
                height: 40,
                with: [CoreCompose.Align.At(0.5f, 0.15f)],
                onSelected: value => selected = value));
        Assert.True(example.Record().Count > 0);
        example.Dispatch(new UiPointerInput(1, UiPointerPhase.Down, new(160, 40)));
        example.Dispatch(new UiPointerInput(1, UiPointerPhase.Up, new(160, 40)));
        example.Dispatch(new UiKeyInput(Key.ArrowDown, true));
        example.Dispatch(new UiKeyInput(Key.ArrowDown, false));
        Assert.True(example.Record().Count > 0);
        example.Dispatch(new UiPointerInput(1, UiPointerPhase.Down, new(80, 70)));
        example.Dispatch(new UiPointerInput(1, UiPointerPhase.Up, new(80, 70)));
        Assert.Equal("東京", selected);
        Assert.True(example.Record().Count > 0);
        example.Dispose();
        Assert.Throws<ObjectDisposedException>(() => example.Dispatch(new UiFocusLostInput()));
    }
}
