using System.Numerics;
using Xunit;

namespace Lumyte.Graphics.Drawing.Tests;

/// <summary>Checks geometry and portable shader artifacts without requiring a GPU.</summary>
public sealed partial class DrawingTests
{
    private static void AssertPositiveWinding(DrawingVertex[] vertices)
    {
        for (int i = 0; i < vertices.Length; i += 3)
        {
            var cross = Vector3.Cross(vertices[i + 1].Position - vertices[i].Position, vertices[i + 2].Position - vertices[i].Position);
            Assert.True(cross.Z > 0);
        }
    }
}
