#nullable enable
// Copyright (c) SeasonEngine and contributors.
// Licensed under the MIT License.
// https://github.com/SeasonRealms/SeasonMSDF

using Season.MSDF;
using Range = Season.MSDF.Range;

namespace Lumyte.Graphics.Text.DistanceFields.Managed;

/// <summary>
/// Bilinear interpolation of bitmap pixel values.
/// Mirrors msdfgen's bitmap-interpolation.hpp.
/// </summary>
internal static class BitmapInterpolation
{
    /// <summary>
    /// Performs bilinear interpolation at position 'pos' in the bitmap.
    /// Writes N interpolated channel values into 'output'.
    /// </summary>
    public static void Interpolate(Span<float> output, BitmapSection bitmap, Vector2 pos)
    {
        int w = bitmap.Width;
        int h = bitmap.Height;
        int n = bitmap.Channels;

        pos.X = Arithmetic.Clamp(pos.X, (double)w);
        pos.Y = Arithmetic.Clamp(pos.Y, (double)h);
        pos -= new Vector2(0.5);

        int l = (int)Math.Floor(pos.X);
        int b = (int)Math.Floor(pos.Y);
        int r = l + 1;
        int t = b + 1;
        double lr = pos.X - l;
        double bt = pos.Y - b;

        l = Math.Clamp(l, 0, w - 1);
        r = Math.Clamp(r, 0, w - 1);
        b = Math.Clamp(b, 0, h - 1);
        t = Math.Clamp(t, 0, h - 1);

        for (int i = 0; i < n && i < output.Length; ++i)
        {
            output[i] = (float)Arithmetic.Mix(
                Arithmetic.Mix(bitmap[l, b][i], bitmap[r, b][i], lr),
                Arithmetic.Mix(bitmap[l, t][i], bitmap[r, t][i], lr),
                bt);
        }
    }
}
