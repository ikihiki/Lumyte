namespace Lumyte.Maps;

/// <summary>A typed scalar attribute.</summary>
/// <param name="Name">Attribute name.</param>
/// <param name="Value">String, bool or a CLR numeric scalar; style consumers validate finiteness. Wire MVT preserves float/double/long/ulong.</param>
public readonly record struct MapTileAttribute(string Name, object Value);
