namespace Lumyte.Diagnostics.UI.Automation.Contracts;

/// <summary>Geometry only; never contains labels, search values or editable text.</summary>
/// <param name="SurfaceId">The original surface identity.</param>
/// <param name="ElementId">The nonreused decimal element identity.</param>
/// <param name="Bounds">The actual clipped logical bounds.</param>
/// <param name="ViewportWidth">The actual logical viewport width.</param>
/// <param name="ViewportHeight">The actual logical viewport height.</param>
public sealed record UiRemoteExecutionTarget(Guid SurfaceId, string ElementId, UiRemoteRect Bounds, double ViewportWidth, double ViewportHeight);
