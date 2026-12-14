namespace Lumyte.Graphics.Pipelines;

/// <summary>Owns a typed input stage's acquisition, validation and logical projection contract.</summary>
/// <typeparam name="TFrame">The invocation frame type.</typeparam>
/// <typeparam name="TInput">The logical input payload type.</typeparam>
public sealed class GraphicsInputStage<TFrame, TInput> : IGraphicsInputStage<TFrame>
{
    /// <summary>Initializes a new instance of the <see cref="GraphicsInputStage{TFrame, TInput}"/> class.</summary>
    /// <param name="contract">This input stage's immutable acquisition contract.</param>
    public GraphicsInputStage(GraphicsStageContract<TFrame, TInput> contract)
    {
        ArgumentNullException.ThrowIfNull(contract);
        if (contract.InputProjection is null)
        {
            throw new ArgumentException("An input stage requires an acquisition projection.", nameof(contract));
        }

        Contract = contract;
    }

    /// <summary>Gets this stage's immutable typed contract.</summary>
    public GraphicsStageContract<TFrame, TInput> Contract { get; }

    /// <inheritdoc/>
    int IGraphicsInputStage<TFrame>.CpuFieldCount => Contract.Input.Fields.Count(item => item is not GraphicsResourceField);

    /// <inheritdoc/>
    GraphicsInvocationAdmission IGraphicsInputStage<TFrame>.Acquire(TFrame frame, IReadOnlyDictionary<GraphicsResourceField, GraphicsLogicalResource> native, IReadOnlyDictionary<GraphicsResourceField, GraphicsLogicalResource> output)
    {
        var projection = new GraphicsInputProjection<TFrame>(Contract.Input, frame, Contract.ValidateInput, native);
        TInput value = Contract.InputProjection!(projection);
        Contract.CheckResult(value, output);
        var state = new GraphicsInvocationState();
        state.Set(0, value);
        return new(state, native.ToDictionary(pair => pair.Value, pair => projection.Native(pair.Key)));
    }
}
