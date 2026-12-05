namespace Lumyte.Graphics.Pipelines;

/// <summary>A typed preparation result identity, never an instance value or native allocation.</summary>
/// <typeparam name="T">The component result type.</typeparam>
internal readonly struct GraphicsPreparationValue<T>
{
    internal GraphicsPreparationValue(object owner, int index)
    {
        Owner = owner;
        Index = index;
    }

    internal object? Owner { get; }

    internal int Index { get; }
}
