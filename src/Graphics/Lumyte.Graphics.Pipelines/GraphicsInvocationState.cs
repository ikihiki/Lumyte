namespace Lumyte.Graphics.Pipelines;

internal sealed class GraphicsInvocationState
{
    internal List<object?> Values { get; } = [];

    internal void Set(int index, object? value)
    {
        while (Values.Count <= index)
        {
            Values.Add(null);
        }

        Values[index] = value;
    }
}
