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

    internal static void Color(SRgba<float> value, string name)
    {
        Unit(value.R, name);
        Unit(value.G, name);
        Unit(value.B, name);
        Unit(value.A, name);
    }

    internal static void Matrix(Matrix3x2 value, string name)
    {
        if (!float.IsFinite(value.M11) || !float.IsFinite(value.M12) || !float.IsFinite(value.M21) || !float.IsFinite(value.M22) || !float.IsFinite(value.M31) || !float.IsFinite(value.M32))
        {
            throw new ArgumentOutOfRangeException(name);
        }
    }

    private static void Unit(float value, string name)
    {
        Finite(value, name);
        if (value < 0 || value > 1)
        {
            throw new ArgumentOutOfRangeException(name, "The value must be between zero and one.");
        }
    }
}
