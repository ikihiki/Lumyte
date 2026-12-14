namespace Lumyte.Pipelines;

internal sealed class PipelineStateStore
{
    private static readonly HashSet<object> _exclusiveOwners = new(ReferenceEqualityComparer.Instance);

    private readonly PipelineStateLayout _layout;
    private readonly object?[] _values;
    private readonly object?[] _candidates;
    private readonly HashSet<int> _changed = [];
    private readonly HashSet<int> _published = [];
    private readonly HashSet<object> _owned = new(ReferenceEqualityComparer.Instance);
    private readonly HashSet<object> _borrowed = new(ReferenceEqualityComparer.Instance);
    private readonly List<(object Value, Func<object?, ValueTask> Release)> _retired = [];
    private readonly int _maxOwned;

    internal PipelineStateStore(PipelineStateLayout layout, int maxOwned)
    {
        _layout = layout;
        _maxOwned = maxOwned;
        _changed.EnsureCapacity(layout.Definitions.Length);
        _published.EnsureCapacity(layout.Definitions.Length);
        _owned.EnsureCapacity(maxOwned);
        _retired.EnsureCapacity(maxOwned);
        _values = new object?[layout.Definitions.Length];
        _candidates = new object?[_values.Length];
        for (int i = 0; i < _values.Length; i++)
        {
            _values[i] = layout.Definitions[i].Initial;
            if (_values[i] is object initial)
            {
                _borrowed.Add(initial);
            }
        }
    }

    internal T Read<T>(PipelineStateContext context, PipelineStateSlot<T> slot)
    {
        lock (this)
        {
            Validate(context, slot);
            return (T)_values[slot.Index]!;
        }
    }

    internal void Write<T>(PipelineStateContext context, PipelineStateSlot<T> slot, T candidate)
    {
        lock (this)
        {
            Validate(context, slot);
            int index = slot.Index;
            if (_changed.Contains(index))
            {
                throw new InvalidOperationException("A slot can only be written once.");
            }

            object? value = candidate;
            if (_layout.Definitions[index].Release is not null && value is not null)
            {
                if (_owned.Contains(value) || _borrowed.Contains(value))
                {
                    throw new InvalidOperationException("Value is already owned or borrowed.");
                }

                if (_owned.Count == _maxOwned)
                {
                    throw new InvalidOperationException("Owned value capacity exhausted.");
                }

                lock (_exclusiveOwners)
                {
                    if (!_exclusiveOwners.Add(value))
                    {
                        throw new InvalidOperationException("Value is already owned by another session.");
                    }
                }

                _owned.Add(value);
            }

            _candidates[index] = value;
            _changed.Add(index);
        }
    }

    internal void Finish(PipelineStateContext context, bool commit)
    {
        lock (this)
        {
            context.Active = false;
            foreach (int index in _changed)
            {
                if (commit)
                {
                    Retire(index, _values[index]);
                    _values[index] = _candidates[index];
                    _published.Add(index);
                }
                else
                {
                    Retire(index, _candidates[index]);
                }

                _candidates[index] = null;
            }

            _changed.Clear();
        }
    }

    internal void Reset()
    {
        lock (this)
        {
            foreach (int index in _published)
            {
                Retire(index, _values[index]);
                _values[index] = _layout.Definitions[index].Initial;
            }

            _published.Clear();
        }
    }

    internal async ValueTask ReleaseAsync()
    {
        List<Exception>? errors = null;
        for (int i = _retired.Count - 1; i >= 0; i--)
        {
            (object Value, Func<object?, ValueTask> Release) entry = _retired[i];
            try
            {
                await entry.Release(entry.Value).ConfigureAwait(false);
                lock (this)
                {
                    _owned.Remove(entry.Value);
                    lock (_exclusiveOwners)
                    {
                        _exclusiveOwners.Remove(entry.Value);
                    }

                    _retired.RemoveAt(i);
                }
            }
            catch (Exception error)
            {
                (errors ??= []).Add(error);
            }
        }

        if (errors is not null)
        {
            throw new AggregateException(errors);
        }
    }

    private void Retire(int index, object? value)
    {
        if (value is not null && _owned.Contains(value))
        {
            _retired.Add((value, _layout.Definitions[index].Release!));
        }
    }

    private void Validate<T>(PipelineStateContext context, PipelineStateSlot<T> slot)
    {
        if (!context.Active)
        {
            throw new InvalidOperationException("Execution has ended.");
        }

        if (!ReferenceEquals(slot.Owner, _layout.Owner) || (uint)slot.Index >= (uint)_values.Length || _layout.Definitions[slot.Index].Type != typeof(T))
        {
            throw new ArgumentException("Slot does not belong to this layout.", nameof(slot));
        }
    }
}
