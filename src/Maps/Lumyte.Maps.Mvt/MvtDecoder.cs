using System.Collections.Immutable;
using System.Runtime.InteropServices;
using System.Text;

namespace Lumyte.Maps.Mvt;

/// <summary>Bounded MVT 2 decoder with explicit fixture, base-geometry or cartographic layer selection.</summary>
public static class MvtDecoder
{
    /// <summary>The supported application schema, not a general OSM convention.</summary>
    public const string SchemaId = MapTileSchemaIds.Fixture;

    /// <summary>The supported OpenMapTiles water/building/transportation subset.</summary>
    public const string OpenMapTilesSchemaId = MapTileSchemaIds.OpenMapTilesBaseGeometry;

    private static readonly UTF8Encoding _utf8 = new(false, true);

    /// <summary>Decodes uncompressed bounded input, retaining no input references.</summary>
    /// <param name="input">An uncompressed MVT tile.</param>
    /// <param name="profile">Immutable registered limits.</param>
    /// <param name="sourceRevision">Observed snapshot revision.</param>
    /// <param name="schema">Explicit layer selection; never inferred from extension or geometry.</param>
    /// <returns>Immutable CPU content.</returns>
    public static MapTileContent Decode(ReadOnlyMemory<byte> input, MapTileLoadProfile profile, string sourceRevision = "", MvtSchema schema = MvtSchema.Fixture)
    {
        ArgumentNullException.ThrowIfNull(profile);
        ArgumentNullException.ThrowIfNull(sourceRevision);
        if (!Enum.IsDefined(schema))
        {
            throw new ArgumentOutOfRangeException(nameof(schema));
        }

        try
        {
            return DecodeCore(input, profile, sourceRevision, schema);
        }
        catch (Exception exception) when (exception is ProtoBuf.ProtoException or EndOfStreamException or OverflowException or InvalidOperationException)
        {
            throw new InvalidDataException("Malformed protobuf input.", exception);
        }
    }

    /// <summary>Decodes an owned byte array without copying the input.</summary>
    /// <param name="input">An uncompressed MVT tile.</param>
    /// <param name="profile">Immutable registered limits.</param>
    /// <param name="sourceRevision">Observed snapshot revision.</param>
    /// <param name="schema">Explicit layer selection; never inferred from extension or geometry.</param>
    /// <returns>Immutable CPU content.</returns>
    public static MapTileContent Decode(byte[] input, MapTileLoadProfile profile, string sourceRevision = "", MvtSchema schema = MvtSchema.Fixture)
    {
        ArgumentNullException.ThrowIfNull(input);
        return Decode((ReadOnlyMemory<byte>)input, profile, sourceRevision, schema);
    }

    private static MapTileContent DecodeCore(ReadOnlyMemory<byte> input, MapTileLoadProfile profile, string sourceRevision, MvtSchema schema)
    {
        var budget = new DecodeBudget(profile, input.Length);
        budget.Charge(256, false);
        budget.Charge(StringBytes(sourceRevision.Length));
        int count = Count(input, 26, budget);
        MapTileLayer[] layers = budget.Array<MapTileLayer>(count, 8);
        var reader = new MvtWireReader(input, budget);
        try
        {
            int index = 0;
            while (!reader.End)
            {
                int tag = reader.Tag();
                if (tag == 26)
                {
                    MapTileLayer? layer = Layer(reader.Message(), budget, schema);
                    if (layer is null)
                    {
                        continue;
                    }

                    for (int i = 0; i < index; i++)
                    {
                        Require(layers[i].Name != layer.Name, "Duplicate layer name.");
                    }

                    layers[index++] = layer;
                }
                else
                {
                    RejectKnownWire(tag, 3);
                    reader.Skip(tag & 7);
                }
            }

            if (index != layers.Length)
            {
                MapTileLayer[] selected = budget.Array<MapTileLayer>(index, 8);
                Array.Copy(layers, selected, index);
                layers = selected;
            }

            budget.Charge(48);
            return new MapTileContent(ImmutableCollectionsMarshal.AsImmutableArray(layers), sourceRevision, budget.Retained, budget.Total + input.Length);
        }
        finally
        {
            reader.Dispose();
        }
    }

    private static MapTileLayer? Layer(ReadOnlyMemory<byte> bytes, DecodeBudget budget, MvtSchema schema)
    {
        string? name = null;
        uint extent = 4096;
        bool hasExtent = false;
        bool version = false;
        int featureCount = Count(bytes, 18, budget);
        int keyCount = Count(bytes, 26, budget);
        int valueCount = Count(bytes, 34, budget);
        budget.Features(featureCount);
        string[] keys = budget.Array<string>(keyCount, 8, false);
        object[] values = budget.Array<object>(valueCount, 8, false);
        MapTileFeature[] features = budget.Array<MapTileFeature>(featureCount, 8);
        int keyIndex = 0;
        int valueIndex = 0;
        var reader = new MvtWireReader(bytes, budget);
        try
        {
            while (!reader.End)
            {
                int tag = reader.Tag();
                switch (tag)
                {
                    case 10:
                        Require(name is null, "Duplicate layer name field.");
                        name = String(reader.StringBytes(budget), budget);
                        break;
                    case 18:
                        reader.Message();
                        break;
                    case 26:
                        keys[keyIndex++] = String(reader.StringBytes(budget), budget);
                        break;
                    case 34:
                        values[valueIndex++] = Value(reader.Message(), budget);
                        break;
                    case 40:
                        Require(!hasExtent, "Duplicate extent.");
                        extent = reader.UInt32();
                        hasExtent = true;
                        break;
                    case 120:
                        Require(!version && reader.UInt32() == 2, "MVT version must be 2.");
                        version = true;
                        break;
                    default:
                        RejectKnownWire(tag, 1, 2, 3, 4, 5, 15);
                        reader.Skip(tag & 7);
                        break;
                }
            }

            Require(version && extent > 0 && !string.IsNullOrWhiteSpace(name), "Invalid layer name, extent or version.");
            if (schema == MvtSchema.OpenMapTilesCartography)
            {
                if (name is not ("transportation" or "building" or "water" or "landcover" or "landuse" or "park" or "waterway" or "boundary" or "place" or "poi" or "transportation_name" or "water_name"
                    or "housenumber" or "aerodrome_label" or "aeroway" or "mountain_peak"))
                {
                    return null;
                }
            }
            else if (schema == MvtSchema.OpenMapTilesBaseGeometry)
            {
                // Labels, POIs, landuse and other layers are deliberately outside this subset.
                // Their enclosing wire structure and attribute allocations are still bounded.
                if (name is not ("transportation" or "building" or "water"))
                {
                    return null;
                }
            }
            else
            {
                // Modern style import accepts arbitrary fixture layer names.
            }

            reader.Reset();
            int featureIndex = 0;
            while (!reader.End)
            {
                int tag = reader.Tag();
                if (tag == 18)
                {
                    features[featureIndex++] = Feature(reader.Message(), keys, values, name!, budget, schema);
                }
                else
                {
                    reader.Skip(tag & 7);
                }
            }

            budget.Charge(40);
            return new MapTileLayer(name!, extent, ImmutableCollectionsMarshal.AsImmutableArray(features));
        }
        finally
        {
            reader.Dispose();
        }
    }

    private static MapTileFeature Feature(ReadOnlyMemory<byte> bytes, string[] keys, object[] values, string layer, DecodeBudget budget, MvtSchema schema)
    {
        ulong? id = null;
        uint type = 0;
        bool hasType = false;
        int tagCount = RepeatedCount(bytes, 2, budget);
        int geometryCount = RepeatedCount(bytes, 4, budget);
        Require(tagCount % 2 == 0, "Odd tag index count.");
        uint[] tags = budget.Array<uint>(tagCount, 4, false);
        uint[] geometry = budget.Array<uint>(geometryCount, 4, false);
        int ti = 0;
        int gi = 0;
        var reader = new MvtWireReader(bytes, budget);
        try
        {
            while (!reader.End)
            {
                int tag = reader.Tag();
                switch (tag)
                {
                    case 8:
                        Require(id is null, "Duplicate feature ID.");
                        id = reader.Varint();
                        break;
                    case 24:
                        Require(!hasType, "Duplicate geometry type.");
                        type = reader.UInt32();
                        hasType = true;
                        break;
                    case 16:
                    case 18:
                        Repeated(ref reader, tag, tags, ref ti);
                        break;
                    case 32:
                    case 34:
                        Repeated(ref reader, tag, geometry, ref gi);
                        break;
                    default:
                        RejectKnownWire(tag, 1, 2, 3, 4);
                        reader.Skip(tag & 7);
                        break;
                }
            }

            bool validType = schema == MvtSchema.OpenMapTilesCartography
                ? layer switch
                {
                    "transportation" or "boundary" or "aeroway" => type is 2 or 3,
                    "water_name" or "transportation_name" or "mountain_peak" => type is 1 or 2,
                    "place" or "poi" or "housenumber" or "aerodrome_label" => type == 1,
                    "park" => type is 1 or 3,
                    "waterway" => type == 2,
                    _ => type == 3,
                }
                : layer == "transportation" ? type is 2 or 3 : layer == "poi" ? type == 1 : layer is "roads" or "railways" or "waterways" or "boundaries" ? type == 2 : type == 3;
            Require(hasType && (schema == MvtSchema.Fixture ? type is >= 1 and <= 3 : validType), $"Layer '{layer}' geometry type {type} does not match schema {schema}.");
            MapTileAttribute[] attributes = budget.Array<MapTileAttribute>(tagCount / 2, 16);
            string[] attributeNames = budget.Array<string>(attributes.Length, 8, false);
            for (int i = 0; i < attributes.Length; i++)
            {
                uint key = tags[i * 2];
                uint value = tags[(i * 2) + 1];
                Require(key < keys.Length && value < values.Length, "Tag index out of range.");
                attributeNames[i] = keys[key];
                attributes[i] = new MapTileAttribute(keys[key], values[value]);
            }

            Array.Sort(attributeNames, StringComparer.Ordinal);
            for (int i = 1; i < attributeNames.Length; i++)
            {
                Require(attributeNames[i - 1] != attributeNames[i], "Duplicate feature attribute.");
            }

            ImmutableArray<MapTilePath> paths = Geometry(geometry, (MapGeometryType)type, budget);
            budget.Charge(56);
            return new MapTileFeature(id, (MapGeometryType)type, paths, ImmutableCollectionsMarshal.AsImmutableArray(attributes));
        }
        finally
        {
            reader.Dispose();
        }
    }

    private static ImmutableArray<MapTilePath> Geometry(uint[] commands, MapGeometryType type, DecodeBudget budget)
    {
        if (type == MapGeometryType.Point)
        {
            int count = WalkPoints(commands, null, budget);
            MapPoint[] points = budget.Array<MapPoint>(count, 8);
            WalkPoints(commands, points, budget);
            MapTilePath[] pointPaths = budget.Array<MapTilePath>(1, 8);
            budget.Charge(32);
            pointPaths[0] = new(ImmutableCollectionsMarshal.AsImmutableArray(points), false);
            return ImmutableCollectionsMarshal.AsImmutableArray(pointPaths);
        }

        int pathCount = Walk(commands, type, null, budget);
        MapTilePath[] paths = budget.Array<MapTilePath>(pathCount, 8);
        Walk(commands, type, paths, budget);
        return ImmutableCollectionsMarshal.AsImmutableArray(paths);
    }

    private static int WalkPoints(uint[] commands, MapPoint[]? points, DecodeBudget budget)
    {
        int cursor = 0;
        int x = 0;
        int y = 0;
        int index = 0;
        while (cursor < commands.Length)
        {
            uint command = commands[cursor++];
            uint count = command >> 3;
            Require((command & 7) == 1 && count > 0 && count <= (commands.Length - cursor) / 2, "Invalid point MoveTo count.");
            if (points is null)
            {
                budget.Vertices(checked((int)count));
            }

            for (uint i = 0; i < count; i++)
            {
                ReadPoint(commands, ref cursor, ref x, ref y);
                if (points is not null)
                {
                    points[index] = new(x, y);
                }

                index = checked(index + 1);
            }
        }

        Require(index > 0, "Empty point geometry.");
        return index;
    }

    private static int Walk(uint[] commands, MapGeometryType type, MapTilePath[]? paths, DecodeBudget budget)
    {
        int cursor = 0;
        int x = 0;
        int y = 0;
        int pathIndex = 0;
        while (cursor < commands.Length)
        {
            Require(commands[cursor++] == 9, "Each path starts with one MoveTo.");
            ReadPoint(commands, ref cursor, ref x, ref y);
            MapPoint first = new(x, y);
            Require(cursor < commands.Length, "Missing LineTo.");
            uint line = commands[cursor++];
            uint count = line >> 3;
            Require((line & 7) == 2 && count > 0 && count <= (commands.Length - cursor) / 2, "Invalid LineTo count.");
            int vertices = checked((int)count + 1);
            if (paths is null)
            {
                budget.Vertices(vertices);
            }

            MapPoint[]? points = paths is null ? null : budget.Array<MapPoint>(vertices, 8);
            if (points is not null)
            {
                points[0] = first;
            }

            Int128 area = 0;
            MapPoint previous = first;
            for (int i = 1; i < vertices; i++)
            {
                ReadPoint(commands, ref cursor, ref x, ref y);
                MapPoint point = new(x, y);
                Require(point != previous, "Zero length segment.");
                area += ((Int128)previous.X * point.Y) - ((Int128)point.X * previous.Y);
                previous = point;
                if (points is not null)
                {
                    points[i] = point;
                }
            }

            bool hole = false;
            if (type == MapGeometryType.Polygon)
            {
                Require(vertices >= 3 && previous != first && cursor < commands.Length && commands[cursor++] == 15, "Invalid polygon closure.");
                area += ((Int128)previous.X * first.Y) - ((Int128)first.X * previous.Y);
                Require(area != 0, "Degenerate ring.");
                hole = area < 0;
                Require(!hole || pathIndex > 0, "Interior ring precedes exterior.");
            }

            if (paths is not null)
            {
                budget.Charge(32);
                paths[pathIndex] = new MapTilePath(ImmutableCollectionsMarshal.AsImmutableArray(points!), hole);
            }

            pathIndex++;
        }

        Require(pathIndex > 0, "Empty geometry.");
        return pathIndex;
    }

    private static void ReadPoint(uint[] commands, ref int cursor, ref int x, ref int y)
    {
        Require(cursor <= commands.Length - 2, "Truncated point.");
        uint dx = commands[cursor++];
        uint dy = commands[cursor++];
        long nextX = (long)x + (int)((dx >> 1) ^ (uint)-(int)(dx & 1));
        long nextY = (long)y + (int)((dy >> 1) ^ (uint)-(int)(dy & 1));
        Require(nextX is >= int.MinValue and <= int.MaxValue && nextY is >= int.MinValue and <= int.MaxValue, "Coordinate overflow.");
        x = (int)nextX;
        y = (int)nextY;
    }

    private static object Value(ReadOnlyMemory<byte> bytes, DecodeBudget budget)
    {
        var reader = new MvtWireReader(bytes, budget);
        try
        {
            object? value = null;
            while (!reader.End)
            {
                int tag = reader.Tag();
                Require(value is null, "MVT value must have exactly one typed field.");
                budget.Charge(24);
                value = tag switch
                {
                    10 => String(reader.StringBytes(budget), budget),
                    21 => reader.Single(),
                    25 => reader.Double(),
                    32 => reader.Int64(),
                    40 => reader.Varint(),
                    48 => reader.SignedInt64(),
                    56 => Boolean(reader.Varint()),
                    _ => throw new InvalidDataException("Unknown attribute value type."),
                };
            }

            return value ?? throw new InvalidDataException("Empty attribute value.");
        }
        finally
        {
            reader.Dispose();
        }
    }

    private static bool Boolean(ulong value) => value <= 1 ? value != 0 : throw new InvalidDataException("Invalid bool.");

    private static string String(ReadOnlySpan<byte> bytes, DecodeBudget budget)
    {
        budget.Attributes(bytes.Length);
        int chars;
        try
        {
            chars = _utf8.GetCharCount(bytes);
        }
        catch (DecoderFallbackException exception)
        {
            throw new InvalidDataException("Invalid UTF8.", exception);
        }

        budget.Charge(StringBytes(chars));
        return _utf8.GetString(bytes);
    }

    private static long StringBytes(int chars) => (26L + (chars * 2L) + 7) & ~7L;

    private static int Count(ReadOnlyMemory<byte> bytes, int expected, DecodeBudget budget)
    {
        var reader = new MvtWireReader(bytes, budget);
        try
        {
            int count = 0;
            while (!reader.End)
            {
                int tag = reader.Tag();
                if (tag == expected)
                {
                    count++;
                }

                reader.Skip(tag & 7);
            }

            return count;
        }
        finally
        {
            reader.Dispose();
        }
    }

    private static int RepeatedCount(ReadOnlyMemory<byte> bytes, int field, DecodeBudget budget)
    {
        var reader = new MvtWireReader(bytes, budget);
        try
        {
            int count = 0;
            while (!reader.End)
            {
                int tag = reader.Tag();
                if (tag == (field << 3))
                {
                    reader.UInt32();
                    count++;
                }
                else if (tag == ((field << 3) | 2))
                {
                    count += reader.PackedCount();
                }
                else
                {
                    reader.Skip(tag & 7);
                }
            }

            return count;
        }
        finally
        {
            reader.Dispose();
        }
    }

    private static void Repeated(ref MvtWireReader reader, int tag, uint[] target, ref int index)
    {
        if ((tag & 7) == 0)
        {
            target[index++] = reader.UInt32();
        }
        else
        {
            reader.Packed(target, ref index);
        }
    }

    private static void RejectKnownWire(int tag, params ReadOnlySpan<int> fields)
        => Require(!fields.Contains(tag >> 3), "Wrong wire type for known field.");

    private static void Require(bool valid, string message)
    {
        if (!valid)
        {
            throw new InvalidDataException(message);
        }
    }
}
