using System.Numerics;
using Lumyte.Graphics.Drawing2D;
using Lumyte.Graphics.Text;
using Lumyte.Graphics.Text.Parley;
using Lumyte.Mathematics.Colors;
using Lumyte.UI;
using Lumyte.UI.Media;
using Lumyte.UI.TextEditing;
using Lumyte.UI.TextEditing.Parley;
using Lumyte.UI.WebView;
using Widget = Lumyte.UI.Widget;

namespace Lumyte.Documentation.Examples;

/// <summary>Connects a small UI tree to the same logical canvas and input in Wasm and verification.</summary>
public static class UiPreview
{
    private static readonly Lazy<IconSource> _plusIcon = new(CreatePlusIcon);

    /// <summary>Gets a white vector plus for the button playground.</summary>
    public static IconSource PlusIcon => _plusIcon.Value;

    /// <summary>Creates an unconnected browser session for placement only. No navigation or native host.</summary>
    /// <returns>A new, isolated session.</returns>
    public static UiWebViewSession CreateWebViewSession() => new(new("https://example.invalid/"), () => { }, _ => { });

    /// <summary>Arranges a button's optional icon and label without changing the Button API.</summary>
    /// <param name="font">The preview font.</param>
    /// <param name="label">Visible caption.</param>
    /// <param name="icon">Whether to show a plus.</param>
    /// <param name="padding">Inset in logical units.</param>
    /// <returns>The button's content.</returns>
    /// <remarks>The plus stays inside its view box; a fractional clip after centering would require the general shader.</remarks>
    public static Widget ButtonLabel(ITextLayoutProvider font, string label, bool icon, float padding) =>
        icon
            ? Lumyte.UI.CoreCompose.Flex(
                orientation: UiOrientation.Horizontal,
                spacing: 6,
                mainAxisAlignment: UiMainAxisAlignment.Center,
                crossAxisAlignment: UiCrossAxisAlignment.Center,
                with: [Lumyte.UI.CoreCompose.Align.Center(), Lumyte.UI.CoreCompose.Padding.All(padding)])[
                Lumyte.UI.Media.Compose.Icon(source: PlusIcon, size: 14, clipToBounds: false, with: [Lumyte.UI.CoreCompose.Align.Center()]),
                Lumyte.UI.Media.UiTextContext.Provide(font, Lumyte.UI.Media.Compose.Text(value: label, with: [Lumyte.UI.CoreCompose.Align.Center()]))]
            : Lumyte.UI.Media.UiTextContext.Provide(font, Lumyte.UI.Media.Compose.Text(value: label, with: [Lumyte.UI.CoreCompose.Align.Center(), Lumyte.UI.CoreCompose.Padding.All(padding)]));

    /// <summary>Provides a Japanese label font for one self-contained preview.</summary>
    /// <param name="build">Builds the widget tree with the borrowed text provider.</param>
    /// <returns>A preview which owns the font until its surface is disposed.</returns>
    public static DrawingExample2D WithText(Func<ITextLayoutProvider, Widget> build)
    {
        ArgumentNullException.ThrowIfNull(build);
        return WithLabels((light, _) => build(light));
    }

    /// <summary>Shares one font across light and dark labels in a comparison.</summary>
    /// <param name="build">Builds the widget tree with light and dark ink, respectively.</param>
    /// <param name="resource">Optional controller owned by the preview.</param>
    /// <returns>A preview owning the shared text engine.</returns>
    public static DrawingExample2D WithLabels(Func<ITextLayoutProvider, ITextLayoutProvider, Widget> build, IDisposable? resource = null) =>
        CreateLabels(build, null, resource);

    /// <summary>Hosts a real selector or tooltip popup on a separate surface within the preview.</summary>
    /// <param name="build">Builds the anchor using a borrowed popup service and dark label provider.</param>
    /// <returns>A preview owning both surfaces and their font.</returns>
    public static DrawingExample2D WithPopup(Func<PreviewPopupHost, ITextLayoutProvider, Widget> build)
    {
        ArgumentNullException.ThrowIfNull(build);
        var popup = new PreviewPopupHost();
        return CreateLabels((_, font) => build(popup, font), popup, null);
    }

    /// <summary>Uses the same preview font with text-editing geometry.</summary>
    /// <param name="build">Builds the tree with the borrowed editor provider.</param>
    /// <returns>A preview owning the text engine.</returns>
    public static DrawingExample2D WithEditor(Func<IUiTextLayoutProvider, Widget> build)
    {
        ArgumentNullException.ThrowIfNull(build);
        var engine = new ParleyTextEngine2D();
        IUiTextLayoutProvider editor;
        try
        {
            editor = new ParleyUiTextLayoutProvider(engine, new() { FontFamily = LoadFamily(engine), FontSize = 16 });
        }
        catch
        {
            engine.Dispose();
            throw;
        }

        return Show(() => Lumyte.UI.TextEditing.UiEditorTextContext.Provide(editor, build(editor)), engine);
    }

    /// <summary>Shares a font engine between an editor, suggestion labels, and its owned popup.</summary>
    /// <param name="build">Builds the editor with borrowed popup and label services.</param>
    /// <returns>A preview owning the popup surfaces and shared font engine.</returns>
    public static DrawingExample2D WithEditorPopup(Func<PreviewPopupHost, ITextLayoutProvider, Widget> build)
    {
        ArgumentNullException.ThrowIfNull(build);
        var engine = new ParleyTextEngine2D();
        var popup = new PreviewPopupHost();
        IUiTextLayoutProvider editor;
        ITextLayoutProvider font;
        try
        {
            string family = LoadFamily(engine);
            editor = new ParleyUiTextLayoutProvider(engine, new() { FontFamily = family, FontSize = 16 });
            font = new LabelProvider(engine, family, new(0.02f, 0.35f, 0.32f, 1));
        }
        catch
        {
            popup.Dispose();
            engine.Dispose();
            throw;
        }

        Widget Build() => UiEditorTextContext.Provide(editor, UiTextContext.Provide(font, build(popup, font)));
        return ShowCore(Build, null, popup, engine, editorInput: true);
    }

    /// <summary>Creates an independent 320 × 180 surface. The preview owns the surface and optional resource.</summary>
    /// <param name="build">Builds the root and tracks Signal reads.</param>
    /// <param name="resource">Optional resource borrowed by the tree.</param>
    /// <returns>A drawing example that forwards pointer clicks to the actual widgets.</returns>
    public static DrawingExample2D Show(Func<Widget> build, IDisposable? resource = null) =>
        ShowCore(build, resource, null);

    internal static ITextLayoutProvider CreateLabelFont(ParleyTextEngine2D engine) =>
        LightLabel(engine, LoadFamily(engine));

    private static DrawingExample2D CreateLabels(Func<ITextLayoutProvider, ITextLayoutProvider, Widget> build, PreviewPopupHost? popup, IDisposable? resource)
    {
        ArgumentNullException.ThrowIfNull(build);
        var engine = new ParleyTextEngine2D();
        ITextLayoutProvider light;
        ITextLayoutProvider dark;
        try
        {
            string family = LoadFamily(engine);
            light = LightLabel(engine, family);
            dark = new LabelProvider(engine, family, new(0.02f, 0.35f, 0.32f, 1));
        }
        catch
        {
            resource?.Dispose();
            engine.Dispose();
            throw;
        }

        return ShowCore(() => UiTextContext.Provide(light, build(light, dark)), resource, popup, engine);
    }

    private static DrawingExample2D ShowCore(Func<Widget> build, IDisposable? resource, PreviewPopupHost? popup, ParleyTextEngine2D? engine = null, bool editorInput = false)
    {
        UiSurface? surface = null;
        var point = new Vector2(32, 32);
        int clicks = 0;
        try
        {
            surface = new UiSurface(build);
            surface.SetViewport(new(320, 180));
            surface.UpdateLayout();
            return new DrawingExample2D(
                record: canvas =>
                {
                    surface.UpdateTree();
                    surface.UpdateLayout();
                    surface.Record(canvas);
                    popup?.Record(canvas);
                },
                snapshot: () => new DrawingExampleState(point, default, clicks),
                pointerMove: position => point = position,
                click: () =>
                {
                    if (popup?.Click(point) == true)
                    {
                        clicks++;
                        return;
                    }

                    surface.UpdateLayout();
                    surface.Dispatch(new UiPointerInput(1, UiPointerPhase.Down, point));
                    if (surface.Dispatch(new UiPointerInput(1, UiPointerPhase.Up, point)))
                    {
                        clicks++;
                    }
                },
                dispose: Dispose).WithInput(popup is null || editorInput ? Dispatch : null);
        }
        catch
        {
            Dispose();
            throw;
        }

        void Dispatch(UiInput value)
        {
            UiSurface active = surface ?? throw new InvalidOperationException("Preview is unavailable.");
            active.UpdateLayout();
            if (editorInput && popup is { HasActiveInput: true } && value is UiPointerInput popupPointer)
            {
                point = popupPointer.Position;
                if (popupPointer.Phase == UiPointerPhase.Up && popup.Click(point))
                {
                    clicks++;
                }

                return;
            }

            if (editorInput && value is UiFocusLostInput)
            {
                popup?.Dispose();
            }

            if (value is UiPointerInput pointer)
            {
                point = pointer.Position;
            }

            bool handled = active.Dispatch(value);
            if (handled && value is UiPointerInput { Phase: UiPointerPhase.Up })
            {
                clicks++;
            }
        }

        void Dispose()
        {
            try
            {
                surface?.Dispose();
            }
            finally
            {
                try
                {
                    popup?.Dispose();
                    resource?.Dispose();
                }
                finally
                {
                    engine?.Dispose();
                }
            }
        }
    }

    private static ITextLayoutProvider LightLabel(ParleyTextEngine2D engine, string family) =>
        new LabelProvider(engine, family, new(0.96f, 0.98f, 1, 1));

    private static IconSource CreatePlusIcon()
    {
        var path = new PathBuilder2D();
        path.MoveTo(new(0, 5));
        foreach (Vector2 point in new Vector2[] { new(5, 5), new(5, 0), new(7, 0), new(7, 5), new(12, 5), new(12, 7), new(7, 7), new(7, 12), new(5, 12), new(5, 7), new(0, 7) })
        {
            path.LineTo(point);
        }

        path.Close();
        return IconSource.Vector(path.Build(), new(0, 0, 12, 12), PaintGraph2D.Solid(new(1, 1, 1, 1)));
    }

    private static string LoadFamily(ParleyTextEngine2D engine)
    {
        using Stream stream = typeof(UiPreview).Assembly.GetManifestResourceStream("Lumyte.Docs.Labels.otf")
            ?? throw new InvalidOperationException("The preview font is missing.");
        return engine.AddFont(stream);
    }

    private sealed class LabelProvider(ParleyTextEngine2D engine, string family, SRgba<float> ink) : ITextLayoutProvider
    {
        private readonly PaintGraph2D _ink = PaintGraph2D.Solid(ink);

        public TextLayout2D CreateLayout(string value, float maximumWidth, Lumyte.UI.Styling.TextStyle? style = null)
        {
            var options = new ParleyTextOptions2D
            {
                FontFamily = style?.FontFamily ?? family,
                FontSize = style?.FontSize ?? 16,
                LineHeight = style?.LineHeight ?? 1.2f,
                LetterSpacing = style?.LetterSpacing ?? 0,
                WrappingLength = maximumWidth,
                TextRuns = value.Length == 0 ? [] : [new() { Start = 0, End = value.Length, FontWeight = style?.FontWeight, Italic = style?.Italic }],
            };
            return maximumWidth == 0 ? TextLayout2D.FromDrawings(value, default, default, 0, []) : engine.CreateLayout(value, options, _ink);
        }
    }
}
