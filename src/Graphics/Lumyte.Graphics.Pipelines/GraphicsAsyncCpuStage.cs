namespace Lumyte.Graphics.Pipelines;

/// <summary>Stores an immutable typed stage recipe with its mandatory resource contract.</summary>
/// <typeparam name="T">The input payload type.</typeparam>
/// <typeparam name="TResult">The output payload type.</typeparam>
public sealed class GraphicsAsyncCpuStage<T, TResult>
{
    /// <summary>Initializes a new instance of the <see cref="GraphicsAsyncCpuStage{T, TResult}"/> class.</summary>
    /// <param name="contract">The static typed contract.</param>
    /// <param name="body">The immutable stage recipe.</param>
    public GraphicsAsyncCpuStage(GraphicsStageContract<T, TResult> contract, Func<GraphicsCpuStageContext, T, CancellationToken, ValueTask<TResult>> body)
    {
        ArgumentNullException.ThrowIfNull(contract);
        ArgumentNullException.ThrowIfNull(body);
        if (contract.InputProjection is not null)
        {
            throw new ArgumentException("Root acquisition is not a stage contract.", nameof(contract));
        }

        Contract = contract;
        Body = body;
    }

    /// <summary>Gets this stage's immutable typed contract.</summary>
    public GraphicsStageContract<T, TResult> Contract { get; }

    internal Func<GraphicsCpuStageContext, T, CancellationToken, ValueTask<TResult>> Body { get; }
}
