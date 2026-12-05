using Lumyte.Graphics.Drawing2D;
using Lumyte.Mathematics.Colors;

namespace Lumyte.Maps;

/// <summary>Independent OSM-tag-driven cartographic paints, not a CartoCSS interpreter or Carto compatibility promise.</summary>
public static class MapCartographicStyle
{
    /// <summary>Builds land, water, transport, structure and optional text passes with explicit painter priority.</summary>
    /// <param name="schemaId">The application's matching MVT schema identity.</param>
    /// <param name="version">An immutable style version.</param>
    /// <param name="pointLabels">Prepared point labels; earlier text passes get collision priority.</param>
    /// <param name="roadLabels">Prepared LineCenter or AlongLine road labels.</param>
    /// <param name="areaLabels">Prepared PolygonInterior labels for parks and buildings.</param>
    /// <returns>An independent general-purpose style using original string OSM tags.</returns>
    public static MapStyle Create(string schemaId, string version, MapLabelStyle? pointLabels = null, MapLabelStyle? roadLabels = null, MapLabelStyle? areaLabels = null)
    {
        var layers = new List<MapStyleLayer>
        {
            new("landuse", new(0.91f, 0.90f, 0.85f, 1)),
            new("landuse", new(0.68f, 0.82f, 0.60f, 1), rule: new MapStyleRule([new("landuse", "forest")])),
            new("landcover", new(0.76f, 0.86f, 0.65f, 1)),
            new("parks", new(0.76f, 0.88f, 0.68f, 1)),
            new("water", new(0.56f, 0.76f, 0.88f, 1)),
            new("aeroways", new(0.75f, 0.76f, 0.78f, 1)),
            new("buildings", new(0.83f, 0.81f, 0.78f, 1), rule: new MapStyleRule(minZoom: 13)),
            new("buildings", new(0.68f, 0.66f, 0.62f, 1), new StrokeStyle2D { Width = 0.5f }, rule: new MapStyleRule(minZoom: 16, geometryType: MapGeometryType.Polygon)),
        };
        RoadPaint[] roads = [
            new("motorway", new(0.92f, 0.55f, 0.59f, 1), 8, 5),
            new("trunk", new(0.96f, 0.68f, 0.54f, 1), 7, 7),
            new("primary", new(0.98f, 0.78f, 0.56f, 1), 6, 9),
            new("secondary", new(1, 0.90f, 0.63f, 1), 5, 10),
            new("tertiary", new(1, 0.97f, 0.80f, 1), 4, 12),
            new("residential", new(1, 1, 1, 1), 3, 13),
            new("unclassified", new(1, 1, 1, 1), 3, 13),
            new("service", new(1, 1, 1, 1), 2, 15),
            new("pedestrian", new(0.92f, 0.90f, 0.86f, 1), 2.5f, 14),
            new("footway", new(0.76f, 0.56f, 0.52f, 1), 1, 15),
            new("steps", new(0.76f, 0.56f, 0.52f, 1), 1.2f, 16),
            new("path", new(0.67f, 0.60f, 0.48f, 1), 1, 14),
            new("cycleway", new(0.33f, 0.51f, 0.76f, 1), 1, 14),
            new("track", new(0.67f, 0.60f, 0.48f, 1), 1.5f, 13),
            new("corridor", new(0.73f, 0.70f, 0.66f, 1), 1, 17),
            new("motorway_link", new(0.92f, 0.55f, 0.59f, 1), 3, 12),
            new("trunk_link", new(0.96f, 0.68f, 0.54f, 1), 3, 12),
            new("primary_link", new(0.98f, 0.78f, 0.56f, 1), 3, 12),
            new("secondary_link", new(1, 0.90f, 0.63f, 1), 3, 12),
        ];
        MapTileAttribute[] structures = [new("bridge", "yes"), new("tunnel", "yes"), new("tunnel", "building_passage"), new("tunnel", "covered")];
        layers.Add(new("roads", new(0.8f, 0.8f, 0.8f, 1), new StrokeStyle2D { Width = 1 }, rule: new MapStyleRule(minZoom: 14, excludedAttributes: roads.Select(road => new MapTileAttribute("highway", road.Name)).Concat(structures).ToArray())));
        foreach (string tunnel in new[] { "yes", "building_passage", "covered" })
        {
            layers.Add(new("roads", new(0.70f, 0.68f, 0.66f, 1), new StrokeStyle2D { Width = 1.5f }, rule: new MapStyleRule([new("tunnel", tunnel)], minZoom: 15), dash: new MapDashStyle([3, 3])));
        }

        // Casing all roads before interiors preserves same-level intersections.
        foreach (bool bridge in new[] { false, true })
        {
            for (int pass = 0; pass < 2; pass++)
            {
                foreach (RoadPaint road in roads.Reverse())
                {
                    bool path = road.Width <= 1.5f;
                    if (pass == 0 && path && !bridge)
                    {
                        continue;
                    }

                    MapTileAttribute[] required = bridge ? [new("highway", road.Name), new("bridge", "yes")] : [new("highway", road.Name)];
                    var rule = new MapStyleRule(required, minZoom: road.MinZoom, excludedAttributes: bridge ? [] : structures);
                    SRgba<float> color = pass == 0 ? new(0.60f, 0.57f, 0.54f, 1) : road.Color;
                    layers.Add(new("roads", color, new StrokeStyle2D { Width = road.Width + (pass == 0 ? 1.5f : 0), Join = LineJoin2D.Round, Cap = LineCap2D.Round }, rule: rule, dash: pass == 1 && path ? new MapDashStyle([2, 2]) : null));
                }
            }
        }

        layers.Add(new("railways", new(0.44f, 0.44f, 0.44f, 1), new StrokeStyle2D { Width = 3 }, rule: new MapStyleRule(minZoom: 10)));
        layers.Add(new("railways", new(1, 1, 1, 1), new StrokeStyle2D { Width = 1.5f }, rule: new MapStyleRule(minZoom: 10), dash: new MapDashStyle([6, 4])));
        layers.Add(new("waterways", new(0.56f, 0.76f, 0.88f, 1), new StrokeStyle2D { Width = 2 }, rule: new MapStyleRule(minZoom: 12)));
        layers.Add(new("boundaries", new(0.66f, 0.48f, 0.67f, 0.7f), new StrokeStyle2D { Width = 1 }, rule: new MapStyleRule(minZoom: 8), dash: new MapDashStyle([8, 3, 2, 3])));
        if (pointLabels is not null)
        {
            layers.Add(MapStyleLayer.Labels("poi", pointLabels));
        }

        if (roadLabels is not null)
        {
            layers.Add(MapStyleLayer.Labels("roads", roadLabels));
        }

        if (areaLabels is not null)
        {
            layers.Add(MapStyleLayer.Labels("parks", areaLabels));
            layers.Add(MapStyleLayer.Labels("buildings", areaLabels));
        }

        return new(schemaId, version, new(0.95f, 0.94f, 0.90f, 1), layers);
    }

    private readonly record struct RoadPaint(string Name, SRgba<float> Color, float Width, double MinZoom);
}
