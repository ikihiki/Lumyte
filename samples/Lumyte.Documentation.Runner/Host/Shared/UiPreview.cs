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
    /// <summary>Provides a Japanese label font for one self-contained preview.</summary>
    /// <param name="build">Builds the widget tree with the borrowed text provider.</param>
    /// <returns>A preview which owns the font until its surface is disposed.</returns>
    public static DrawingExample2D WithText(Func<UiArgument<ITextLayoutProvider?>, Widget> build)
    {
        ArgumentNullException.ThrowIfNull(build);
        var engine = new ParleyTextEngine2D();
        UiArgument<ITextLayoutProvider?> font;
        try
        {
            font = CreateLabelFont(engine);
        }
        catch
        {
            engine.Dispose();
            throw;
        }

        return Show(() => build(font), engine);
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

    internal static UiArgument<ITextLayoutProvider?> CreateLabelFont(ParleyTextEngine2D engine)
    {
        using Stream stream = typeof(UiPreview).Assembly.GetManifestResourceStream("Lumyte.Docs.Labels.otf")
            ?? throw new InvalidOperationException("The preview font is missing.");
        return UiArgument<ITextLayoutProvider?>.Constant(new LabelProvider(engine, engine.AddFont(stream)));
    }

    private sealed class LabelProvider(ParleyTextEngine2D engine, string family) : ITextLayoutProvider
    {
        private readonly PaintGraph2D _ink = PaintGraph2D.Solid(new SRgba<float>(0.96f, 0.98f, 1, 1));

        public TextLayout2D CreateLayout(string value, float maximumWidth) => maximumWidth == 0
            ? TextLayout2D.FromDrawings(value, default, default, 0, [])
            : engine.CreateLayout(value, new() { FontFamily = family, FontSize = 16, WrappingLength = maximumWidth }, _ink);
    }
}
