namespace Lumyte.Graphics.Pipelines;

/// <summary>Specializes a stage's static contract from its input schema during authoring.</summary>
/// <typeparam name="T">The input payload type.</typeparam>
/// <typeparam name="TResult">The result type.</typeparam>
public sealed class GraphicsRecordingStageFactory<T, TResult>
{
    /// <summary>Initializes a new instance of the <see cref="GraphicsRecordingStageFactory{T, TResult}"/> class.</summary>
    /// <param name="specialize">The pure definition-time specialization.</param>
    public GraphicsRecordingStageFactory(Func<GraphicsShape<T>, GraphicsRecordingStage<T, TResult>> specialize)
    {
        ArgumentNullException.ThrowIfNull(specialize);
        Specialize = specialize;
    }

    internal Func<GraphicsShape<T>, GraphicsRecordingStage<T, TResult>> Specialize { get; }
}
