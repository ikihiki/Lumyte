namespace Lumyte.Virtualization;

/// <summary>The nested visible, preparation and retention regions.</summary>
/// <param name="Visible">The drawn region.</param>
/// <param name="Preload">The region eligible for preparation.</param>
/// <param name="Retention">The region preferred for retention.</param>
public sealed record VirtualView(VirtualBounds Visible, VirtualBounds Preload, VirtualBounds Retention);
