using System.Reflection;
using Lumyte.Mathematics.Colors;
using Xunit;

namespace Lumyte.Mathematics.Tests;

/// <summary>Independent adversarial checks of the typed consumer contract.</summary>
public sealed partial class TypedColorApiReviewTests
{
    private static readonly Type[] _layouts =
    [
        typeof(SGray<>), typeof(SGrayAlpha<>), typeof(SRgb<>), typeof(SRgba<>),
        typeof(SBgr<>), typeof(SBgra<>), typeof(SArgb<>), typeof(SAbgr<>),
        typeof(LGray<>), typeof(LGrayAlpha<>), typeof(LRgb<>), typeof(LRgba<>),
        typeof(LBgr<>), typeof(LBgra<>), typeof(LArgb<>), typeof(LAbgr<>),
    ];

    private static void CheckPacked<TPixel>(TPixel pixel)
        where TPixel : IPackedColorPixel<TPixel>
    {
        foreach (ColorByteOrder order in Enum.GetValues<ColorByteOrder>())
        {
            byte[] bytes = Enumerable.Repeat((byte)0xA5, (2 * TPixel.ByteSize) + 1).ToArray();
            Color.WritePackedPixels<TPixel>(new[] { pixel, pixel }, bytes, order);
            Assert.Equal((byte)0xA5, bytes[^1]);
            var decoded = new TPixel[2];
            Color.ReadPackedPixels<TPixel>(bytes, decoded, order);
            Assert.Equal(new[] { pixel, pixel }, decoded);
        }

        Assert.DoesNotContain(typeof(TPixel).GetInterfaces(), contract => contract.IsGenericType && contract.GetGenericTypeDefinition() == typeof(IColorPixel<>));
    }

    private static void CheckParameters(MethodBase member)
    {
        foreach (ParameterInfo parameter in member.GetParameters())
        {
            CheckType(parameter.ParameterType);
        }
    }

    private static void CheckConstraints(Type argument)
    {
        foreach (Type constraint in argument.GetGenericParameterConstraints())
        {
            CheckType(constraint);
        }
    }

    private static void CheckType(Type type)
    {
        if (type.HasElementType)
        {
            CheckType(type.GetElementType()!);
            return;
        }

        if (type.IsGenericParameter)
        {
            return;
        }

        Assert.True(type.IsVisible, type.ToString());
        Assert.DoesNotContain("Rational", type.Name);
        Assert.DoesNotContain("TypedPixelLayout", type.Name);
        Assert.NotEqual("ColorPixelFormat", type.Name);
        Assert.DoesNotContain(type.Name.Split('`')[0], new[] { "Rgba", "Rgb", "Gray", "GrayAlpha", "Bgr", "Bgra", "Argb", "Abgr", "Hsla", "Hsva", "RawRgba", "Srgb8" });
        foreach (Type argument in type.GetGenericArguments())
        {
            CheckType(argument);
        }
    }
}
