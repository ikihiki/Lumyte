namespace Lumyte.UI;

/// <summary>Ends a host pointer's hover without cancelling its press, capture or keyboard focus.</summary>
/// <param name="PointerId">The nonnegative host pointer identity.</param>
public sealed record UiPointerPresenceLostInput(long PointerId) : UiInput;
