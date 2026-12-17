namespace Lumyte.Diagnostics.UI.Automation.Contracts;

/// <summary>Detached geometry from the actual pixel recording; no semantic values.</summary>
/// <param name="SurfaceId">The recorded surface identity.</param>
/// <param name="ViewportWidth">The recorded logical viewport width.</param>
/// <param name="ViewportHeight">The recorded logical viewport height.</param>
/// <param name="Targets">At most 64 visible stable geometries from this frame.</param>
public sealed record UiRemoteFrameMetadata(Guid SurfaceId, double ViewportWidth, double ViewportHeight, UiRemoteExecutionTarget[] Targets);
