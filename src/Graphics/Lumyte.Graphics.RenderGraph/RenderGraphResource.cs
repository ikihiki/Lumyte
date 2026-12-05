namespace Lumyte.Graphics.RenderGraph;

/// <summary>Provides standalone RenderGraph functionality.</summary>
public abstract class RenderGraphResource
{
    internal RenderGraphResource(RenderGraph owner, object symbol)
    {
        Owner = owner;
        Symbol = symbol;
    }

    internal RenderGraph Owner
    {
        get;
    }

    internal object Symbol
    {
        get;
    }
}
