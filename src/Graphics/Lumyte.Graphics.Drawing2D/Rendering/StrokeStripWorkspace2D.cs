namespace Lumyte.Graphics.Drawing2D;

// One worker owns a workspace at a time. Only touched subrows are cleared.
internal sealed class StrokeStripWorkspace2D
{
    private List<(int Start, int End)>?[] _rows = [];

    internal List<(int Start, int End)>?[] Rows => _rows;

    internal List<int> Touched { get; } = [];

    internal List<(int X, int Delta)> Events { get; } = [];

    internal Dictionary<(int X, int Width, int Hits), int> Previous { get; } = [];

    internal Dictionary<(int X, int Width, int Hits), int> Current { get; } = [];

    internal void Prepare(int count)
    {
        foreach (int row in Touched)
        {
            _rows[row]!.Clear();
        }

        Touched.Clear();
        Events.Clear();
        Previous.Clear();
        Current.Clear();
        if (_rows.Length < count)
        {
            Array.Resize(ref _rows, Math.Max(count, _rows.Length * 2));
        }
    }
}
