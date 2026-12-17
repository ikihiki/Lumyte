namespace Lumyte.UI;

/// <summary>Stores immutable placement metadata.</summary>
public abstract partial class Widget
{
    internal UiParentData[] ParentData { get; private set; } = [];

    internal void AddParentData(UiParentData data) => ParentData = [.. ParentData, data];
}
