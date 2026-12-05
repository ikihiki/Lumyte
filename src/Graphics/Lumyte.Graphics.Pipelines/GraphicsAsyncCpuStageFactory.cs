namespace Lumyte.Graphics.Pipelines;

/// <summary>Specializes a stage's static contract from its input schema during authoring.</summary>
/// <typeparam name="T">The input payload type.</typeparam>
/// <typeparam name="TResult">The result type.</typeparam>
public sealed class GraphicsAsyncCpuStageFactory<T, TResult>
{
    /// <summary>Initializes a new instance of the <see cref="GraphicsAsyncCpuStageFactory{T, TResult}"/> class.</summary>
    /// <param name="specialize">The pure definition-time specialization.</param>
    public GraphicsAsyncCpuStageFactory(Func<GraphicsShape<T>, GraphicsAsyncCpuStage<T, TResult>> specialize)
    {
        ArgumentNullException.ThrowIfNull(specialize);
        Specialize = specialize;
    }

    internal Func<GraphicsShape<T>, GraphicsAsyncCpuStage<T, TResult>> Specialize { get; }
}
