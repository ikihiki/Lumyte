using System.Globalization;
using System.Reflection;
using Lumyte.Mathematics.Colors;
using Xunit;

namespace Lumyte.Mathematics.Tests;

/// <summary>Independent standards-derived receiver matrix and precomputed getter checks.</summary>
public sealed partial class NamedColorExtensionTests
{
    /// <summary>Closed receivers, not a generic numeric guess, define the complete supported surface.</summary>
    [Fact]
    public void EveryClosedReceiverHasExactlyItsValidNamesAndValues()
    {
        Dictionary<string, SRgba<byte>> colors = CssColorsTests.CreateExpected();
        Dictionary<Type, string> matrix = ReceiverMatrix();
        Type[] containers = typeof(SRgba<>).Assembly.GetExportedTypes().Where(IsContainer).ToArray();
        Assert.DoesNotContain(typeof(SRgba<>).Assembly.GetExportedTypes(), t => t.IsPublic && t.Name.Contains("NamedColors", StringComparison.Ordinal) && !IsContainer(t));
        Assert.Equal(114, matrix.Count);
        Assert.Equal(matrix.Values.Order(), containers.Select(t => t.Name).Order());
        foreach ((Type receiver, string containerName) in matrix)
        {
            Type container = Assert.Single(containers, t => t.Name == containerName);
            Assert.True(container.IsAbstract && container.IsSealed && !container.IsGenericType);
            Assert.Empty(container.GetFields(Declared));
            MethodInfo[] getters = container.GetMethods(Declared);
            Assert.DoesNotContain(receiver.GetProperties(Declared), p => colors.ContainsKey(p.Name.ToLowerInvariant()));
            Assert.DoesNotContain(receiver.GetFields(Declared), f => colors.ContainsKey(f.Name.ToLowerInvariant()));
            bool raw = receiver.Name.StartsWith("Raw", StringComparison.Ordinal);
            bool gray = receiver.Name.Contains("Gray", StringComparison.Ordinal);
            bool alpha = receiver.Name.Contains("GrayAlpha", StringComparison.Ordinal) || receiver.Name.Contains("Rgba", StringComparison.Ordinal) || receiver.Name.Contains("Bgra", StringComparison.Ordinal) || receiver.Name.Contains("Argb", StringComparison.Ordinal) || receiver.Name.Contains("Abgr", StringComparison.Ordinal) || receiver.Name.StartsWith("SH", StringComparison.Ordinal);
            string[] expected = colors.Where(pair => (alpha || pair.Value.A == 255) && (!gray || (pair.Value.R == pair.Value.G && pair.Value.G == pair.Value.B)))
                .SelectMany(pair => raw ? new[] { "s" + pair.Key, "l" + pair.Key } : new[] { pair.Key }).Order().ToArray();
            Assert.Equal(expected, getters.Select(m => m.Name[4..].ToLowerInvariant()).Order());
            foreach (MethodInfo getter in getters)
            {
                Assert.StartsWith("get_", getter.Name);
                Assert.Equal(receiver, getter.ReturnType);
                Assert.Empty(getter.GetParameters());
                Assert.False(getter.IsGenericMethod);
                AssertReadonlyFieldCopy(getter);
                string name = getter.Name[4..].ToLowerInvariant();
                bool linear = raw ? name[0] == 'l' : receiver.Name[0] == 'L';
                SRgba<byte> codes = colors[raw ? name[1..] : name];
                object actual = getter.Invoke(null, null)!;
                if (raw)
                {
                    Assert.Equal(Packed(receiver.Name, codes, linear), Convert.ToUInt64(receiver.GetProperty("PackedValue")!.GetValue(actual), CultureInfo.InvariantCulture));
                }
                else if (receiver.Name.StartsWith("SH", StringComparison.Ordinal))
                {
                    CheckModel(receiver, actual, codes);
                }
                else
                {
                    Type scalar = receiver == typeof(SRgba8) ? typeof(byte) : receiver.GetGenericArguments()[0];
                    PropertyInfo[] components = receiver.GetProperties(BindingFlags.Public | BindingFlags.Instance | BindingFlags.DeclaredOnly).Where(p => p.Name is "R" or "G" or "B" or "A" or "Value").ToArray();
                    Assert.Equal(gray ? (alpha ? 2 : 1) : (alpha ? 4 : 3), components.Length);
                    foreach (PropertyInfo property in components)
                    {
                        byte code = property.Name switch { "G" => codes.G, "B" => codes.B, "A" => codes.A, _ => codes.R };
                        Assert.Equal(Component(scalar, code, linear && property.Name != "A"), property.GetValue(actual));
                    }
                }
            }
        }
    }

    /// <summary>Ordinary source syntax resolves actual static extension properties.</summary>
    [Fact]
    public void StaticExtensionSyntaxPreservesCodeAndNormalizedSemantics()
    {
        Assert.Equal(new SRgb<byte>(255, 0, 0), SRgb<byte>.Red);
        Assert.Equal(new SRgba<float>(1, 0, 0, 1), SRgba<float>.Red);
        Assert.Equal(new LRgba<float>(1, 0, 0, 1), LRgba<float>.Red);
        Assert.Equal((sbyte)127, SRgba<sbyte>.Red.R);
        Assert.Equal((short)32767, LRgba<short>.Red.R);
        Assert.Equal((ushort)65535, SRgb<ushort>.Red.R);
        Assert.NotEqual(SRgba<float>.Green, SRgba<float>.Lime);
        Assert.Equal(SRgba<float>.Aqua, SRgba<float>.Cyan);
        Assert.Equal(default, SRgba<float>.Transparent);
        Assert.Equal((ushort)0xf800, RawRgb565.SRed.PackedValue);
    }

    /// <summary>Direct normalized getters and mixed-case lookup agree on the published color.</summary>
    [Fact]
    public void DirectGetterAndMixedCaseLookupAgree()
    {
        SRgba<float> direct = SRgba<float>.CornflowerBlue;
        Assert.Equal(new SRgba<float>(100 / 255f, 149 / 255f, 237 / 255f, 1), direct);
        Assert.True(CssColors.TryGet("CoRnFlOwErBlUe", out SRgba8 found));
        Assert.Equal(new SRgba8(100, 149, 237), found);
        Assert.Equal(direct, (SRgba<float>)found);
    }
}
