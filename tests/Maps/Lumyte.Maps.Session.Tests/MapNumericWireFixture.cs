using System.Buffers.Binary;
using System.Text;
using Lumyte.Maps.Mvt;

namespace Lumyte.Maps.Session.Tests;

/// <summary>Actual bounded MVT point tiles with float/double/int64/uint64/sint64 styling scalars.</summary>
internal static class MapNumericWireFixture
{
    internal static MapTileContent Decode(int kind)
    {
        string[] keys = ["radius", "scale", "angle", "alpha"];
        double[] values = [6, 2, 90, kind < 2 ? 0.5 : 1];
        var layer = new List<byte>();
        layer.AddRange(Bytes(1, "poi"u8.ToArray()));
        layer.AddRange(Scalar(15, 2));
        layer.AddRange(Scalar(5, 1024));
        foreach (string key in keys)
        {
            layer.AddRange(Bytes(3, Encoding.UTF8.GetBytes(key)));
        }

        foreach (double value in values)
        {
            layer.AddRange(Bytes(4, Number(kind, value)));
        }

        foreach ((ulong Id, uint X) point in new[] { (1UL, 384U), (2UL, 640U) })
        {
            byte[] tags = [0, 0, 1, 1, 2, 2, 3, 3];
            byte[] geometry = [9, .. Varint(point.X * 2), .. Varint(1024)];
            byte[] feature = [.. Scalar(1, point.Id), .. Scalar(3, 1), .. Bytes(2, tags), .. Bytes(4, geometry)];
            layer.AddRange(Bytes(2, feature));
        }

        return MvtDecoder.Decode(Bytes(3, layer.ToArray()), new("numeric-wire"), "v1");
    }

    internal static string Style(int kind, bool literal)
    {
        string alpha = literal ? kind < 2 ? "0.5" : "1" : "[\"get\",\"alpha\"]";
        string radius = literal ? "6" : "[\"get\",\"radius\"]";
        string scale = literal ? "2" : "[\"get\",\"scale\"]";
        string angle = literal ? "90" : "[\"get\",\"angle\"]";
        return "{\"version\":8,\"sources\":{\"osm\":{\"type\":\"vector\"}},\"layers\":[{\"id\":\"circles\",\"type\":\"circle\",\"source\":\"osm\",\"source-layer\":\"poi\",\"filter\":[\"==\",[\"id\"],1],\"paint\":{\"circle-radius\":" + radius + ",\"circle-color\":\"blue\",\"circle-opacity\":" + alpha + "}},{\"id\":\"icons\",\"type\":\"symbol\",\"source\":\"osm\",\"source-layer\":\"poi\",\"filter\":[\"==\",[\"id\"],2],\"layout\":{\"icon-image\":\"marker\",\"icon-size\":" + scale + ",\"icon-rotate\":" + angle + "},\"paint\":{\"icon-color\":\"#00ff00\",\"icon-opacity\":" + alpha + "}}]}";
    }

    private static byte[] Number(int kind, double value)
    {
        if (kind == 0)
        {
            byte[] bytes = new byte[5];
            bytes[0] = 21;
            BinaryPrimitives.WriteSingleLittleEndian(bytes.AsSpan(1), (float)value);
            return bytes;
        }

        if (kind == 1)
        {
            byte[] bytes = new byte[9];
            bytes[0] = 25;
            BinaryPrimitives.WriteDoubleLittleEndian(bytes.AsSpan(1), value);
            return bytes;
        }

        return Scalar(kind == 2 ? 4 : kind == 3 ? 5 : 6, (ulong)value * (kind == 4 ? 2UL : 1UL));
    }

    private static byte[] Scalar(int field, ulong value) => [.. Varint((ulong)(field * 8)), .. Varint(value)];

    private static byte[] Bytes(int field, byte[] value) => [.. Varint((ulong)((field * 8) + 2)), .. Varint((ulong)value.Length), .. value];

    private static byte[] Varint(ulong value)
    {
        var bytes = new List<byte>();
        while (value >= 128)
        {
            bytes.Add((byte)((value & 127) | 128));
            value >>= 7;
        }

        bytes.Add((byte)value);
        return bytes.ToArray();
    }
}
