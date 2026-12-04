using Lumyte.Graphics.Abstractions;

namespace Lumyte.Graphics.Pipelines;

/// <summary>Declares an externally observable resource state.</summary>
/// <param name="Field">The declared resource field.</param>
/// <param name="State">The final texture state, or Undefined for buffers.</param>
/// <param name="Scope">The final external access scope.</param>
public sealed record GraphicsResourceExport(GraphicsResourceField Field, TextureState State, BarrierScope Scope);
