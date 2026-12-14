namespace Lumyte.Graphics.Pipelines;

/// <summary>Combines a frame input with the current recording's history access.</summary>
/// <typeparam name="T">The frame input type.</typeparam>
public readonly record struct GraphicsStateInput<T>(T Input, GraphicsStateContext State);
