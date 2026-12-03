namespace Lumyte.Pipelines.Execution;

internal sealed class CpuSlot<T>(object owner, int stage) : ICpuSlot
{
    private T? _value;

    public bool HasValue { get; private set; }

    internal object Owner { get; } = owner;

    internal int Stage { get; } = stage;

    public void Clear()
    {
        _value = default;
        HasValue = false;
    }

    internal void Set(T value)
    {
        _value = value;
        HasValue = true;
    }

    internal T Get() => HasValue ? _value! : throw new InvalidOperationException("The selected output is unavailable because its producer was skipped.");
}
