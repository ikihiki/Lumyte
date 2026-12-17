using System.Numerics;
using Lumyte.Graphics.Drawing2D;
using Lumyte.Input.Abstractions;
using Lumyte.UI.ControlPrimitives;
using Xunit;
using ButtonStyle = Lumyte.UI.Controls.ButtonStyle;
using Standard = Lumyte.UI.Compose;

namespace Lumyte.UI.Styling.Tests;

/// <summary>Exercises the aggregate and independent custom components through normal input.</summary>
public sealed class StandardLibraryTests
{
    /// <summary>A custom component shares activation without inheriting a standard visual.</summary>
    [Fact]
    public void CustomButtonUsesCommonPointerKeyboardAndCancellation()
    {
        int calls = 0;
        using var surface = new UiSurface(new CustomButton(() => calls++));
        surface.SetViewport(new(100));
        surface.UpdateLayout();
        CustomButtonElement element = Assert.IsType<CustomButtonElement>(surface.RootElement);
        surface.Dispatch(new UiPointerInput(1, UiPointerPhase.Down, new(2)));
        Assert.True(element.IsPressed);
        surface.Dispatch(new UiPointerInput(1, UiPointerPhase.Up, new(2)));
        Assert.Equal(1, calls);
        surface.Dispatch(new UiKeyInput(Key.Space, true));
        Assert.True(element.IsPressed);
        surface.Dispatch(new UiKeyInput(Key.Space, false));
        Assert.Equal(2, calls);
        surface.Dispatch(new UiPointerInput(2, UiPointerPhase.Down, new(2)));
        surface.Dispatch(new UiPointerInput(2, UiPointerPhase.Cancel, default));
        Assert.False(element.IsPressed);
        Assert.Equal(2, calls);
    }

    /// <summary>Theme replacement retains both the component instance and active key sequence.</summary>
    [Fact]
    public void ThemeReplacementRetainsIdentityFocusAndPress()
    {
        int calls = 0;
        using var surface = new UiSurface(Standard.Theme(StandardThemes.Light)[Standard.Button(onClick: () => calls++)]);
        surface.SetViewport(new(100));
        surface.UpdateLayout();
        UiElement original = surface.RootElement;
        Assert.True(surface.TryFocus(original));
        surface.Dispatch(new UiKeyInput(Key.Space, true));
        surface.Rebuild(Standard.Theme(StandardThemes.Dark)[Standard.Button(onClick: () => calls++)]);
        surface.UpdateLayout();
        Assert.Same(original, surface.RootElement);
        Assert.Same(original, surface.FocusedElement);
        Assert.True(Assert.IsType<ButtonElement>(original).IsPressed);
        surface.Dispatch(new UiKeyInput(Key.Space, false));
        Assert.Equal(1, calls);
    }

    /// <summary>Typed keys remain independent and record copies preserve existing registrations.</summary>
    [Fact]
    public void ThemeSnapshotsAndKeysAreIndependent()
    {
        var first = new ThemeKey<int>();
        var second = new ThemeKey<int>();
        UiTheme theme = StandardThemes.Dark.With(first, 7);
        UiTheme changed = theme with { Colors = StandardThemes.Light.Colors };
        Assert.Equal(7, changed.Get(first, 0));
        Assert.Equal(0, theme.Get(second, 0));
        Assert.Equal(0, StandardThemes.Dark.Get(first, 0));
        Assert.Equal(9, theme.With(first, 9).Get(first, 0));
        Assert.Equal(7, theme.Get(first, 0));
    }

    /// <summary>An invalid replacement does not replace the adopted declaration or element.</summary>
    [Fact]
    public void InvalidStyleDoesNotPublish()
    {
        using var surface = new UiSurface(Standard.Button());
        UiElement original = surface.RootElement;
        Widget declaration = surface.Root;
        surface.Rebuild(Standard.Button(style: new ButtonStyle { CornerRadius = float.NaN }));
        Assert.Throws<ArgumentOutOfRangeException>(surface.UpdateTree);
        Assert.Same(original, surface.RootElement);
        Assert.Same(declaration, surface.Root);
    }

    /// <summary>Aggregate slots and generic factories retain their owning declaration types.</summary>
    [Fact]
    public void AggregatePreservesNamedSlotsAndGenericFactories()
    {
        Lumyte.UI.Controls.Compose.Definitions.Button button = Standard.Button()[Standard.Button.Background()[Standard.Rectangle()]];
        Assert.IsType<Lumyte.UI.Controls.Compose.Definitions.Button>(button);
        Lumyte.Composition.CompositionTemplate<int, Lumyte.UI.Collections.Compose.Definitions.ListBox<int>, Widget> item =
            (value, owner) => Standard.Rectangle(width: 12, height: 12);
        Lumyte.UI.Collections.Compose.Definitions.ListBox<int> list = Standard.ListBox<int>(items: new[] { 1 }, keySelector: value => value.ToString(System.Globalization.CultureInfo.InvariantCulture))[
            Standard.ListBoxFactory<int>().Item()[item]];
        using var surface = new UiSurface(list);
        surface.SetViewport(new(100));
        surface.UpdateLayout();
        Assert.IsType<Lumyte.UI.Collections.Compose.Definitions.ListBox<int>>(surface.Root);
    }

    /// <summary>Hover shares input geometry and does not synthesize activation.</summary>
    [Fact]
    public void HoverTracksGeometryAndClearsOnDetach()
    {
        int calls = 0;
        using var surface = new UiSurface(new CustomButton(() => calls++));
        surface.SetViewport(new(100));
        surface.UpdateLayout();
        CustomButtonElement element = Assert.IsType<CustomButtonElement>(surface.RootElement);
        surface.Dispatch(new UiPointerInput(1, UiPointerPhase.Move, new(2)));
        Assert.True(element.VisualState.IsHovered);
        Assert.Equal(0, calls);
        surface.Dispatch(new UiPointerInput(1, UiPointerPhase.Move, new(200)));
        Assert.False(element.VisualState.IsHovered);
        surface.Dispatch(new UiPointerInput(1, UiPointerPhase.Move, new(2)));
        surface.Rebuild(Standard.Rectangle());
        surface.UpdateLayout();
        Assert.False(element.IsPointerOver);
    }

    /// <summary>Nested themes resolve locally and a per-component patch preserves theme radius.</summary>
    [Fact]
    public void NestedThemeAndLocalPatchAffectRecordedPaint()
    {
        var red = new Lumyte.Mathematics.Colors.SRgba<float>(1, 0, 0, 1);
        UiTheme theme = StandardThemes.Dark.With(ButtonStyle.ThemeKey, new ButtonStyle { CornerRadius = 9 });
        using var surface = new UiSurface(Standard.Theme(theme)[Standard.Stack()[
            Standard.Button(width: 40, height: 20, style: new ButtonStyle { Background = red }),
            Standard.Theme(StandardThemes.Light)[Standard.Button(width: 40, height: 20)]]]);
        surface.SetViewport(new(100));
        var canvas = new Canvas2D();
        canvas.Begin();
        surface.Record(canvas);
        FillRoundedRectCommand2D[] commands = canvas.End().GetCommands<FillRoundedRectCommand2D>(0, 2).ToArray();
        Assert.Equal(2, commands.Length);
        Assert.Equal(red, Assert.IsType<SolidPaintNode2D>(commands[0].Paint.Root).Color);
        Assert.Equal(9, commands[0].Radius);
        Assert.Equal(StandardThemes.Light.Colors.Primary, Assert.IsType<SolidPaintNode2D>(commands[1].Paint.Root).Color);
        Assert.Equal(4, commands[1].Radius);
    }

    /// <summary>General Style merges theme, parent, child and explicit button values without nodes.</summary>
    [Fact]
    public void GeneralStyleScopesRespectComponentPrecedence()
    {
        var green = new Lumyte.Mathematics.Colors.SRgba<float>(0, 1, 0, 1);
        UiTheme theme = StandardThemes.Light.With(ButtonStyle.ThemeKey, new ButtonStyle { CornerRadius = 9 });
        UiStyle parent = UiStyle.Empty.With(ButtonStyle.ThemeKey, new ButtonStyle { Background = green });
        UiStyle child = UiStyle.Empty.With(ButtonStyle.ThemeKey, new ButtonStyle { CornerRadius = 5 });
        using var surface = new UiSurface(Standard.Theme(theme)[Standard.Style(parent)[Standard.Style(child)[Standard.Button(width: 40, height: 20, style: new ButtonStyle { CornerRadius = 2 })]]]);
        surface.SetViewport(new(40, 20));
        var canvas = new Canvas2D();
        canvas.Begin();
        surface.Record(canvas);
        FillRoundedRectCommand2D command = Assert.Single(canvas.End().GetCommands<FillRoundedRectCommand2D>(0, 1).ToArray());
        Assert.Equal(green, Assert.IsType<SolidPaintNode2D>(command.Paint.Root).Color);
        Assert.Equal(2, command.Radius);
        Assert.Empty(surface.RootElement.Children);
    }

    /// <summary>Invalid semantic colors are rejected before a theme can be adopted.</summary>
    [Fact]
    public void InvalidThemeColorIsRejected()
    {
        ThemeColors colors = StandardThemes.Dark.Colors with
        {
            Primary = new(2, 0, 0, 1),
        };
        Assert.Throws<ArgumentOutOfRangeException>(() => new UiTheme(colors));
        Assert.Throws<ArgumentOutOfRangeException>(() => StandardThemes.Dark with { Colors = colors });
    }

    /// <summary>The standard entry and reusable behavior have independent owning assemblies.</summary>
    [Fact]
    public void AssemblyBoundariesDoNotDependOnStandardAppearance()
    {
        Assert.Equal("Lumyte.UI", typeof(Standard).Assembly.GetName().Name);
        Assert.Equal("Lumyte.UI.Core", typeof(Widget).Assembly.GetName().Name);
        Assert.Equal("Lumyte.UI.Controls", Standard.Button().GetType().Assembly.GetName().Name);
        Assert.Equal("Lumyte.UI.ControlPrimitives", typeof(ButtonElementBase<>).Assembly.GetName().Name);
        string?[] core = typeof(Widget).Assembly.GetReferencedAssemblies().Select(name => name.Name).ToArray();
        string?[] primitives = typeof(ButtonElementBase<>).Assembly.GetReferencedAssemblies().Select(name => name.Name).ToArray();
        Assert.DoesNotContain("Lumyte.UI", core);
        Assert.DoesNotContain("Lumyte.UI.Controls", core);
        Assert.DoesNotContain("Lumyte.UI.Styling", core);
        Assert.DoesNotContain("Lumyte.UI", primitives);
        Assert.DoesNotContain("Lumyte.UI.Controls", primitives);
        Assert.DoesNotContain("Lumyte.UI.Styling", primitives);
    }

    /// <summary>Inherited disabling invalidates retained button paint without replacing its instance.</summary>
    [Fact]
    public void InheritedEnabledStateInvalidatesRetainedPaint()
    {
        using var surface = new UiSurface(Standard.Panel(isEnabled: false)[Standard.Button(key: "action", width: 40, height: 20)]);
        surface.SetViewport(new(100));
        using UiDrawingScene2D drawing = surface.CreateDrawingScene();
        drawing.Update();
        ButtonElementBase<Lumyte.UI.Controls.Compose.Definitions.Button> button =
            Assert.IsType<ButtonElement>(surface.RootElement.Children[0]);
        Assert.False(button.VisualState.IsEnabled);
        drawing.Update();
        Assert.Equal(0, drawing.LastRecordingCount);
        surface.Rebuild(Standard.Panel(isEnabled: true)[Standard.Button(key: "action", width: 40, height: 20)]);
        drawing.Update();
        Assert.Same(button, surface.RootElement.Children[0]);
        Assert.True(button.VisualState.IsEnabled);
        Assert.Equal(2, drawing.LastRecordingCount);
        drawing.Update();
        Assert.Equal(0, drawing.LastRecordingCount);
    }

    /// <summary>Hover notification failures cannot retain an active pointer sequence.</summary>
    /// <param name="phase">The terminal or moving pointer event.</param>
    [Theory]
    [InlineData(UiPointerPhase.Cancel)]
    [InlineData(UiPointerPhase.Move)]
    [InlineData(UiPointerPhase.Up)]
    public void ThrowingHoverLossStillReleasesCapture(UiPointerPhase phase)
    {
        int calls = 0;
        var declaration = new CustomButton(() => calls++) { ThrowOnHoverLoss = true };
        using var surface = new UiSurface(declaration);
        surface.SetViewport(new(100));
        surface.UpdateLayout();
        CustomButtonElement element = Assert.IsType<CustomButtonElement>(surface.RootElement);
        surface.Dispatch(new UiPointerInput(1, UiPointerPhase.Down, new(2)));
        Assert.True(element.IsPressed);
        Assert.Throws<InvalidOperationException>(() => surface.Dispatch(new UiPointerInput(1, phase, new(200))));
        declaration.ThrowOnHoverLoss = false;
        Assert.False(element.IsPressed);
        surface.Dispatch(new UiPointerInput(1, UiPointerPhase.Down, new(2)));
        surface.Dispatch(new UiPointerInput(1, UiPointerPhase.Up, new(2)));
        Assert.Equal(1, calls);
    }

    /// <summary>Focus loss drains captures even if hover-loss presentation code fails.</summary>
    [Fact]
    public void ThrowingHoverLossDoesNotBlockFocusLossCleanup()
    {
        var declaration = new CustomButton(() => { }) { ThrowOnHoverLoss = true };
        using var surface = new UiSurface(declaration);
        surface.SetViewport(new(100));
        surface.UpdateLayout();
        CustomButtonElement element = Assert.IsType<CustomButtonElement>(surface.RootElement);
        surface.Dispatch(new UiPointerInput(1, UiPointerPhase.Down, new(2)));
        Assert.Throws<InvalidOperationException>(() => surface.Dispatch(new UiFocusLostInput()));
        declaration.ThrowOnHoverLoss = false;
        Assert.False(element.IsPressed);
        Assert.False(element.IsPointerOver);
    }

    /// <summary>The outlined variant uses the requested rounded geometry inside its body.</summary>
    [Fact]
    public void OutlinedButtonRecordsRoundedStroke()
    {
        using var surface = new UiSurface(Standard.Button(width: 40, height: 20, variant: Lumyte.UI.Controls.ButtonVariant.Outlined, style: new ButtonStyle { CornerRadius = 8 }));
        surface.SetViewport(new(40, 20));
        var canvas = new Canvas2D();
        canvas.Begin();
        surface.Record(canvas);
        StrokePathCommand2D stroke = Assert.Single(canvas.End().GetCommands<StrokePathCommand2D>(0, 1).ToArray());
        Assert.Equal(new Vector2(8, 0.5f), stroke.Path.Segments[0].P0);
        Assert.Equal(4, stroke.Path.Segments.Count(segment => segment.Verb == PathVerb2D.Cubic));
        Assert.Equal(new Rect2D(0.5f, 0.5f, 39, 19), stroke.Path.ControlBounds);
    }

    /// <summary>An explicitly empty background removes the default paint even with unchanged topology.</summary>
    [Fact]
    public void EmptyBackgroundInvalidatesTheRetainedDefaultPaint()
    {
        using var surface = new UiSurface(Standard.Button());
        surface.SetViewport(new(40, 20));
        using UiDrawingScene2D drawing = surface.CreateDrawingScene();
        drawing.Update();
        UiElement original = surface.RootElement;
        surface.Rebuild(Standard.Button()[Standard.Button.Background()[Array.Empty<Widget>()]]);
        drawing.Update();
        Assert.Same(original, surface.RootElement);
        Assert.Equal(1, drawing.LastRecordingCount);
        var canvas = new Canvas2D();
        canvas.Begin();
        surface.Record(canvas);
        Assert.Equal(0, canvas.End().Count);
        drawing.Update();
        Assert.Equal(0, drawing.LastRecordingCount);
    }

    /// <summary>Reactive argument reconstruction retains explicit empty backgrounds and live children.</summary>
    [Fact]
    public void ReactiveButtonRetainsItsExplicitBackground()
    {
        var width = Lumyte.Signals.Signal.Create<float?>(40);
        var fill = Lumyte.Signals.Signal.Create(new Lumyte.Mathematics.Colors.SRgba<float>(1, 0, 0, 1));
        using var surface = new UiSurface(Standard.Button(width: width)[
            Standard.Button.Background()[Array.Empty<Widget>()],
            Standard.Rectangle(width: 10, height: 10, fill: fill)]);
        surface.SetViewport(new(100, 40));
        surface.UpdateLayout();
        UiElement child = Assert.Single(surface.RootElement.Children);
        fill.Value = new(0, 1, 0, 1);
        surface.UpdateLayout();
        width.Value = 60;
        surface.UpdateLayout();
        Assert.Same(child, Assert.Single(surface.RootElement.Children));
        Assert.True(Assert.IsType<Lumyte.UI.Controls.Compose.Definitions.Button>(surface.Root).BackgroundChildren.IsInitialized);
        var canvas = new Canvas2D();
        canvas.Begin();
        surface.Record(canvas);
        FillRectCommand2D rectangle = Assert.Single(canvas.End().GetCommands<FillRectCommand2D>(0, 1).ToArray());
        Assert.Equal(new Lumyte.Mathematics.Colors.SRgba<float>(0, 1, 0, 1), Assert.IsType<SolidPaintNode2D>(rectangle.Paint.Root).Color);
    }

    /// <summary>Hover callback failure still refreshes an active capture after geometry changes.</summary>
    [Fact]
    public void HoverFailureStillRefreshesCapture()
    {
        var button = new CustomButton(static () => { }) { ThrowOnHoverLoss = true };
        using var surface = new UiSurface(button);
        surface.SetViewport(new(100));
        surface.UpdateLayout();
        CustomButtonElement element = Assert.IsType<CustomButtonElement>(surface.RootElement);
        surface.Dispatch(new UiPointerInput(1, UiPointerPhase.Down, new(2)));
        Assert.True(element.IsPressed);
        surface.SetViewport(Vector2.Zero);
        Assert.Throws<InvalidOperationException>(surface.UpdateLayout);
        Assert.False(element.IsPressed);
        button.ThrowOnHoverLoss = false;
        surface.Dispatch(new UiPointerInput(1, UiPointerPhase.Up, new(2)));
        Assert.False(element.IsPressed);
    }

    /// <summary>Both hover-loss and unmount errors survive while cleanup runs exactly once.</summary>
    [Fact]
    public void HoverFailureStillRunsUnmountCleanup()
    {
        var button = new CustomButton(static () => { })
        {
            ThrowOnHoverLoss = true,
            Unmount = static () => throw new ArithmeticException("unmount fixture"),
        };
        var surface = new UiSurface(button);
        surface.SetViewport(new(100));
        surface.UpdateLayout();
        CustomButtonElement element = Assert.IsType<CustomButtonElement>(surface.RootElement);
        surface.Dispatch(new UiPointerInput(1, UiPointerPhase.Move, new(2)));
        Exception failure = Assert.ThrowsAny<Exception>(surface.Dispose);
        System.Collections.ObjectModel.ReadOnlyCollection<Exception> errors = Assert.IsType<AggregateException>(failure).Flatten().InnerExceptions;
        Assert.Contains(errors, error => error is InvalidOperationException);
        Assert.Contains(errors, error => error is ArithmeticException);
        Assert.Equal(1, element.Unmounts);
        surface.Dispose();
        Assert.Equal(1, element.Unmounts);
    }

    /// <summary>A hover callback cannot deliver the triggering input to its unmounted old target.</summary>
    [Fact]
    public void HoverRebuildRejectsTheUnmountedHit()
    {
        var button = new CustomButton(static () => { });
        using var surface = new UiSurface(button);
        surface.SetViewport(new(100));
        surface.UpdateLayout();
        CustomButtonElement element = Assert.IsType<CustomButtonElement>(surface.RootElement);
        button.Hover = isOver =>
        {
            if (isOver)
            {
                surface.Rebuild(Standard.Rectangle(width: 20, height: 20));
                surface.UpdateTree();
            }
        };
        surface.Dispatch(new UiPointerInput(1, UiPointerPhase.Move, new(2)));
        Assert.False(element.IsMounted);
        Assert.Equal(0, element.Inputs);
    }

    /// <summary>Host hover loss clears cached position without cancelling focus or capture.</summary>
    [Fact]
    public void PresenceLossClearsHoverWithoutCancellingInput()
    {
        int clicks = 0;
        using var surface = new UiSurface(Standard.Button(onClick: () => clicks++, width: 40, height: 20));
        surface.SetViewport(new(100));
        surface.UpdateLayout();
        ButtonElement element = Assert.IsType<ButtonElement>(surface.RootElement);
        surface.Dispatch(new UiPointerInput(1, UiPointerPhase.Down, new(2)));
        Assert.True(element.IsPointerOver);
        Assert.Same(element, surface.FocusedElement);
        surface.Dispatch(new UiPointerPresenceLostInput(1));
        Assert.False(element.IsPointerOver);
        Assert.True(element.IsPressed);
        Assert.Same(element, surface.FocusedElement);
        surface.SetViewport(new(90));
        surface.UpdateLayout();
        Assert.False(element.IsPointerOver);
        surface.Dispatch(new UiPointerInput(1, UiPointerPhase.Up, new(2)));
        Assert.Equal(1, clicks);
    }

    /// <summary>A throwing keyboard activation still invalidates the released visual state.</summary>
    /// <param name="key">The activation key.</param>
    [Theory]
    [InlineData(Key.Space)]
    [InlineData(Key.Enter)]
    public void ActivationFailureInvalidatesTheReleasedAppearance(Key key)
    {
        using var surface = new UiSurface(Standard.Button(onClick: static () => throw new ArithmeticException("click fixture")));
        surface.SetViewport(new(100));
        surface.UpdateLayout();
        ButtonElement element = Assert.IsType<ButtonElement>(surface.RootElement);
        Assert.True(surface.TryFocus(element));
        surface.Dispatch(new UiKeyInput(key, true));
        Assert.True(element.IsPressed);
        using UiDrawingScene2D drawing = surface.CreateDrawingScene();
        drawing.Update();
        drawing.Update();
        Assert.Equal(0, drawing.LastRecordingCount);
        Assert.Throws<ArithmeticException>(() => surface.Dispatch(new UiKeyInput(key, false)));
        Assert.False(element.IsPressed);
        drawing.Update();
        Assert.True(drawing.LastRecordingCount > 0);
        Assert.False(surface.CaptureAutomationSnapshot().Nodes[0].HasActivePress);
    }

    private sealed class CustomButton : Widget
    {
        internal CustomButton(Action click)
        {
            Click = click;
            Role = UiRole.Button;
            Focusable = true;
            Content = CreateChildren(1);
        }

        internal Action Click { get; }

        internal bool ThrowOnHoverLoss { get; set; }

        internal Action<bool>? Hover { get; set; }

        internal Action? Unmount { get; set; }

        internal WidgetChildren Content { get; }

        protected override UiElement CreateElement() => new CustomButtonElement(this);
    }

    private sealed class CustomButtonElement(CustomButton widget) : ButtonElementBase<CustomButton>(widget)
    {
        internal int Inputs { get; private set; }

        internal int Unmounts { get; private set; }

        protected override Action? Click => Widget.Click;

        protected override WidgetChildren ContentSlot => Widget.Content;

        protected override Vector2 LayoutOverride(UiBoxConstraints constraints) => constraints.Constrain(new(40, 20));

        protected override void OnPointerOverChanged(bool isOver)
        {
            base.OnPointerOverChanged(isOver);
            Widget.Hover?.Invoke(isOver);
            if (!isOver && Widget.ThrowOnHoverLoss)
            {
                throw new InvalidOperationException("hover loss fixture");
            }
        }

        protected override UiInputResult OnInput(in UiInputContext context)
        {
            Inputs++;
            return base.OnInput(in context);
        }

        protected override void OnUnmounted()
        {
            Unmounts++;
            Widget.Unmount?.Invoke();
        }

        protected override void OnRecord(DrawingCanvas2D canvas) => canvas.FillRect(new(0, 0, ContentSize.X, ContentSize.Y), new Lumyte.Mathematics.Colors.SRgba<float>(1, 0, 0, 1));
    }
}
