namespace Lumyte.Graphics.Drawing2D;

/// <summary>A double precision camera; zoom must be finite and positive.</summary>
/// <param name="OriginX">Horizontal world origin.</param>
/// <param name="OriginY">Vertical world origin.</param>
/// <param name="Zoom">Logical pixels per world unit.</param>
public readonly record struct DrawingCamera2D(double OriginX, double OriginY, double Zoom);
