using System.Numerics;
using Lumyte.UI;

namespace Lumyte.Documentation.Examples;

/// <summary>Adds raw UI input without changing drawing, timeline or texture ownership.</summary>
public sealed partial class DrawingExample2D
{
    private Action<UiInput>? _input;
    private Action<Vector2>? _resize;

    /// <summary>Gets a value indicating whether a custom host viewport has been applied.</summary>
    public bool HasCustomViewport { get; private set; }

    /// <summary>Gets the responsive logical viewport, or the legacy preview dimensions.</summary>
    public Vector2 Viewport { get; private set; } = new(320, 180);

    /// <summary>Gets a value indicating whether this example accepts raw UI input.</summary>
    public bool AcceptsInput => _input is not null;

    /// <summary>Gets a value indicating whether navigation gestures should remain inside the preview.</summary>
    public bool CaptureNavigation { get; private set; }

    /// <summary>Attaches an optional logical viewport receiver.</summary>
    /// <param name="resize">The layout receiver.</param>
    /// <returns>This example.</returns>
    public DrawingExample2D WithViewport(Action<Vector2> resize)
    {
        ObjectDisposedException.ThrowIf(_disposed, this);
        ArgumentNullException.ThrowIfNull(resize);
        _resize = resize;
        return this;
    }

    /// <summary>Updates a responsive example without changing fixed-size examples.</summary>
    /// <param name="size">Finite logical dimensions.</param>
    public void SetViewport(Vector2 size)
    {
        ObjectDisposedException.ThrowIf(_disposed, this);
        if (!float.IsFinite(size.X) || !float.IsFinite(size.Y) || size.X <= 0 || size.Y <= 0 || size.X > 4096 || size.Y > 4096)
        {
            throw new ArgumentOutOfRangeException(nameof(size));
        }

        if (_resize is not null && (!HasCustomViewport || size != Viewport))
        {
            _resize(size);
            Viewport = size;
            HasCustomViewport = true;
        }
    }

    /// <summary>Delivers host input without synthesizing clicks.</summary>
    /// <param name="value">The host input.</param>
    public void Dispatch(UiInput value)
    {
        ObjectDisposedException.ThrowIf(_disposed, this);
        ArgumentNullException.ThrowIfNull(value);
        _input?.Invoke(value);
    }

    /// <summary>Attaches raw UI input without capturing page navigation.</summary>
    /// <param name="input">The owned surface's input receiver.</param>
    /// <returns>This example.</returns>
    public DrawingExample2D WithInput(Action<UiInput>? input) => WithInput(input, captureNavigation: false);

    /// <summary>Attaches an optional UI input capability to this example.</summary>
    /// <param name="input">The owned surface's input receiver.</param>
    /// <param name="captureNavigation">Whether to capture touch navigation and prevent page scrolling on wheel input.</param>
    /// <returns>This example.</returns>
    public DrawingExample2D WithInput(Action<UiInput>? input, bool captureNavigation)
    {
        ObjectDisposedException.ThrowIf(_disposed, this);
        _input = input;
        CaptureNavigation = input is not null && captureNavigation;
        return this;
    }
}
