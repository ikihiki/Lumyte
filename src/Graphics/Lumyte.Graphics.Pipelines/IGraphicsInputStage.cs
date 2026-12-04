namespace Lumyte.Graphics.Pipelines;

/// <summary>Acquires one typed input stage without retaining frame values in its definition.</summary>
/// <typeparam name="TFrame">The invocation frame type.</typeparam>
internal interface IGraphicsInputStage<TFrame>
{
    /// <summary>Gets the static CPU input-field count.</summary>
    int CpuFieldCount { get; }

    /// <summary>Validates and acquires the input stage once for this admission.</summary>
    /// <param name="frame">The borrowed invocation frame.</param>
    /// <param name="native">The definition-local native input identities.</param>
    /// <param name="output">The stage's declared output provenance.</param>
    /// <returns>The fresh invocation-local values.</returns>
    GraphicsInvocationAdmission Acquire(TFrame frame, IReadOnlyDictionary<GraphicsResourceField, GraphicsLogicalResource> native, IReadOnlyDictionary<GraphicsResourceField, GraphicsLogicalResource> output);
}
