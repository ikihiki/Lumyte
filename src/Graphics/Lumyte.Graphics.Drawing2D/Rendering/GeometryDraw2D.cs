using Lumyte.Graphics.Abstractions;

namespace Lumyte.Graphics.Drawing2D;

internal readonly record struct GeometryDraw2D(ScissorRect Bounds, bool Interior, uint[]? Primitives = null);
