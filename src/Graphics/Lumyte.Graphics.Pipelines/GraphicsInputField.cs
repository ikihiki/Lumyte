namespace Lumyte.Graphics.Pipelines;

/// <summary>Declares a CPU root input getter and optional invocation-local snapshot.</summary>
/// <typeparam name="TFrame">The invocation frame type.</typeparam>
/// <typeparam name="TValue">The CPU value type; GPU resources require resource fields.</typeparam>
public sealed class GraphicsInputField<TFrame, TValue> : GraphicsField
{
    private readonly Func<TFrame, TValue> _read;
    private readonly Func<TValue, TValue>? _freeze;

    /// <summary>Initializes a new instance of the <see cref="GraphicsInputField{TFrame, TValue}"/> class. Without a snapshot function the value remains borrowed.</summary>
    /// <param name="name">The diagnostic name.</param>
    /// <param name="read">The pure getter evaluated once per root projection.</param>
    /// <param name="freeze">The optional snapshot function evaluated once after acquisition.</param>
    public GraphicsInputField(string name, Func<TFrame, TValue> read, Func<TValue, TValue>? freeze = null)
        : base(name)
    {
        ArgumentNullException.ThrowIfNull(read);
        _read = read;
        _freeze = freeze;
    }

    internal override Type PayloadType => typeof(TFrame);

    internal override object? Read(object? frame)
    {
        TValue value = _read((TFrame)frame!);
        return _freeze is null ? value : _freeze(value);
    }
}
