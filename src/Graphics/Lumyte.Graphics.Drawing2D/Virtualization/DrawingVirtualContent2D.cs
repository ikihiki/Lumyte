using Lumyte.Graphics.Abstractions;

namespace Lumyte.Graphics.Drawing2D;

/// <summary>An immutable prepared tile scene and application metadata, independent of placement.</summary>
/// <typeparam name="TMetadata">Application-specific metadata that does not own GPU execution.</typeparam>
/// <param name="Scene">The prepared scene, owned by the enclosing virtual content lease.</param>
/// <param name="Width">Raster width.</param>
/// <param name="Height">Raster height.</param>
/// <param name="Format">Color storage format.</param>
/// <param name="Metadata">Metadata copied alongside the completed image.</param>
public sealed record DrawingVirtualContent2D<TMetadata>(DrawingScene2D Scene, uint Width, uint Height, TextureFormat Format, TMetadata Metadata);
