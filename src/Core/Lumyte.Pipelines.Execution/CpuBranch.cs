namespace Lumyte.Pipelines.Execution;

/// <summary>Owner-bound ports from an explicit boolean control node.</summary>
public readonly struct CpuBranch
{
    private readonly object? _owner;
    private readonly int _stage;

    internal CpuBranch(object owner, int stage)
    {
        _owner = owner;
        _stage = stage;
    }

    /// <summary>Gets the condition selecting a true boolean result; default branch is invalid.</summary>
    public CpuCondition True => new(_owner ?? throw new InvalidOperationException("Invalid branch."), _stage, true);

    /// <summary>Gets the condition selecting a false boolean result; default branch is invalid.</summary>
    public CpuCondition False => new(_owner ?? throw new InvalidOperationException("Invalid branch."), _stage, false);
}
