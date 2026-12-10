namespace Lumyte.Virtualization;

/// <summary>The visible content availability, independent of GPU readiness.</summary>
public enum VirtualItemState
{
    /// <summary>Work has been admitted or is awaiting an execution slot.</summary>
    Pending,

    /// <summary>The immutable CPU value is available.</summary>
    Ready,

    /// <summary>Preparation failed; retry or a new revision is required.</summary>
    Failed,

    /// <summary>The CPU or metadata budget cannot admit this content.</summary>
    BudgetLimited,
}
