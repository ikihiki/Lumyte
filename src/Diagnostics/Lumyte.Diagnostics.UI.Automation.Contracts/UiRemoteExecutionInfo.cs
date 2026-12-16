namespace Lumyte.Diagnostics.UI.Automation.Contracts;

/// <summary>Versioned owner-only execution information, independent of the legacy failure trace.</summary>
/// <param name="SchemaVersion">The execution schema, currently one.</param>
/// <param name="JobId">The retained job identity.</param>
/// <param name="TargetId">The exact target registration identity.</param>
/// <param name="Operation">The closed operation kind.</param>
/// <param name="State">The actual job state, not an inferred input outcome.</param>
/// <param name="DroppedEvents">Events omitted after reaching the fixed per-job capacity.</param>
/// <param name="Events">At most 32 actual execution events.</param>
/// <param name="Frame">Actual screenshot drawing metadata when available.</param>
public sealed record UiRemoteExecutionInfo(int SchemaVersion, Guid JobId, Guid TargetId, string Operation, string State, int DroppedEvents, UiRemoteExecutionEvent[] Events, UiRemoteFrameMetadata? Frame);
