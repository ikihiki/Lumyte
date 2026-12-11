namespace Lumyte.Graphics.Drawing2D;

/// <summary>A process-unique immutable drawing packet identity; zero is invalid.</summary>
/// <param name="Value">The opaque registration value, never a native resource index.</param>
public readonly record struct DrawingPacketId2D(ulong Value);
