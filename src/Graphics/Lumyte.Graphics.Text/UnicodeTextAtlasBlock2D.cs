using System.Diagnostics;
using Lumyte.Graphics.Abstractions;
using Lumyte.Graphics.Drawing2D;

namespace Lumyte.Graphics.Text;

// One generation and atlas rectangle per Unicode range. Cell positions are arithmetic, not allocated per character.
internal sealed class UnicodeTextAtlasBlock2D
{
    private UnicodeTextAtlasBlock2D(int firstScalar, int columns, int cellWidth, int cellHeight, int height, TextureFormat format, byte[] pixels, Cell?[] cells)
    {
        FirstScalar = firstScalar;
        Columns = columns;
        CellWidth = cellWidth;
        CellHeight = cellHeight;
        Width = columns * cellWidth;
        Height = height;
        Format = format;
        Pixels = pixels;
        Cells = cells;
    }

    internal int GlyphCount { get; private init; }

    internal long SourceTicks { get; private init; }

    internal long RasterTicks { get; private init; }

    internal long PackTicks { get; private init; }

    internal int FirstScalar { get; }

    internal int Columns { get; }

    internal int CellWidth { get; }

    internal int CellHeight { get; }

    internal int Width { get; }

    internal int Height { get; }

    internal TextureFormat Format { get; }

    internal int TexelBytes => Format == TextureFormat.Rg8Unorm ? 2 : 4;

    internal ReadOnlyMemory<byte> Pixels { get; private set; }

    internal IReadOnlyList<Cell?> Cells { get; }

    internal static UnicodeTextAtlasBlock2D Generate(UnicodeGlyphSource2D source, int firstScalar, int count, MtsdfCacheKey2D key, int maxCellSize, TextureFormat format)
    {
        long start = Stopwatch.GetTimestamp();
        IReadOnlyList<GlyphShape2D?> shapes = source.LoadRange(firstScalar, count);
        long loaded = Stopwatch.GetTimestamp();
        if (shapes.Count != count)
        {
            throw new InvalidOperationException("Unicode range sources must return every scalar slot.");
        }

        int texelBytes = format == TextureFormat.Rg8Unorm ? 2 : 4;
        float scale = key.GenerationScale;
        float range = key.GenerationRange;
        var cells = new Cell?[count];
        int width = 8, height = 8, glyphCount = 0;
        for (int index = 0; index < count; index++)
        {
            if (shapes[index] is not { } shape || shape.Rule != FillRule2D.NonZero)
            {
                continue;
            }

            Rect2D bounds = shape.Outline.ControlBounds;
            if (!key.IsCoverage && (Math.Ceiling(bounds.Width * scale) + range + 6 > maxCellSize || Math.Ceiling(bounds.Height * scale) + range + 6 > maxCellSize))
            {
                continue;
            }

            try
            {
                CellImage image;
                if (key.IsCoverage)
                {
                    image = GlyphCoverageRasterizer2D.Rasterize(shape, scale, key.CoverageRadius, maxCellSize, texelBytes);
                }
                else
                {
                    DistanceFieldImage2D field = DistanceFieldGenerator2D.Generate(shape.Outline, scale, range, DistanceFieldMode2D.Mtsdf, maxCellSize);
                    image = new(field.Width, field.Height, field.PlaneBounds, field.PixelsPerUnit, field.DistanceRange, field.Pixels);
                }

                cells[index] = new(shape, image);
                glyphCount++;
                width = Math.Max(width, image.Width);
                height = Math.Max(height, image.Height);
            }
            catch (Exception error) when (error is ArgumentException or NotSupportedException or InvalidOperationException)
            {
                // One unrepresentable scalar stays path-only; its fixed cell is still reserved.
            }
        }

        long rasterized = Stopwatch.GetTimestamp();
        width = (width + 7) / 8 * 8;
        height = (height + 7) / 8 * 8;
        int columns = Math.Min(8, count);
        int rows = (count + columns - 1) / columns;
        byte[] pixels = new byte[checked(columns * width * rows * height * texelBytes)];
        int stride = columns * width * texelBytes;
        for (int index = 0; index < count; index++)
        {
            if (cells[index] is not { } cell)
            {
                continue;
            }

            int x = (index % columns) * width, y = (index / columns) * height;
            for (int row = 0; row < cell.Image.Height; row++)
            {
                cell.Image.Pixels.Span.Slice(row * cell.Image.Width * texelBytes, cell.Image.Width * texelBytes).CopyTo(pixels.AsSpan(((y + row) * stride) + (x * texelBytes)));
            }

            cell.ReleasePixels();
        }

        return new(firstScalar, columns, width, height, rows * height, format, pixels, cells)
        {
            GlyphCount = glyphCount,
            SourceTicks = loaded - start,
            RasterTicks = rasterized - loaded,
            PackTicks = Stopwatch.GetTimestamp() - rasterized,
        };
    }

    internal void ReleaseUploadPixels() => Pixels = ReadOnlyMemory<byte>.Empty;

    internal Rect2D Source(int scalar, int originX, int originY)
    {
        int index = scalar - FirstScalar;
        Cell cell = Cells[index] ?? throw new InvalidOperationException("This Unicode scalar has no distance-field cell.");
        return new(originX + ((index % Columns) * CellWidth), originY + ((index / Columns) * CellHeight), cell.Image.Width, cell.Image.Height);
    }

    internal readonly record struct CellImage(int Width, int Height, Rect2D PlaneBounds, float PixelsPerUnit, float DistanceRange, ReadOnlyMemory<byte> Pixels);

    internal sealed class Cell(GlyphShape2D shape, CellImage image)
    {
        internal GlyphShape2D Shape { get; } = shape;

        internal CellImage Image { get; private set; } = image;

        internal void ReleasePixels() => Image = Image with { Pixels = ReadOnlyMemory<byte>.Empty };
    }
}
