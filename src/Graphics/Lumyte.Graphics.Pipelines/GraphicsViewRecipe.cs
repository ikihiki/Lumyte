using Lumyte.Graphics.Abstractions;

namespace Lumyte.Graphics.Pipelines;

internal static class GraphicsViewRecipe
{
    internal const int MaximumViews = 4096;

    internal static TextureViewDesc Normalize(TextureDesc texture, TextureViewDesc? description)
    {
        if ((texture.Usage & (TextureUsage.Sampled | TextureUsage.RenderAttachment)) == 0)
        {
            throw new ArgumentException("A declared view requires Sampled or RenderAttachment usage.");
        }

        description ??= new() { Dimension = texture.ArrayLayers == 1 ? TextureViewDimension.D2 : TextureViewDimension.D2Array };
        if (!Enum.IsDefined(description.Dimension) || description.BaseMipLevel >= texture.MipLevels || description.BaseArrayLayer >= texture.ArrayLayers)
        {
            throw new ArgumentException("Invalid declared view dimension or base subresource.");
        }

        uint mips = description.MipLevelCount ?? texture.MipLevels - description.BaseMipLevel;
        uint layers = description.ArrayLayerCount ?? description.Dimension switch
        {
            TextureViewDimension.D2 => 1U,
            TextureViewDimension.Cube => 6U,
            _ => texture.ArrayLayers - description.BaseArrayLayer,
        };
        bool cube = description.Dimension is TextureViewDimension.Cube or TextureViewDimension.CubeArray;
        if (mips == 0 || mips > texture.MipLevels - description.BaseMipLevel || layers == 0 || layers > texture.ArrayLayers - description.BaseArrayLayer ||
            (description.Dimension == TextureViewDimension.D2 && layers != 1) ||
            (description.Dimension == TextureViewDimension.Cube && layers != 6) ||
            (cube && (layers % 6 != 0 || texture.Width != texture.Height)))
        {
            throw new ArgumentException("Invalid declared view range or cube shape.");
        }

        return description with { MipLevelCount = mips, ArrayLayerCount = layers };
    }
}
