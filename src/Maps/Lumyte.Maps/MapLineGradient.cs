using System.Numerics;
using Lumyte.Graphics.Drawing2D;
using Lumyte.Mathematics.Colors;

namespace Lumyte.Maps;

/// <summary>Immutable bounded source-progress color preparation outside recording; sampled approximation, not a full style importer.</summary>
public sealed class MapLineGradient
{
    private readonly ColorStop2D[] _stops = new ColorStop2D[65];

    /// <summary>Initializes a new instance of the <see cref="MapLineGradient"/> class by evaluating65 fixed source-progress samples.</summary>
    /// <param name="expression">Pure line-progress/constants expression producing colors; no camera or feature dependency.</param>
    /// <param name="cancellationToken">Checked around each bounded sample and before exposing the immutable result.</param>
    public MapLineGradient(MapStyleExpression expression, CancellationToken cancellationToken = default)
    {
        ArgumentNullException.ThrowIfNull(expression);
        if (!expression.IsLineProgressOnly)
        {
            throw new NotSupportedException("Line gradients require only source line-progress and constants.");
        }

        object?[] values = expression.EvaluateLineProgressSamples(cancellationToken);
        for (int i = 0; i < _stops.Length; i++)
        {
            cancellationToken.ThrowIfCancellationRequested();
            double progress = i / 64d;
            object? result = values[i];
            SRgba<float> color = result is SRgba<float> direct ? direct
                : result is string text && MapStyleColor.TryParse(text, out SRgba<float> parsed) ? parsed
                : throw new InvalidOperationException("Line gradient expression must produce a color.");
            if (!Unit(color.R) || !Unit(color.G) || !Unit(color.B) || !Unit(color.A))
            {
                throw new InvalidOperationException("Line gradient color components must be finite in [0,1].");
            }

            _stops[i] = new((float)progress, color);
        }

        cancellationToken.ThrowIfCancellationRequested();
        Stops = Array.AsReadOnly(_stops);
    }

    /// <summary>Gets65 immutable uniform samples; step/discontinuous expressions are not preserved exactly between samples.</summary>
    public IReadOnlyList<ColorStop2D> Stops { get; }

    /// <summary>Prepares native paint preserving nonuniform/clipped source fractions instead of recomputing tile-local distance.</summary>
    /// <param name="points">Distinct logical vertices matching the source metric snapshot.</param>
    /// <param name="metrics">Original source-relative fractions, matching each geometry vertex.</param>
    /// <param name="opacity">Independent finite opacity in [0,1].</param>
    /// <returns>Immutable prepared paint; must be charged/validated before frame writes by future style integration.</returns>
    public PaintGraph2D CreatePaint(ReadOnlySpan<Vector2> points, MapLineMetrics metrics, float opacity = 1)
    {
        ArgumentNullException.ThrowIfNull(metrics);
        if (!Unit(opacity))
        {
            throw new ArgumentOutOfRangeException(nameof(opacity));
        }

        if (points.Length != metrics.Progress.Count)
        {
            throw new ArgumentException("Geometry and source fraction counts must agree.", nameof(points));
        }

        var paint = PaintGraph2D.PolylineGradient(points, metrics.Progress.ToArray(), _stops, true);
        return PaintGraph2D.Opacity(opacity, paint);
    }

    private static bool Unit(float value) => float.IsFinite(value) && value >= 0 && value <= 1;
}
