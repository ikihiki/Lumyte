using Lumyte.Mathematics.Colors;
using Xunit;

namespace Lumyte.Mathematics.Tests;

/// <summary>Checks the complete CSS Color 4 palette against an independent standards fixture.</summary>
public sealed partial class CssColorsTests
{
    /// <summary>Concurrent reads never observe incomplete catalog publication or mutated entries.</summary>
    [Trait("Execution", "Integration")]
    [Fact]
    public void ConcurrentLookupMatchesIndependentFixture()
    {
        KeyValuePair<string, SRgba<byte>>[] expected = CreateExpected().ToArray();
        Parallel.For(0, 32, iteration =>
        {
            foreach ((string name, SRgba<byte> value) in expected)
            {
                string key = iteration % 2 == 0 ? name : name.ToUpperInvariant();
                Assert.True(CssColors.TryGet(key, out SRgba8 actual));
                Assert.Equal(value, actual.ToCodes());
                Assert.Equal(value, CssColors.All[key].ToCodes());
            }

            Assert.False(CssColors.TryGet("currentColor", out SRgba8 missing));
            Assert.Equal(default, missing);
        });
    }
}
