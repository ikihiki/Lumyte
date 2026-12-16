using System.Numerics;
using Lumyte.UI;
using Widget = Lumyte.UI.Compose.Definitions.Widget;

namespace Lumyte.Documentation.Examples;

/// <summary>Connects a small UI tree to the same logical canvas and input in Wasm and verification.</summary>
public static class UiPreview
{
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
}
