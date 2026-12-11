namespace Lumyte.Documentation.Examples;

/// <summary>Owns one Signal example without a UI, graphics backend or test framework.</summary>
/// <param name="snapshot">Returns the current visible values.</param>
/// <param name="actions">Available model operations.</param>
/// <param name="log">Returns observation history, if any.</param>
/// <param name="dispose">Releases example-owned subscriptions.</param>
public sealed class SignalExample(Func<IReadOnlyDictionary<string, string>> snapshot, IReadOnlyList<SignalExampleAction> actions, Func<IReadOnlyList<string>>? log = null, Action? dispose = null) : IDisposable
{
    private bool _disposed;

    /// <summary>Gets the current model values, never a browser-side reimplementation.</summary>
    public IReadOnlyDictionary<string, string> Values
    {
        get
        {
            ObjectDisposedException.ThrowIf(_disposed, this);
            return snapshot();
        }
    }

    /// <summary>Gets the named operations.</summary>
    public IReadOnlyList<SignalExampleAction> Actions { get; } = Array.AsReadOnly(actions.ToArray());

    /// <summary>Gets a bounded snapshot of recent observer output.</summary>
    public string[] Log
    {
        get
        {
            ObjectDisposedException.ThrowIf(_disposed, this);
            return log?.Invoke().TakeLast(12).ToArray() ?? [];
        }
    }

    /// <summary>Invokes the same entry point for interactive use and scenario verification.</summary>
    /// <param name="id">The documented action identifier.</param>
    public void Invoke(string id)
    {
        ObjectDisposedException.ThrowIf(_disposed, this);
        SignalExampleAction action = Actions.SingleOrDefault(value => value.Id == id) ?? throw new ArgumentException("Unknown action.", nameof(id));
        action.Apply();
    }

    /// <inheritdoc />
    public void Dispose()
    {
        if (!_disposed)
        {
            _disposed = true;
            dispose?.Invoke();
        }
    }
}
