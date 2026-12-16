using System.Numerics;
using Lumyte.Graphics.Drawing2D;
using Lumyte.Graphics.Text;
using Lumyte.Graphics.Text.Parley;
using Lumyte.Mathematics.Colors;
using Lumyte.UI;
using Lumyte.UI.Media;
using Widget = Lumyte.UI.Compose.Definitions.Widget;

namespace Lumyte.Documentation.Examples;

/// <summary>Connects a small UI tree to the same logical canvas and input in Wasm and verification.</summary>
public static class UiPreview
{
    private static readonly Lazy<IconSource> _plusIcon = new(CreatePlusIcon);

    /// <summary>Gets a white vector plus for the button playground.</summary>
    public static IconSource PlusIcon => _plusIcon.Value;

    /// <summary>Arranges a button's optional icon and label without changing the Button API.</summary>
    /// <param name="font">The preview font.</param>
    /// <param name="label">Visible caption.</param>
    /// <param name="icon">Whether to show a plus.</param>
    /// <param name="padding">Inset in logical units.</param>
    /// <returns>The button's content.</returns>
    /// <remarks>The plus stays inside its view box; a fractional clip after centering would require the general shader.</remarks>
    public static Widget ButtonLabel(UiArgument<ITextLayoutProvider?> font, string label, bool icon, float padding) =>
        icon
            ? Lumyte.UI.Compose.Flex(
                orientation: UiOrientation.Horizontal,
                spacing: 6,
                mainAxisAlignment: UiMainAxisAlignment.Center,
                crossAxisAlignment: UiCrossAxisAlignment.Center,
                with: [Lumyte.UI.Compose.Align.Center(), Lumyte.UI.Compose.Padding.All(padding)])[
                Lumyte.UI.Media.Compose.Icon(source: PlusIcon, size: 14, clipToBounds: false, with: [Lumyte.UI.Compose.Align.Center()]),
                Lumyte.UI.Media.Compose.Text(value: label, layoutProvider: font, with: [Lumyte.UI.Compose.Align.Center()])]
            : Lumyte.UI.Media.Compose.Text(value: label, layoutProvider: font, with: [Lumyte.UI.Compose.Align.Center(), Lumyte.UI.Compose.Padding.All(padding)]);

    /// <summary>Provides a Japanese label font for one self-contained preview.</summary>
    /// <param name="build">Builds the widget tree with the borrowed text provider.</param>
    /// <returns>A preview which owns the font until its surface is disposed.</returns>
    public static DrawingExample2D WithText(Func<UiArgument<ITextLayoutProvider?>, Widget> build)
    {
        ArgumentNullException.ThrowIfNull(build);
        return WithLabels((light, _) => build(light));
    }

    /// <summary>Shares one font across light and dark labels in a comparison.</summary>
    /// <param name="build">Builds the widget tree with light and dark ink, respectively.</param>
    /// <returns>A preview owning the shared text engine.</returns>
    public static DrawingExample2D WithLabels(Func<UiArgument<ITextLayoutProvider?>, UiArgument<ITextLayoutProvider?>, Widget> build)
    {
        ArgumentNullException.ThrowIfNull(build);
        var engine = new ParleyTextEngine2D();
        UiArgument<ITextLayoutProvider?> light;
        UiArgument<ITextLayoutProvider?> dark;
        try
        {
            string family = LoadFamily(engine);
            light = LightLabel(engine, family);
            dark = UiArgument<ITextLayoutProvider?>.Constant(new LabelProvider(engine, family, new(0.02f, 0.35f, 0.32f, 1)));
        }
        catch
        {
            engine.Dispose();
            throw;
        }

        return Show(() => build(light, dark), engine);
    }

    /// <summary>Creates an independent 320 × 180 surface. The preview owns the surface and optional resource.</summary>
    /// <param name="build">Builds the root and tracks Signal reads.</param>
    /// <param name="resource">Optional resource borrowed by the tree.</param>
    /// <returns>A drawing example that forwards pointer clicks to the actual widgets.</returns>
    public static DrawingExample2D Show(Func<Widget> build, IDisposable? resource = null)
    {
        UiSurface? surface = null;
        try
        {
            surface = new UiSurface(build);
            surface.SetViewport(new(320, 180));
            surface.UpdateLayout();
            var point = new Vector2(32, 32);
            int clicks = 0;
            return new DrawingExample2D(
                record: canvas =>
                {
                    surface.UpdateTree();
                    surface.UpdateLayout();
                    surface.Record(canvas);
                },
                snapshot: () => new DrawingExampleState(point, default, clicks),
                pointerMove: position => point = position,
                click: () =>
                {
                    surface.UpdateLayout();
                    surface.Dispatch(new UiPointerInput(1, UiPointerPhase.Down, point));
                    if (surface.Dispatch(new UiPointerInput(1, UiPointerPhase.Up, point)))
                    {
                        clicks++;
                    }
                },
                dispose: Dispose);
        }
        catch
        {
            Dispose();
            throw;
        }

        void Dispose()
        {
            try
            {
                surface?.Dispose();
            }
            finally
            {
                resource?.Dispose();
            }
        }
    }

    internal static UiArgument<ITextLayoutProvider?> CreateLabelFont(ParleyTextEngine2D engine) =>
        LightLabel(engine, LoadFamily(engine));

    private static UiArgument<ITextLayoutProvider?> LightLabel(ParleyTextEngine2D engine, string family) =>
        UiArgument<ITextLayoutProvider?>.Constant(new LabelProvider(engine, family, new(0.96f, 0.98f, 1, 1)));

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

        public TextLayout2D CreateLayout(string value, float maximumWidth) => maximumWidth == 0
            ? TextLayout2D.FromDrawings(value, default, default, 0, [])
            : engine.CreateLayout(value, new() { FontFamily = family, FontSize = 16, WrappingLength = maximumWidth }, _ink);
    }
}
