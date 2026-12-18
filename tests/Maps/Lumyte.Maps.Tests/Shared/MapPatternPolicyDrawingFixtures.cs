using Lumyte.Resources;

namespace Lumyte.Maps.Session.Tests;

/// <summary>Discrete image selection and continuous legacy alpha reach native fill, line and background paint.</summary>
public sealed partial class MapVisualTests
{
    private sealed class PatternPolicyTiles() : MapTileSet("cartographic-gpu", "v1", "cartographic-gpu", 0, 4, "bounded integer/fractional policy fixture", new("cartographic-gpu"))
    {
        public override ResourceKey<MapTileContent> GetKey(MapTileId id) => new("cartographic-gpu/tile");
    }
}
