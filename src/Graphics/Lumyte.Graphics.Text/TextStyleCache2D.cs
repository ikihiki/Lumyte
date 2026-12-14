using Lumyte.Graphics.Drawing2D;

namespace Lumyte.Graphics.Text;

internal sealed class TextStyleCache2D
{
    private readonly TextDrawingContext2D _context;
    private readonly Func<string, float, TextLayout2D> _shape;
    private readonly GlyphRunStyle2D _halo;
    private readonly int _maxLayouts;
    private readonly Dictionary<(string Text, float Size), Entry> _layouts = [];

    internal TextStyleCache2D(TextDrawingContext2D context, Func<string, float, TextLayout2D> shape, GlyphRunStyle2D? halo, int maxLayouts)
    {
        ArgumentNullException.ThrowIfNull(context);
        ArgumentNullException.ThrowIfNull(shape);
        ArgumentOutOfRangeException.ThrowIfNegativeOrZero(maxLayouts);
        _context = context;
        _shape = shape;
        _halo = halo ?? new();
        _halo.Validate();
        _maxLayouts = maxLayouts;
    }

    internal static float Positive(float value, string name)
        => float.IsFinite(value) && value > 0 ? value : throw new ArgumentOutOfRangeException(name);

    internal void Prepare(string text, float size, float scale)
    {
        Entry entry = GetLayout(text, size, scale);
        if (entry.Layout.GlyphRun is { } run)
        {
            _context.Prepare(run, scale, _halo);
        }
    }

    internal bool TryGetDrawing(string text, float size, float scale, out PreparedText2D result)
    {
        Validate(text, size, scale);
        if (_layouts.TryGetValue((text, size), out Entry? entry))
        {
            if (entry.Vector is { } vector)
            {
                result = entry.Result(vector);
                return true;
            }

            if (_context.TryGetDrawing(entry.Layout.GlyphRun!, out DrawList2D? drawing, scale, _halo))
            {
                result = entry.Result(drawing);
                return true;
            }
        }

        result = default;
        return false;
    }

    internal async ValueTask<PreparedText2D> GetDrawingAsync(string text, float size, float scale, CancellationToken token)
    {
        token.ThrowIfCancellationRequested();
        Entry entry = GetLayout(text, size, scale);
        DrawList2D commands = entry.Vector ?? await _context.GetDrawingAsync(entry.Layout.GlyphRun!, scale, _halo, token).ConfigureAwait(false);
        return entry.Result(commands);
    }

    private void Validate(string text, float size, float scale)
    {
        _context.CheckActive();
        ArgumentNullException.ThrowIfNull(text);
        Positive(size, nameof(size));
        Positive(scale, nameof(scale));
    }

    private Entry GetLayout(string text, float size, float scale)
    {
        Validate(text, size, scale);
        if (_layouts.TryGetValue((text, size), out Entry? entry))
        {
            return entry;
        }

        TextLayout2D layout = _shape(text, size);
        DrawList2D? vector = null;
        if (layout.GlyphRun is null)
        {
            var canvas = new Canvas2D();
            canvas.Begin();
            canvas.DrawTextRun(layout, style: _halo);
            vector = canvas.End();
        }

        if (_layouts.Count >= _maxLayouts)
        {
            _layouts.Remove(_layouts.Keys.First());
        }

        entry = new(layout, vector);
        _layouts.Add((text, size), entry);
        return entry;
    }

    private sealed record Entry(TextLayout2D Layout, DrawList2D? Vector)
    {
        internal PreparedText2D Result(DrawList2D commands) => new(commands, Layout.Bounds, Layout.AdvanceBounds, Layout.LineCount);
    }
}
