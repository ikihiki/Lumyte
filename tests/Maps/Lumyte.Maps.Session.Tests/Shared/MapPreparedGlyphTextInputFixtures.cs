using Lumyte.Resources;

namespace Lumyte.Maps.Session.Tests;

/// <summary>Prepared glyph runs remain distance masks through MapLibre text colors, point and line placement.</summary>
public sealed partial class MapVisualTests
{
    private sealed class GlyphTextStage(bool line) : IResourceSourceStage<MapTileContent>
    {
        public ValueTask<MapTileContent> BuildAsync(ResourceBuildContext context, CancellationToken cancellationToken)
        {
            var feature = new MapTileFeature(1, line ? MapGeometryType.LineString : MapGeometryType.Point, [line ? new([new(256, 512), new(768, 512)], false) : new([new(512, 512)], false)], [new("name", "AB")]);
            return ValueTask.FromResult(new MapTileContent([new("poi", 1024, [feature])], "v1", 65536, 65536));
        }

        public ValueTask ReleaseAsync(MapTileContent resource) => ValueTask.CompletedTask;
    }
}
