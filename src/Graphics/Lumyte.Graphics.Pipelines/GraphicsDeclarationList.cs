namespace Lumyte.Graphics.Pipelines;

/// <summary>Stores the common zero/one declaration inline, growing only for additional entries.</summary>
/// <typeparam name="T">The declaration item.</typeparam>
internal struct GraphicsDeclarationList<T>
{
    private T? _first;
    private T[]? _rest;
    private int _count;

    internal readonly int Count => _count;

    internal T this[int index]
    {
        readonly get => index == 0 ? _first! : _rest![index - 1];
        set
        {
            if (index == 0)
            {
                _first = value;
            }
            else
            {
                _rest![index - 1] = value;
            }
        }
    }

    internal void Add(T value)
    {
        if (_count == 0)
        {
            _first = value;
        }
        else
        {
            if (_rest is null || _count > _rest.Length)
            {
                Array.Resize(ref _rest, _rest is null ? 3 : checked((_rest.Length * 2) + 1));
            }

            _rest[_count - 1] = value;
        }

        _count = checked(_count + 1);
    }

    internal readonly int FindIndex(Predicate<T> predicate)
    {
        for (int index = 0; index < _count; index++)
        {
            if (predicate(this[index]))
            {
                return index;
            }
        }

        return -1;
    }

    internal readonly bool Any(Predicate<T> predicate) => FindIndex(predicate) >= 0;

    internal readonly T[] ToArray()
    {
        if (_count == 0)
        {
            return [];
        }

        var result = new T[_count];
        result[0] = _first!;
        if (_count > 1)
        {
            Array.Copy(_rest!, 0, result, 1, _count - 1);
        }

        return result;
    }
}
