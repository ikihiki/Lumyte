using Lumyte.Mathematics.Colors;
using Xunit;

namespace Lumyte.UI.TextEditing.Tests;

/// <summary>Checks color admission before public state publication.</summary>
public sealed partial class ColorAdmissionTests
{
    /// <summary>All channels reject raw finite non-unit values without changing old state.</summary>
    /// <param name="invalid">The finite component outside the unit interval.</param>
    [Theory]
    [InlineData(-0.1f)]
    [InlineData(1.1f)]
    public void RejectsInvalidComponents(float invalid)
    {
        for (int component = 0; component < 4; component++)
        {
            float[] channels = [0, 0, 0, 1];
            channels[component] = invalid;
            var bad = new SRgba<float>(channels[0], channels[1], channels[2], channels[3]);
            ImeCandidateStyle original = ImeCandidateStyle.Default;
            SRgba<float> good = new(0, 0, 0, 1);
            Assert.Throws<ArgumentOutOfRangeException>(() => new ImeCandidateStyle { Background = bad, Foreground = good, SelectedBackground = good, SelectedForeground = good });
            Assert.Throws<ArgumentOutOfRangeException>(() => new ImeCandidateStyle { Background = good, Foreground = bad, SelectedBackground = good, SelectedForeground = good });
            Assert.Throws<ArgumentOutOfRangeException>(() => new ImeCandidateStyle { Background = good, Foreground = good, SelectedBackground = bad, SelectedForeground = good });
            Assert.Throws<ArgumentOutOfRangeException>(() => new ImeCandidateStyle { Background = good, Foreground = good, SelectedBackground = good, SelectedForeground = bad });
            Assert.Throws<ArgumentOutOfRangeException>(() => original with { Background = bad });
            Assert.Throws<ArgumentOutOfRangeException>(() => original with { Foreground = bad });
            Assert.Throws<ArgumentOutOfRangeException>(() => original with { SelectedBackground = bad });
            Assert.Throws<ArgumentOutOfRangeException>(() => original with { SelectedForeground = bad });
            Assert.Equal(ImeCandidateStyle.Default, original);
        }
    }
}
