namespace Lumyte.UI;

/// <summary>A passive configuration; mounted state and layout belong to an element.</summary>
public abstract partial class Widget
{
    internal UiUseEnvironment? ProvidedContexts { get; set; }
}
