namespace Lumyte.Graphics.Drawing2D.Tests;

/// <summary>Separates raw finite storage from drawing admission.</summary>
public sealed partial class DrawingColorAdmissionTests
{
    /// <summary>Provides out-of-unit finite values for every channel.</summary>
    /// <returns>The channel and rejected value.</returns>
    public static IEnumerable<object[]> InvalidComponents()
    {
        for (int component = 0; component < 4; component++)
        {
            foreach (float invalid in new[] { -0.01f, 1.01f })
            {
                yield return [component, invalid];
            }
        }
    }
}
