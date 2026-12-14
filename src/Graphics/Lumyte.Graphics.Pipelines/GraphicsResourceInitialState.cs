using Lumyte.Graphics.Abstractions;

namespace Lumyte.Graphics.Pipelines;

/// <summary>Declares the native resource's initial state and preceding accesses.</summary>
/// <param name="State">The texture state, or Undefined for buffer resources.</param>
/// <param name="Scope">The preceding synchronization scope.</param>
public readonly record struct GraphicsResourceInitialState(TextureState State, BarrierScope Scope);
