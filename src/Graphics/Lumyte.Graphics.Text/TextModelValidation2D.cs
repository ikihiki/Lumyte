using System.Numerics;
using Lumyte.Mathematics.Colors;

namespace Lumyte.Graphics.Text;

internal static class TextModelValidation2D
{
    internal static void Finite(float value, string name)
    {
        if (!float.IsFinite(value))
        {
            throw new ArgumentOutOfRangeException(name);
        }
    }

    internal static void EnumValue<T>(T value, string name)
        where T : struct, Enum
    {
        if (!Enum.IsDefined(value))
        {
            throw new ArgumentOutOfRangeException(name);
        }
    }

    internal static void Color(SRgba<float> value, string name) => _ = Drawing2D.PaintGraph2D.Solid(value);

    internal static void Matrix(Matrix3x2 value, string name)
    {
        if (!float.IsFinite(value.M11) || !float.IsFinite(value.M12) || !float.IsFinite(value.M21) || !float.IsFinite(value.M22) || !float.IsFinite(value.M31) || !float.IsFinite(value.M32))
        {
            throw new ArgumentOutOfRangeException(name);
        }
    }
}
