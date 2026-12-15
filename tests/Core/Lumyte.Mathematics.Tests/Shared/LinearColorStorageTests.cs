using System.Numerics;
using Lumyte.Mathematics.Colors;
using Xunit;

namespace Lumyte.Mathematics.Tests;

/// <summary>Verifies untagged storage and exact integer-code normalization.</summary>
public sealed partial class LinearColorStorageTests
{
    private static void Check<T>()
        where T : INumber<T>
    {
        var codes = LRgba<T>.FromRgba8Codes(1, 2, 3, 4);
        Assert.Equal(T.CreateChecked(3), codes.B);
        Assert.Equal(0x04010203u, codes.ToArgb32Codes());
        Assert.Equal(new LRgba<double>(0.25, 0.5, 0.75, 1), codes.NormalizeUnorm<double>(T.CreateChecked(4)));
        Assert.Equal(new LRgba<int>(1, 2, 3, 4), codes.ConvertChecked<int>());
    }
}
