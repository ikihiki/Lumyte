using System.Numerics;
using Lumyte.Graphics.Drawing2D;

namespace Lumyte.UI.TextEditing;

/// <summary>Shares the inset text viewport between painting, input and platform geometry.</summary>
public partial class TextBoxElement
{
    private void UpdateTextViewport(Vector2 size)
    {
        float x = MathF.Min(_appearance.Value.ContentPaddingHorizontal ?? 0, size.X / 2);
        float y = MathF.Min(_appearance.Value.ContentPaddingVertical ?? 0, size.Y / 2);
        if (!AcceptsReturn && _layout is not null)
        {
            y = MathF.Min(y, MathF.Max(0, (size.Y - _layout.Size.Y) / 2));
        }

        var viewport = new Rect2D(x, y, MathF.Max(0, size.X - (2 * x)), MathF.Max(0, size.Y - (2 * y)));
        if (_textViewport != viewport)
        {
            _textViewport = viewport;
            InvalidateDrawing();
        }

        UpdateTextOrigin();
    }

    private void UpdateTextOrigin()
    {
        float centered = !AcceptsReturn && _appearance.Value.CenterSingleLine == true && _layout is not null
            ? MathF.Max(0, (_textViewport.Height - _layout.Size.Y) / 2) : 0;
        Vector2 origin = new(_textViewport.X - _offset, _textViewport.Y + centered - _verticalOffset);
        if (_textOrigin != origin)
        {
            _textOrigin = origin;
            InvalidateDrawing();
        }
    }
}
