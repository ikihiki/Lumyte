using Lumyte.UI;

namespace Lumyte.Documentation.Examples;

/// <summary>Adds raw UI input without changing drawing, timeline or texture ownership.</summary>
public sealed partial class DrawingExample2D
{
    private Action<UiInput>? _input;

    /// <summary>Gets a value indicating whether this example accepts raw UI input.</summary>
    public bool AcceptsInput => _input is not null;

    /// <summary>Delivers host input without synthesizing clicks.</summary>
    /// <param name="value">The host input.</param>
    public void Dispatch(UiInput value)
    {
        ObjectDisposedException.ThrowIf(_disposed, this);
        ArgumentNullException.ThrowIfNull(value);
        _input?.Invoke(value);
    }

    /// <summary>Attaches an optional UI input capability to this example.</summary>
    /// <param name="input">The owned surface's input receiver.</param>
    /// <returns>This example.</returns>
    internal DrawingExample2D WithInput(Action<UiInput>? input)
    {
        ObjectDisposedException.ThrowIf(_disposed, this);
        _input = input;
        return this;
    }
}
