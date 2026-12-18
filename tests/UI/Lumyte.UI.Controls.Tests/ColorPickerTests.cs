using Lumyte.Graphics.Drawing2D;
using Lumyte.Input.Abstractions;
using Lumyte.Mathematics.Colors;
using Xunit;
using static Lumyte.UI.Controls.Compose;

namespace Lumyte.UI.Controls.Tests;

/// <summary>Checks retained color state through the actual channel input controls.</summary>
public sealed class ColorPickerTests
{
    /// <summary>Sharing a passive declaration does not share accepted colors.</summary>
    [Fact]
    public void SharedDeclarationHasIndependentAcceptedColors()
    {
        Compose.Definitions.ColorPicker declaration = ColorPicker(value: new SRgba<float>(0, 0.2f, 0.3f, 0.4f), step: 0.1);
        using UiSurface first = Mount(declaration);
        using UiSurface second = Mount(declaration);
        Press(first, Key.ArrowRight);
        Assert.InRange(((ColorPickerElement)first.RootElement).Value.R, 0.09f, 0.11f);
        Assert.Equal(0, ((ColorPickerElement)second.RootElement).Value.R);
        Assert.Equal(0, declaration.Value.R);
    }

    /// <summary>Same-declaration preparation keeps edits; a new declaration adopts silently.</summary>
    [Fact]
    public void AdoptionAndNotificationsRemainSeparate()
    {
        int changed = 0;
        Compose.Definitions.ColorPicker declaration = ColorPicker(step: 0.1, onChanged: _ => changed++);
        using UiSurface surface = Mount(declaration);
        Press(surface, Key.ArrowRight);
        surface.Rebuild(declaration);
        surface.UpdateLayout();
        Assert.InRange(((ColorPickerElement)surface.RootElement).Value.R, 0.09f, 0.11f);
        surface.Rebuild(ColorPicker(value: new SRgba<float>(0.7f, 0, 0, 0.2f), onChanged: _ => changed++));
        surface.UpdateLayout();
        Assert.Equal(0.7f, ((ColorPickerElement)surface.RootElement).Value.R);
        Assert.Equal(1, changed);
    }

    /// <summary>Hiding alpha preserves its declared value and exposes three channel sliders.</summary>
    [Fact]
    public void HiddenAlphaIsPreserved()
    {
        using UiSurface surface = Mount(ColorPicker(value: new SRgba<float>(0, 0, 0, 0.25f), showAlpha: false, step: 0.1));
        Assert.Equal(3, surface.RootElement.Children[0].Children.Count);
        Press(surface, Key.ArrowRight);
        Assert.Equal(0.25f, ((ColorPickerElement)surface.RootElement).Value.A);
        var canvas = new Canvas2D();
        canvas.Begin();
        surface.Record(canvas);
        Assert.True(canvas.End().Count > 0);
    }

    /// <summary>Alpha editing changes only alpha using ordinary slider keyboard input.</summary>
    [Fact]
    public void AlphaIsAnIndependentChannel()
    {
        using UiSurface surface = Mount(ColorPicker(value: new SRgba<float>(0.2f, 0.3f, 0.4f, 1), step: 0.1));
        Assert.True(surface.TryFocus(surface.RootElement.Children[0].Children[3]));
        Press(surface, Key.ArrowLeft);
        SRgba<float> value = ((ColorPickerElement)surface.RootElement).Value;
        Assert.Equal(0.2f, value.R);
        Assert.Equal(0.3f, value.G);
        Assert.Equal(0.4f, value.B);
        Assert.InRange(value.A, 0.89f, 0.91f);
    }

    /// <summary>A disabled picker blocks its channel inputs.</summary>
    [Fact]
    public void DisabledPickerDoesNotEdit()
    {
        using UiSurface surface = Mount(ColorPicker(isEnabled: false, step: 0.1));
        surface.Dispatch(new UiPointerInput(1, UiPointerPhase.Down, new(200, 48)));
        surface.Dispatch(new UiPointerInput(1, UiPointerPhase.Up, new(200, 48)));
        Assert.Equal(0, ((ColorPickerElement)surface.RootElement).Value.R);
    }

    /// <summary>A pointer gesture accepts changes before a single completion notification.</summary>
    [Fact]
    public void PointerGestureChangesAndCommits()
    {
        var events = new List<string>();
        using UiSurface surface = Mount(ColorPicker(onChanged: _ => events.Add("changed"), onCommitted: _ => events.Add("committed")));
        surface.Dispatch(new UiPointerInput(1, UiPointerPhase.Down, new(160, 48)));
        surface.Dispatch(new UiPointerInput(1, UiPointerPhase.Move, new(210, 48)));
        surface.Dispatch(new UiPointerInput(1, UiPointerPhase.Up, new(210, 48)));
        Assert.True(((ColorPickerElement)surface.RootElement).Value.R > 0.5f);
        Assert.Equal("changed", events[0]);
        Assert.Equal("committed", events[^1]);
        Assert.Single(events, value => value == "committed");
    }

    /// <summary>Callbacks may dispose the owner without stale completion notifications.</summary>
    [Fact]
    public void ReentrantDisposalSuppressesCommit()
    {
        UiSurface? owner = null;
        int commits = 0;
        using UiSurface surface = owner = Mount(ColorPicker(onChanged: _ => owner!.Dispose(), onCommitted: _ => commits++));
        surface.Dispatch(new UiPointerInput(1, UiPointerPhase.Down, new(200, 48)));
        Assert.Equal(0, commits);
    }

    /// <summary>Channels stretch to the available width while tiny bounds remain clipped.</summary>
    [Fact]
    public void ChannelsFollowViewportWidthAndClipSmallBounds()
    {
        using UiSurface surface = Mount(ColorPicker());
        Assert.Equal(240, surface.RootElement.Children[0].Children[0].Size.X);
        surface.SetViewport(new(100, 20));
        surface.UpdateLayout();
        Assert.Equal(100, surface.RootElement.Children[0].Children[0].Size.X);
        Assert.True(surface.RootElement.Widget.ClipToBounds);
        surface.Dispatch(new UiPointerInput(1, UiPointerPhase.Down, new(80, 48)));
        surface.Dispatch(new UiPointerInput(1, UiPointerPhase.Up, new(80, 48)));
        Assert.Equal(0, ((ColorPickerElement)surface.RootElement).Value.R);
    }

    /// <summary>Replacing the declaration from a callback rejects the old gesture completion.</summary>
    [Fact]
    public void ReentrantReplacementSuppressesStaleCommit()
    {
        UiSurface? owner = null;
        int commits = 0;
        Action<SRgba<float>> changed = _ =>
        {
            owner!.Rebuild(ColorPicker(value: new SRgba<float>(0.4f, 0.5f, 0.6f, 0.7f)));
            owner.UpdateLayout();
        };
        using UiSurface surface = owner = Mount(ColorPicker(onChanged: changed, onCommitted: _ => commits++));
        surface.Dispatch(new UiPointerInput(1, UiPointerPhase.Down, new(200, 48)));
        surface.Dispatch(new UiPointerInput(1, UiPointerPhase.Up, new(200, 48)));
        Assert.Equal(0.4f, ((ColorPickerElement)surface.RootElement).Value.R);
        Assert.Equal(0, commits);
    }

    /// <summary>Appearance changes cannot keep stale child values after external adoption.</summary>
    [Fact]
    public void StyleAndValueAdoptionRemainConsistent()
    {
        using UiSurface surface = Mount(ColorPicker(step: 0.1));
        Press(surface, Key.ArrowRight);
        surface.Rebuild(ColorPicker(step: 0.1, channelStyle: new SliderStyle { ThumbColor = new SRgba<float>(1, 0, 0, 1) }));
        surface.UpdateLayout();
        Assert.Equal(0, ((ColorPickerElement)surface.RootElement).Value.R);
        Assert.Equal(0, ((SliderElement)surface.RootElement.Children[0].Children[0]).Value);
    }

    /// <summary>Invalid channel values are rejected before publication.</summary>
    /// <param name="channel">The invalid channel.</param>
    [Theory]
    [InlineData(-0.1f)]
    [InlineData(1.1f)]
    [InlineData(float.NaN)]
    [InlineData(float.PositiveInfinity)]
    public void RejectsInvalidColor(float channel) =>
        Assert.Throws<ArgumentOutOfRangeException>(() => Mount(ColorPicker(value: new SRgba<float>(channel, 0, 0, 1))));

    /// <summary>Invalid channel steps cannot be adopted.</summary>
    /// <param name="step">The invalid step.</param>
    [Theory]
    [InlineData(0)]
    [InlineData(-1)]
    [InlineData(2)]
    [InlineData(double.NaN)]
    public void RejectsInvalidStep(double step) =>
        Assert.Throws<ArgumentOutOfRangeException>(() => Mount(ColorPicker(step: step)));

    private static UiSurface Mount(Compose.Definitions.ColorPicker declaration)
    {
        var surface = new UiSurface(declaration);
        surface.SetViewport(new(240, 180));
        surface.UpdateLayout();
        return surface;
    }

    private static void Press(UiSurface surface, Key key)
    {
        if (surface.FocusedElement is null)
        {
            Assert.True(surface.TryFocus(surface.RootElement.Children[0].Children[0]));
        }

        surface.Dispatch(new UiKeyInput(key, true));
        surface.Dispatch(new UiKeyInput(key, false));
    }
}
