using System.Numerics;

namespace Lumyte.Graphics.Drawing2D;

// Optional immutable layout. Boundary pixels keep their original 16 sample bits;
// only regions proven constant without crossing any geometry are implicit.
internal sealed class ScanlineCoveragePlan2D
{
    internal const uint Empty = uint.MaxValue - 1;
    internal const uint Full = uint.MaxValue;
    internal const int TileSize = 8;
    private const int TileWords = TileSize * TileSize / 2;

    private ScanlineCoveragePlan2D(uint[] metadata, int words, int emptyTiles, int fullTiles, int edgeTiles, int denseShapes, long denseBytes)
    {
        Metadata = metadata;
        Words = words;
        EmptyTiles = emptyTiles;
        FullTiles = fullTiles;
        EdgeTiles = edgeTiles;
        DenseShapes = denseShapes;
        DenseBytes = denseBytes;
    }

    internal uint[] Metadata { get; }

    internal int Words { get; }

    internal int EmptyTiles { get; }

    internal int FullTiles { get; }

    internal int EdgeTiles { get; }

    internal int DenseShapes { get; }

    internal long DenseBytes { get; }

    internal long BudgetBytes => (Words * 4L) + (Metadata.LongLength * 8) + 4352;

    internal bool HasRasterData => Words != Metadata.Length;

    internal static ScanlineCoveragePlan2D Build(IReadOnlyList<Shape> shapes)
    {
        int first = shapes[0].Index, span = shapes[^1].Index - first + 1;
        var metadata = new List<uint>(new uint[checked(2 + (span * 4))]);
        metadata[0] = (uint)first;
        metadata[1] = (uint)span;
        var layouts = new List<(Shape Shape, uint[]? Tiles)>(shapes.Count);
        int emptyTiles = 0, fullTiles = 0, edgeTiles = 0, denseShapes = 0;
        long denseBytes = 0;
        foreach (Shape shape in shapes)
        {
            int width = (int)shape.Bounds.Z, height = (int)shape.Bounds.W;
            int denseWords = ((width + 1) / 2) * height;
            denseBytes += denseWords * 4L;
            uint[]? tiles = Classify(shape);
            int edges = tiles?.Count(value => value == 0) ?? 0;
            if (tiles is not null && tiles.Length + (edges * TileWords) < denseWords)
            {
                emptyTiles += tiles.Count(value => value == Empty);
                fullTiles += tiles.Count(value => value == Full);
                edgeTiles += edges;
                layouts.Add((shape, tiles));
                metadata.AddRange(tiles);
            }
            else
            {
                denseShapes++;
                layouts.Add((shape, null));
            }
        }

        int map = 2 + (span * 4), data = metadata.Count;
        foreach ((Shape shape, uint[]? tiles) in layouts)
        {
            int header = 2 + ((shape.Index - first) * 4);
            if (tiles is null)
            {
                int pitch = ((int)shape.Bounds.Z + 1) / 2;
                metadata[header] = 0;
                metadata[header + 1] = (uint)data;
                metadata[header + 2] = (uint)pitch;
                data = checked(data + (pitch * (int)shape.Bounds.W));
            }
            else
            {
                metadata[header] = 1;
                metadata[header + 1] = (uint)map;
                metadata[header + 2] = (uint)(((int)shape.Bounds.Z + TileSize - 1) / TileSize);
                for (int index = 0; index < tiles.Length; index++, map++)
                {
                    if (metadata[map] == 0)
                    {
                        metadata[map] = (uint)data;
                        data = checked(data + TileWords);
                    }
                }
            }
        }

        return new(metadata.ToArray(), data, emptyTiles, fullTiles, edgeTiles, denseShapes, denseBytes);
    }

    private static uint[]? Classify(Shape shape)
    {
        int columns = ((int)shape.Bounds.Z + TileSize - 1) / TileSize;
        int rows = ((int)shape.Bounds.W + TileSize - 1) / TileSize;
        uint[] tiles = new uint[columns * rows];
        double scale = 1;
        foreach (Vector4 edge in shape.Edges)
        {
            scale = Math.Max(scale, Math.Max(Math.Max(Math.Abs(edge.X + shape.Shift.X), Math.Abs(edge.Z + shape.Shift.X)), Math.Max(Math.Abs(edge.Y + shape.Shift.Y), Math.Abs(edge.W + shape.Shift.Y))));
        }

        // Extreme coordinates can amplify GPU interpolation roundoff. Keeping
        // them dense avoids making topological decisions from different math.
        if (!double.IsFinite(scale) || scale > 1000000)
        {
            return null;
        }

        double guard = Math.Max(0.25, scale * 0.00001);
        double left = shape.Bounds.X, top = shape.Bounds.Y;
        double right = left + shape.Bounds.Z, bottom = top + shape.Bounds.W;
        bool[] boundary = new bool[tiles.Length];
        foreach (Vector4 edge in shape.Edges)
        {
            double ax = edge.X + shape.Shift.X, ay = edge.Y + shape.Shift.Y;
            double bx = edge.Z + shape.Shift.X, by = edge.W + shape.Shift.Y;
            double low = Math.Min(ay, by) - guard, high = Math.Max(ay, by) + guard;
            if (high < top || low > bottom)
            {
                continue;
            }

            int firstRow = Math.Clamp((int)Math.Floor((low - top) / TileSize), 0, rows - 1);
            int lastRow = Math.Clamp((int)Math.Floor((high - top) / TileSize), 0, rows - 1);
            for (int row = firstRow; row <= lastRow; row++)
            {
                double x0 = ax, x1 = bx;
                if (ay != by)
                {
                    double rowLow = top + (row * TileSize) - guard;
                    double rowHigh = rowLow + TileSize + (guard * 2);
                    x0 = ax + ((bx - ax) * Math.Clamp((rowLow - ay) / (by - ay), 0, 1));
                    x1 = ax + ((bx - ax) * Math.Clamp((rowHigh - ay) / (by - ay), 0, 1));
                }

                double minX = Math.Min(x0, x1) - guard, maxX = Math.Max(x0, x1) + guard;
                if (maxX < left || minX > right)
                {
                    continue;
                }

                int firstColumn = Math.Clamp((int)Math.Floor((minX - left) / TileSize), 0, columns - 1);
                int lastColumn = Math.Clamp((int)Math.Floor((maxX - left) / TileSize), 0, columns - 1);
                for (int column = firstColumn; column <= lastColumn; column++)
                {
                    boundary[(row * columns) + column] = true;
                }
            }
        }

        var crossings = new List<(double X, int Direction)>();
        for (int row = 0; row < rows; row++)
        {
            double y0 = top + (row * TileSize), y1 = Math.Min(y0 + TileSize, bottom), y = (y0 + y1) * 0.5;
            crossings.Clear();
            foreach (Vector4 edge in shape.Edges)
            {
                double ay = edge.Y + shape.Shift.Y, by = edge.W + shape.Shift.Y;
                if ((ay <= y && by > y) || (by <= y && ay > y))
                {
                    double ax = edge.X + shape.Shift.X, bx = edge.Z + shape.Shift.X;
                    crossings.Add((ax + ((y - ay) * (bx - ax) / (by - ay)), by > ay ? 1 : -1));
                }
            }

            crossings.Sort(static (a, b) => a.X.CompareTo(b.X));
            int crossing = 0, winding = 0;
            for (int column = 0; column < columns; column++)
            {
                double x0 = left + (column * TileSize), x1 = Math.Min(x0 + TileSize, right), x = (x0 + x1) * 0.5;
                while (crossing < crossings.Count && crossings[crossing].X <= x)
                {
                    winding += crossings[crossing++].Direction;
                }

                int index = (row * columns) + column;
                if (x1 <= shape.Clip.X || x0 >= shape.Clip.Z || y1 <= shape.Clip.Y || y0 >= shape.Clip.W)
                {
                    tiles[index] = Empty;
                }
                else if (boundary[index] || x0 < shape.Clip.X || x1 > shape.Clip.Z || y0 < shape.Clip.Y || y1 > shape.Clip.W)
                {
                    tiles[index] = 0;
                }
                else
                {
                    bool inside = shape.Rule == FillRule2D.EvenOdd ? (winding & 1) != 0 : winding != 0;
                    tiles[index] = inside ? Full : Empty;
                }
            }
        }

        return tiles;
    }

    internal readonly record struct Shape(int Index, Vector4 Bounds, Vector4 Clip, Vector4[] Edges, Vector2 Shift, FillRule2D Rule);
}
