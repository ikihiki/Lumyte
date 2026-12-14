using Lumyte.Graphics.Abstractions;

namespace Lumyte.Graphics.Pipelines;

internal readonly record struct GraphicsPipelineUse(GraphicsPipelineResource Resource, TextureState State, BarrierScope Scope, bool Discard = false, IReadOnlyList<PipelineShaderBinding>? Bindings = null);
