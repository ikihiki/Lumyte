using Lumyte.Mathematics.Colors;

namespace Lumyte.UI.Tests;

/// <summary>Independent regressions for unit-color animation admission.</summary>
public sealed partial class ReviewColorAdmissionTests
{
    private static SRgba<float> Invalid(int component, float invalid)
    {
        float[] channels = [0.25f, 0.5f, 0.75f, 1];
        channels[component] = invalid;
        return new(channels[0], channels[1], channels[2], channels[3]);
    }
}
