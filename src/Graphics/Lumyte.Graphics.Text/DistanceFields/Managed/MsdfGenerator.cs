#nullable enable
// Copyright (c) SeasonEngine and contributors.
// Licensed under the MIT License. Adapted from core/Msdfgen.cs at the pin in README.md.
using Season.MSDF;
using Range = Season.MSDF.Range;

namespace Lumyte.Graphics.Text.DistanceFields.Managed;

/// <summary>Generates distance fields using invocation-owned reusable query workspaces.</summary>
internal static class MsdfGenerator
{
    internal static void Generate(BitmapSection output, Shape shape, Projection projection, Range range,
        MSDFGeneratorConfig config, bool trueDistance, CancellationToken cancellationToken = default)
    {
        cancellationToken.ThrowIfCancellationRequested();
        var transformation = new SDFTransformation(projection, new DistanceMapping(range));
        output.Reorient(shape.GetYAxisOrientation());
        var finder = new ShapeDistanceFinder(shape);
        int direction = 1;
        for (int y = 0; y < output.Height; y++)
        {
            cancellationToken.ThrowIfCancellationRequested();
            int x = direction < 0 ? output.Width - 1 : 0;
            for (int column = 0; column < output.Width; column++, x += direction)
            {
                Vector2 origin = transformation.Unproject(new Vector2(x + 0.5, y + 0.5));
                Span<float> pixel = output.Pixel(x, y);
                if (trueDistance)
                {
                    MultiAndTrueDistance distance = finder.ComputeMultiAndTrueDistance(origin, config.OverlapSupport);
                    pixel[0] = (float)transformation.DistanceMapping.Map(distance.R);
                    pixel[1] = (float)transformation.DistanceMapping.Map(distance.G);
                    pixel[2] = (float)transformation.DistanceMapping.Map(distance.B);
                    pixel[3] = (float)transformation.DistanceMapping.Map(distance.A);
                }
                else
                {
                    MultiDistance distance = finder.ComputeMultiDistance(origin, config.OverlapSupport);
                    pixel[0] = (float)transformation.DistanceMapping.Map(distance.R);
                    pixel[1] = (float)transformation.DistanceMapping.Map(distance.G);
                    pixel[2] = (float)transformation.DistanceMapping.Map(distance.B);
                }
            }

            direction = -direction;
        }

        MsdfErrorCorrection.Correct(output, shape, transformation, config);
        cancellationToken.ThrowIfCancellationRequested();
    }
}
