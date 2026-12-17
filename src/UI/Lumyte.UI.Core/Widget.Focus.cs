using Lumyte.Composition;

namespace Lumyte.UI;

/// <summary>A passive, replaceable configuration with construction-time child ownership.</summary>
public abstract partial class Widget
{
    /// <summary>Gets or sets a value indicating whether this declaration participates in focus traversal.</summary>
    [ComposeParameter]
    public bool Focusable { get; set; }
}
