using Lumyte.Graphics.Abstractions;

namespace Lumyte.Graphics.Pipelines;

/// <summary>Immutable history declarations shared by independent sessions.</summary>
public sealed class GraphicsSessionLayout
{
    internal GraphicsSessionLayout(object identity, TextureDesc[] descriptions)
    {
        (Identity, Descriptions) = (identity, descriptions);
    }

    internal object Identity
    {
        get;
    }

    internal TextureDesc[] Descriptions
    {
        get;
    }
}
