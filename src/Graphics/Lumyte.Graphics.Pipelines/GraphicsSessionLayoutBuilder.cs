using Lumyte.Graphics.Abstractions;

namespace Lumyte.Graphics.Pipelines;

/// <summary>Declares history images before any session allocates native storage.</summary>
public sealed class GraphicsSessionLayoutBuilder
{
    private readonly object _identity = new();
    private readonly HashSet<string> _names = new(StringComparer.Ordinal);
    private readonly List<TextureDesc> _descriptions = [];
    private bool _built;

    /// <summary>Declares an image with a frozen description and a unique diagnostic name.</summary>
    /// <returns>The completed operation or declared value.</returns>
    /// <param name="name">The unique diagnostic name.</param>
    /// <param name="description">The immutable image description.</param>
    public GraphicsHistoryTextureSlot HistoryTexture(string name, TextureDesc description)
    {
        if (_built)
        {
            throw new InvalidOperationException("Layout is already built.");
        }

        ArgumentException.ThrowIfNullOrWhiteSpace(name);
        ArgumentNullException.ThrowIfNull(description);
        if (description.Width == 0 || description.Height == 0 || description.MipLevels == 0 || description.ArrayLayers == 0 || description.Usage == 0)
        {
            throw new ArgumentException("History requires a nonempty texture description.", nameof(description));
        }

        if (!_names.Add(name))
        {
            throw new ArgumentException("Duplicate history name.", nameof(name));
        }

        var slot = new GraphicsHistoryTextureSlot(_identity, _descriptions.Count);
        _descriptions.Add(description with
        {
        });
        return slot;
    }

    /// <summary>Freezes this builder; declarations cannot subsequently change.</summary>
    /// <returns>The completed operation or declared value.</returns>
    public GraphicsSessionLayout Build()
    {
        if (_built)
        {
            throw new InvalidOperationException("Layout is already built.");
        }

        _built = true;
        return new(_identity, [.. _descriptions]);
    }
}
