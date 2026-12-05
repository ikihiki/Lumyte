using Lumyte.Graphics.Abstractions;

namespace Lumyte.Graphics.Pipelines;

internal sealed record PipelineShaderBinding(GraphicsPipelineResource Resource, ulong Offset, ulong Count, bool ShaderData, ArgumentBufferAccess? Access, Action<PipelineBindingLookup>? Register, TextureViewDesc? View = null, bool BorrowedView = false);
