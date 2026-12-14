using System.Numerics;

namespace Lumyte.Graphics.Drawing2D.RenderGraph;

internal readonly record struct DrawingPlacement2D(Vector4 Linear, Vector4 Offset, Vector4 ViewportLinear, Vector4 ViewportBounds);
