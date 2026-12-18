using Lumyte.Composition;

namespace Lumyte.UI;

/// <summary>A passive, replaceable configuration with construction-time child ownership.</summary>
public abstract partial class Widget
{
    /// <summary>Gets or sets a value indicating whether this node and its descendants are clipped to its local bounds.</summary>
    [ComposeParameter]
    public bool ClipToBounds { get; set; }
}
