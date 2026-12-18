namespace Lumyte.Documentation.Examples;

/// <summary>Owns one Signal example without a UI, graphics backend or test framework.</summary>
public sealed class SignalPreview : IDisposable
{
    private readonly Dictionary<string, Func<string>> _values = [];
    private readonly List<PreviewAction> _actions = [];
    private readonly List<IDisposable> _resources = [];
    private Func<IReadOnlyList<string>>? _log;
    private bool _disposed;
    private InputPad? _input;
    private AudioPreview? _audio;

    /// <summary>Gets the current model values, never a browser-side reimplementation.</summary>
    public IReadOnlyDictionary<string, string> Values
    {
        get
        {
            ObjectDisposedException.ThrowIf(_disposed, this);
            return _values.ToDictionary(pair => pair.Key, pair => pair.Value());
        }
    }

    /// <summary>Gets the named operations.</summary>
    public IReadOnlyList<PreviewAction> Actions => _actions.AsReadOnly();

    /// <summary>Gets a bounded snapshot of recent observer output.</summary>
    public string[] Log
    {
        get
        {
            ObjectDisposedException.ThrowIf(_disposed, this);
            return _log?.Invoke().TakeLast(12).ToArray() ?? [];
        }
    }

    internal AudioPreview? ActiveAudio => _audio;

    internal AudioPreview Audio => _audio ??= new AudioPreview(this);

    internal InputPad? ActiveInput => _input;

    internal InputPad Input => _input ??= new InputPad(this);

    /// <summary>Connects a local value to the preview.</summary>
    /// <typeparam name="T">The displayed value type.</typeparam>
    /// <param name="label">Visible label.</param>
    /// <param name="read">Reads the original C# value.</param>
    public void Text<T>(string label, Func<T> read) => _values.Add(label, () => read()?.ToString() ?? string.Empty);

    /// <summary>Connects a button directly to a local operation.</summary>
    /// <param name="label">Visible label and host action key.</param>
    /// <param name="apply">Operation to run.</param>
    public void Button(string label, Action apply) => _actions.Add(new(label, label, apply));

    /// <summary>Displays observation history.</summary>
    /// <param name="read">Reads the original log.</param>
    public void Output(Func<IReadOnlyList<string>> read) => _log = read;

    /// <summary>Releases a subscription when the preview or scenario ends.</summary>
    /// <param name="resource">The owned subscription.</param>
    public void Own(IDisposable resource) => _resources.Add(resource);

    /// <summary>Invokes the same entry point for interactive use and scenario verification.</summary>
    /// <param name="id">The documented action identifier.</param>
    public void Invoke(string id)
    {
        ObjectDisposedException.ThrowIf(_disposed, this);
        PreviewAction action = Actions.SingleOrDefault(value => value.Id == id) ?? throw new ArgumentException("Unknown action.", nameof(id));
        action.Apply();
    }

    /// <inheritdoc />
    public void Dispose()
    {
        if (!_disposed)
        {
            _disposed = true;
            foreach (IDisposable resource in _resources.AsEnumerable().Reverse())
            {
                resource.Dispose();
            }
        }
    }
}
