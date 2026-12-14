namespace Lumyte.Maps.Sample;

internal static class TokyoStyle
{
    // The sample supplies the vector source and Japanese label layouts locally.
    internal const string Json = """
        {
          "version": 8,
          "sources": {"openmaptiles": {"type": "vector"}},
          "layers": [
            {"id":"paper","type":"background","paint":{"background-color":"#f7f5ef"}},
            {"id":"landuse","type":"fill","source":"openmaptiles","source-layer":"landuse","paint":{"fill-color":"#eeeae4"}},
            {"id":"shops","type":"fill","source":"openmaptiles","source-layer":"landuse","filter":["in","class","commercial","retail"],"paint":{"fill-color":"#f4e5df"}},
            {"id":"landcover","type":"fill","source":"openmaptiles","source-layer":"landcover","paint":{"fill-color":"#c8e3c1"}},
            {"id":"parks","type":"fill","source":"openmaptiles","source-layer":"park","paint":{"fill-color":"#b7dfb5"}},
            {"id":"ridges","type":"line","source":"openmaptiles","source-layer":"mountain_peak","paint":{"line-color":"#9d917c","line-width":1}},
            {"id":"water","type":"fill","source":"openmaptiles","source-layer":"water","paint":{"fill-color":"#9dcfe7"}},
            {"id":"rivers","type":"line","source":"openmaptiles","source-layer":"waterway","paint":{"line-color":"#83c3e1","line-width":2}},
            {"id":"buildings","type":"fill","source":"openmaptiles","source-layer":"building","paint":{"fill-color":"#d8d3cc"}},
            {"id":"airport","type":"fill","source":"openmaptiles","source-layer":"aeroway","paint":{"fill-color":"#d6dce5"}},
            {"id":"runways","type":"line","source":"openmaptiles","source-layer":"aeroway","paint":{"line-color":"#a3aec1","line-width":4}},
            {"id":"plazas","type":"fill","source":"openmaptiles","source-layer":"transportation","paint":{"fill-color":"#fffaf0"}},
            {"id":"streets","type":"line","source":"openmaptiles","source-layer":"transportation","filter":["==","$type","LineString"],"paint":{"line-color":"#ffffff","line-width":2}},
            {"id":"main-casing","type":"line","source":"openmaptiles","source-layer":"transportation","filter":["in","class","motorway","trunk","primary","secondary"],"paint":{"line-color":"#d9ac77","line-width":6}},
            {"id":"main","type":"line","source":"openmaptiles","source-layer":"transportation","filter":["in","class","motorway","trunk","primary","secondary"],"paint":{"line-color":"#ffe2a1","line-width":4}},
            {"id":"rail","type":"line","source":"openmaptiles","source-layer":"transportation","filter":["in","class","rail","transit"],"paint":{"line-color":"#77758c","line-width":1.5}},
            {"id":"boundary","type":"line","source":"openmaptiles","source-layer":"boundary","paint":{"line-color":"#a478ab","line-width":1,"line-opacity":0.7,"line-dasharray":[5,4]}},
            {"id":"stations","type":"circle","source":"openmaptiles","source-layer":"poi","filter":["in","class","railway","bus","subway"],"paint":{"circle-color":"#3267a4","circle-radius":3}},
            {"id":"sights","type":"circle","source":"openmaptiles","source-layer":"poi","filter":["in","class","museum","attraction","park","monument"],"paint":{"circle-color":"#af5670","circle-radius":2.5}}
          ]
        }
        """;
}
