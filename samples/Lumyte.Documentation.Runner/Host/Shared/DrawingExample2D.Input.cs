using Lumyte.UI;

namespace Lumyte.Documentation.Examples;

/// <summary>Adds raw UI input without changing drawing, timeline or texture ownership.</summary>
public sealed partial class DrawingExample2D
{
    private Action<UiInput>? _input;

    /// <summary>Gets a value indicating whether this example accepts raw UI input.</summary>
    public bool AcceptsInput => _input is not null;

    /// <summary>Gets a value indicating whether navigation gestures should remain inside the preview.</summary>
    public bool CaptureNavigation { get; private set; }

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
