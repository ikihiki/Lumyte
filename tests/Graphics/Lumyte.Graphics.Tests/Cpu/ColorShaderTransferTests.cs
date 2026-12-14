using Lumyte.Mathematics.Colors;
using Xunit;

namespace Lumyte.Graphics.Tests;

/// <summary>Checks merged color storage remains ordinary, unconverted C# wire data.</summary>
public sealed partial class ColorShaderTransferTests
{
    /// <summary>Encoded and linear wrappers need no generated codec, private-field accessors or color conversion.</summary>
    /// <param name="linear">Whether the input stores linear HDR components.</param>
    [Theory]
    [InlineData(false)]
    [InlineData(true)]
    public void ColorStorageCapturePreservesAuthoritativeBytes(bool linear)
    {
        if (linear)
        {
            CheckCapture(new LRgba<float>(-1, 2, 4, 0.5f), new(-1, 2, 4, 0.5f));
        }
        else
        {
            CheckCapture(new SRgba<float>(0.25f, 0.5f, 0.75f, 0.5f), new(0.25f, 0.5f, 0.75f, 0.5f));
        }
    }
}
