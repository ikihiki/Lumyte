using Lumyte.Graphics.Abstractions;

using Lumyte.Graphics.Pipelines;

namespace Lumyte.Graphics.RenderGraph;

/// <typeparam name="T">The T value.</typeparam>
/// <summary>Provides standalone RenderGraph functionality.</summary>
public sealed class RenderGraphShaderData<T> : RenderGraphResource
    where T : struct, IShaderArguments
{
    internal RenderGraphShaderData(RenderGraph owner, GraphicsTemplateShaderDataBuffer<T> symbol)
        : base(owner, symbol)
    {
    }
}
