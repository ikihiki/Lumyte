using System.Buffers.Binary;
using StbImageNext;
using StbImageNext.Decoders;

namespace Lumyte.Maps.Images.Stb;

/// <summary>Optional managed PNG adapter with bounded sprite preparation outside recording.</summary>
public static class MapLibreSpritePng
{
    private static readonly uint[] _crcTable = CreateCrcTable();

    /// <summary>Validates and decodes a noninterlaced8-bit sprite PNG into an independent CPU owner.</summary>
    /// <param name="manifest">Metadata with independently bounded expected dimensions.</param>
    /// <param name="png">At most16Mi encoded bytes; do not mutate concurrently during copying.</param>
    /// <param name="maxWorkingBytes">Conservative encoded copy +8 RGBA capacities +manifest +4Mi scratch allowance.</param>
    /// <param name="cancellationToken">Stop signal through validation and decoder stream reads.</param>
    /// <returns>Owned RGBA8 pixels, independent of encoded data and decoder lifetime.</returns>
    public static MapLibreSpritePixels Decode(MapLibreSpriteManifest manifest, ReadOnlySpan<byte> png, long maxWorkingBytes, CancellationToken cancellationToken = default)
    {
        ArgumentNullException.ThrowIfNull(manifest);
        cancellationToken.ThrowIfCancellationRequested();
        long reservation = checked(png.Length + (8 * manifest.RequiredRgbaBytes) + manifest.EstimatedMetadataBytes + (4 * 1024 * 1024));
        if (png.Length is < 57 or > 16 * 1024 * 1024 || reservation > maxWorkingBytes)
        {
            throw new ArgumentException("PNG preparation resource budget exceeded.");
        }

        byte[] encoded = png.ToArray();
        Validate(encoded, manifest, cancellationToken);
        using var stream = new CheckedStream(encoded, cancellationToken);
        ImageResult decoded = PngDecoder.Decode(stream, ColorComponents.RedGreenBlueAlpha);
        cancellationToken.ThrowIfCancellationRequested();
        if (decoded.Width != manifest.Width || decoded.Height != manifest.Height || decoded.Data.LongLength != manifest.RequiredRgbaBytes)
        {
            throw new InvalidDataException("Decoder output does not match validated sprite dimensions.");
        }

        return MapLibreSpritePixels.Prepare(manifest, decoded.Data, maxWorkingBytes, cancellationToken);
    }

    private static void Validate(ReadOnlySpan<byte> data, MapLibreSpriteManifest manifest, CancellationToken stop)
    {
        if (!data[..8].SequenceEqual(new byte[] { 137, 80, 78, 71, 13, 10, 26, 10 }))
        {
            throw new InvalidDataException("PNG signature required.");
        }

        int offset = 8;
        int chunks = 0;
        bool header = false;
        bool pixels = false;
        bool endedPixels = false;
        while (offset < data.Length)
        {
            stop.ThrowIfCancellationRequested();
            if (++chunks > 1024 || data.Length - offset < 12)
            {
                throw new InvalidDataException("PNG chunk capacity or framing exceeded.");
            }

            uint size = BinaryPrimitives.ReadUInt32BigEndian(data[offset..]);
            if (size > data.Length - offset - 12)
            {
                throw new InvalidDataException("Truncated PNG chunk.");
            }

            int length = (int)size;
            ReadOnlySpan<byte> type = data.Slice(offset + 4, 4);
            ReadOnlySpan<byte> body = data.Slice(offset + 8, length);
            uint crc = uint.MaxValue;
            for (int i = offset + 4; i < offset + 8 + length; i++)
            {
                if ((i & 4095) == 0)
                {
                    stop.ThrowIfCancellationRequested();
                }

                crc = _crcTable[(crc ^ data[i]) & 255] ^ (crc >> 8);
            }

            if (~crc != BinaryPrimitives.ReadUInt32BigEndian(data[(offset + 8 + length)..]))
            {
                throw new InvalidDataException("PNG chunk checksum mismatch.");
            }

            if (!header)
            {
                if (!type.SequenceEqual("IHDR"u8) || length != 13 || BinaryPrimitives.ReadUInt32BigEndian(body) != manifest.Width || BinaryPrimitives.ReadUInt32BigEndian(body[4..]) != manifest.Height)
                {
                    throw new InvalidDataException("PNG header dimensions do not match the atlas.");
                }

                if (body[8] != 8 || body[9] is not (0 or 2 or 3 or 4 or 6) || body[10] != 0 || body[11] != 0 || body[12] != 0)
                {
                    throw new NotSupportedException("Sprite PNG adapter currently requires noninterlaced8-bit standard color modes.");
                }

                header = true;
            }
            else if (type.SequenceEqual("IDAT"u8))
            {
                if (endedPixels)
                {
                    throw new InvalidDataException("PNG image chunks must be consecutive.");
                }

                pixels = true;
            }
            else if (type.SequenceEqual("IEND"u8))
            {
                if (!pixels || length != 0 || offset + 12 != data.Length)
                {
                    throw new InvalidDataException("Invalid PNG termination.");
                }

                return;
            }
            else
            {
                endedPixels |= pixels;
                if (type.SequenceEqual("IHDR"u8) || ((type[0] & 32) == 0 && !type.SequenceEqual("PLTE"u8)))
                {
                    throw new NotSupportedException("Unknown or duplicate critical PNG chunk.");
                }

                if (type.SequenceEqual("acTL"u8) || type.SequenceEqual("fcTL"u8) || type.SequenceEqual("fdAT"u8))
                {
                    throw new NotSupportedException("Animated sprite PNGs are unsupported.");
                }
            }

            offset += length + 12;
        }

        throw new InvalidDataException("PNG termination chunk is missing.");
    }

    private static uint[] CreateCrcTable()
    {
        uint[] table = new uint[256];
        for (uint i = 0; i < table.Length; i++)
        {
            uint crc = i;
            for (int bit = 0; bit < 8; bit++)
            {
                crc = (crc & 1) != 0 ? 0xedb88320 ^ (crc >> 1) : crc >> 1;
            }

            table[i] = crc;
        }

        return table;
    }

    private sealed class CheckedStream(byte[] input, CancellationToken stop) : MemoryStream(input, writable: false)
    {
        public override int Read(byte[] buffer, int offset, int count)
        {
            stop.ThrowIfCancellationRequested();
            return base.Read(buffer, offset, count);
        }

        public override int Read(Span<byte> buffer)
        {
            stop.ThrowIfCancellationRequested();
            return base.Read(buffer);
        }

        public override int ReadByte()
        {
            stop.ThrowIfCancellationRequested();
            return base.ReadByte();
        }
    }
}
