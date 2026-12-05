using Lumyte.Graphics.Abstractions;

using Lumyte.Graphics.Pipelines;

namespace Lumyte.Graphics.RenderGraph;

/// <typeparam name="T">The T value.</typeparam>
/// <summary>Provides standalone RenderGraph functionality.</summary>
public sealed class RenderGraphBuffer<T> : RenderGraphResource
    where T : unmanaged
{
    internal RenderGraphBuffer(RenderGraph owner, GraphicsTemplateBuffer<T> symbol)
        : base(owner, symbol)
    {
    }

    /// <summary>Gets provides standalone RenderGraph functionality.</summary>
    public BufferDesc<T> Description => ((GraphicsTemplateBuffer<T>)Symbol).Description;
}
