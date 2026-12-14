namespace Lumyte.Graphics.Drawing2D;

/// <summary>Tracks the union of CPU owners incrementally on a single caller-owned thread.</summary>
public sealed class DrawingContentMemoryTracker2D
{
    private readonly Dictionary<PrecomputedDrawingContent2D, int> _contents = new(ReferenceEqualityComparer.Instance);
    private readonly Dictionary<object, int> _owners = new(ReferenceEqualityComparer.Instance);

    /// <summary>Gets the conservative shared-owner charge, excluding devices and caller containers.</summary>
    public long EstimatedCpuBytes { get; private set; }

    /// <summary>Registers an immutable result; duplicate registrations retain the same owner charge.</summary>
    /// <param name="content">The complete CPU result to retain.</param>
    public void Add(PrecomputedDrawingContent2D content)
    {
        ArgumentNullException.ThrowIfNull(content);
        if (_contents.TryGetValue(content, out int references))
        {
            _contents[content] = checked(references + 1);
            return;
        }

        long total = EstimatedCpuBytes;
        foreach ((object owner, long bytes) in content.Owners)
        {
            if (!_owners.ContainsKey(owner))
            {
                total = checked(total + bytes);
            }
        }

        _contents.Add(content, 1);
        foreach (object owner in content.Owners.Keys)
        {
            _owners[owner] = _owners.GetValueOrDefault(owner) + 1;
        }

        EstimatedCpuBytes = total;
    }

    /// <summary>Releases one registration; unregistered results are rejected before mutation.</summary>
    /// <param name="content">A previously registered result.</param>
    public void Remove(PrecomputedDrawingContent2D content)
    {
        ArgumentNullException.ThrowIfNull(content);
        if (!_contents.TryGetValue(content, out int references))
        {
            throw new ArgumentException("The content is not registered.", nameof(content));
        }

        if (references > 1)
        {
            _contents[content] = references - 1;
            return;
        }

        _contents.Remove(content);
        foreach ((object owner, long bytes) in content.Owners)
        {
            int count = _owners[owner];
            if (count == 1)
            {
                _owners.Remove(owner);
                EstimatedCpuBytes -= bytes;
            }
            else
            {
                _owners[owner] = count - 1;
            }
        }
    }

    /// <summary>Releases all registrations and resets the estimated charge.</summary>
    public void Clear()
    {
        _contents.Clear();
        _owners.Clear();
        EstimatedCpuBytes = 0;
    }
}
