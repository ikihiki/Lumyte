#nullable enable
// Copyright (c) SeasonEngine and contributors.
// Licensed under the MIT License. Adapted from core/EdgeSegment.cs at the pin in README.md.
using Season.MSDF;

namespace Lumyte.Graphics.Text.DistanceFields.Managed;

internal static class QuadraticDistance
{
    internal static SignedDistance SignedDistance(EdgeSegment edge, Vector2 origin, out double param)
    {
        if (edge is not QuadraticSegment segment)
            return edge.SignedDistance(origin, out param);
        Vector2[] P = segment.P;
        Vector2 qa = P[0] - origin;
        Vector2 ab = P[1] - P[0];
        Vector2 br = P[2] - P[1] - ab;
        double a = Vector2Utils.DotProduct(br, br);
        double b = 3 * Vector2Utils.DotProduct(ab, br);
        double c = 2 * Vector2Utils.DotProduct(ab, ab) + Vector2Utils.DotProduct(qa, br);
        double d = Vector2Utils.DotProduct(qa, ab);
        Span<double> t = stackalloc double[3];
        int solutions = EquationSolver.SolveCubic(t, a, b, c, d);

        Vector2 epDir = segment.Direction(0);
        double minDistance = Arithmetic.NonZeroSign(Vector2Utils.CrossProduct(epDir, qa)) * qa.Length();
        param = -Vector2Utils.DotProduct(qa, epDir) / Vector2Utils.DotProduct(epDir, epDir);

        // Distance from B
        {
            double distance = (P[2] - origin).Length();
            if (distance < Math.Abs(minDistance))
            {
                epDir = segment.Direction(1);
                minDistance = Arithmetic.NonZeroSign(Vector2Utils.CrossProduct(epDir, P[2] - origin)) * distance;
                param = Vector2Utils.DotProduct(origin - P[1], epDir) / Vector2Utils.DotProduct(epDir, epDir);
            }
        }

        for (int i = 0; i < solutions; ++i)
        {
            if (t[i] > 0 && t[i] < 1)
            {
                Vector2 qe = qa + 2 * t[i] * ab + t[i] * t[i] * br;
                double distance = qe.Length();
                if (distance <= Math.Abs(minDistance))
                {
                    minDistance = Arithmetic.NonZeroSign(Vector2Utils.CrossProduct(ab + t[i] * br, qe)) * distance;
                    param = t[i];
                }
            }
        }

        if (param >= 0 && param <= 1)
            return new SignedDistance(minDistance, 0);

        if (param < .5)
            return new SignedDistance(minDistance, Math.Abs(Vector2Utils.DotProduct(
                segment.Direction(0).Normalize(), qa.Normalize())));
        else
            return new SignedDistance(minDistance, Math.Abs(Vector2Utils.DotProduct(
                segment.Direction(1).Normalize(), (P[2] - origin).Normalize())));
    }

}
