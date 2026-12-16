using System.Numerics;

namespace Lumyte.UI;

/// <summary>Reports mouse presence on a prepared hit path without capture or input consumption.</summary>
/// <param name="PointerId">The host pointer identity.</param>
/// <param name="IsInside">Whether the receiver remains on the current hit path.</param>
/// <param name="Position">The receiver-body-local pointer position.</param>
public readonly record struct UiPointerPresenceState(long PointerId, bool IsInside, Vector2 Position);
