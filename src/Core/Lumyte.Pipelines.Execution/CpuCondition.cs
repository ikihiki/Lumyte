namespace Lumyte.Pipelines.Execution;

/// <summary>An optional branch condition; default means unconditional.</summary>
public readonly struct CpuCondition
{
    internal CpuCondition(object owner, int stage, bool selected)
    {
        Owner = owner;
        Stage = stage;
        Selected = selected;
    }

    internal object? Owner { get; }

    internal int Stage { get; }

    internal bool Selected { get; }
}
