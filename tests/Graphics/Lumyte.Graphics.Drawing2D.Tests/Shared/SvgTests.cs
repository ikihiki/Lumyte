using System.Text;
using Lumyte.Graphics.Svg;
using Xunit;

namespace Lumyte.Graphics.Drawing2D.Tests;

/// <summary>Exercises real usvg parsing through existing 2D command and geometry compilation.</summary>
[Trait("Execution", "Integration")]
public sealed partial class SvgTests
{
    private static SvgDocument2D Parse(string xml) => SvgDocument2D.Parse(Encoding.UTF8.GetBytes(xml));
}
