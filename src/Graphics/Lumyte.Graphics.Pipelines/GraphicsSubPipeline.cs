namespace Lumyte.Graphics.Pipelines;

/// <summary>Authors a definition-local child boundary with no runtime state or native allocation.</summary>
/// <typeparam name="T">The child input payload type.</typeparam>
public sealed class GraphicsSubPipeline<T>
{
    private readonly GraphicsPipelineTemplateBuilder _builder;
    private bool _active = true;

    internal GraphicsSubPipeline(GraphicsPipelineTemplateBuilder builder, GraphicsValue<T> input)
    {
        _builder = builder;
        Input = Wrap(input);
    }

    /// <summary>Gets this child boundary's typed input.</summary>
    public GraphicsValue<T> Input { get; }

    /// <summary>Connects a stage owned by this child boundary.</summary>
    /// <typeparam name="TInput">The stage input type.</typeparam>
    /// <typeparam name="TResult">The stage result type.</typeparam>
    /// <param name="name">The diagnostic name.</param>
    /// <param name="input">The child-local producer.</param>
    /// <param name="stage">The immutable stage definition.</param>
    /// <returns>The child-local result.</returns>
    public GraphicsValue<TResult> Stage<TInput, TResult>(string name, GraphicsValue<TInput> input, GraphicsCpuStage<TInput, TResult> stage)
        => Wrap(_builder.Stage(name, Unwrap(input), stage));

    /// <summary>Connects a stage owned by this child boundary.</summary>
    /// <typeparam name="TInput">The stage input type.</typeparam>
    /// <typeparam name="TResult">The stage result type.</typeparam>
    /// <param name="name">The diagnostic name.</param>
    /// <param name="input">The child-local producer.</param>
    /// <param name="stage">The immutable stage definition.</param>
    /// <returns>The child-local result.</returns>
    public GraphicsValue<TResult> Stage<TInput, TResult>(string name, GraphicsValue<TInput> input, GraphicsRecordingStage<TInput, TResult> stage)
        => Wrap(_builder.Stage(name, Unwrap(input), stage));

    /// <summary>Connects a stage owned by this child boundary.</summary>
    /// <typeparam name="TInput">The stage input type.</typeparam>
    /// <typeparam name="TResult">The stage result type.</typeparam>
    /// <param name="name">The diagnostic name.</param>
    /// <param name="input">The child-local producer.</param>
    /// <param name="stage">The immutable stage definition.</param>
    /// <returns>The child-local result.</returns>
    public GraphicsValue<TResult> StageAsync<TInput, TResult>(string name, GraphicsValue<TInput> input, GraphicsAsyncCpuStage<TInput, TResult> stage)
        => Wrap(_builder.StageAsync(name, Unwrap(input), stage));

    /// <summary>Connects a stage owned by this child boundary.</summary>
    /// <typeparam name="TInput">The stage input type.</typeparam>
    /// <typeparam name="TResult">The stage result type.</typeparam>
    /// <param name="name">The diagnostic name.</param>
    /// <param name="input">The child-local producer.</param>
    /// <param name="stage">The immutable stage definition.</param>
    /// <returns>The child-local result.</returns>
    public GraphicsValue<TResult> Stage<TInput, TResult>(string name, GraphicsValue<TInput> input, GraphicsCpuStageFactory<TInput, TResult> stage)
        => Wrap(_builder.Stage(name, Unwrap(input), stage));

    /// <summary>Connects a stage owned by this child boundary.</summary>
    /// <typeparam name="TInput">The stage input type.</typeparam>
    /// <typeparam name="TResult">The stage result type.</typeparam>
    /// <param name="name">The diagnostic name.</param>
    /// <param name="input">The child-local producer.</param>
    /// <param name="stage">The immutable stage definition.</param>
    /// <returns>The child-local result.</returns>
    public GraphicsValue<TResult> Stage<TInput, TResult>(string name, GraphicsValue<TInput> input, GraphicsRecordingStageFactory<TInput, TResult> stage)
        => Wrap(_builder.Stage(name, Unwrap(input), stage));

    /// <summary>Connects a stage owned by this child boundary.</summary>
    /// <typeparam name="TInput">The stage input type.</typeparam>
    /// <typeparam name="TResult">The stage result type.</typeparam>
    /// <param name="name">The diagnostic name.</param>
    /// <param name="input">The child-local producer.</param>
    /// <param name="stage">The immutable stage definition.</param>
    /// <returns>The child-local result.</returns>
    public GraphicsValue<TResult> StageAsync<TInput, TResult>(string name, GraphicsValue<TInput> input, GraphicsAsyncCpuStageFactory<TInput, TResult> stage)
        => Wrap(_builder.StageAsync(name, Unwrap(input), stage));

    /// <summary>Authors a nested child boundary.</summary>
    /// <typeparam name="TInput">The nested input type.</typeparam>
    /// <typeparam name="TResult">The nested result type.</typeparam>
    /// <param name="name">The diagnostic name.</param>
    /// <param name="input">The child-local producer.</param>
    /// <param name="define">The synchronous static definition callback.</param>
    /// <returns>The nested child's returned result.</returns>
    public GraphicsValue<TResult> SubPipeline<TInput, TResult>(string name, GraphicsValue<TInput> input, Func<GraphicsSubPipeline<TInput>, GraphicsValue<TResult>> define)
        => Wrap(_builder.SubPipeline(name, Unwrap(input), define));

    internal void Close() => _active = false;

    internal GraphicsValue<TValue> Unwrap<TValue>(GraphicsValue<TValue> value)
    {
        if (!_active || !ReferenceEquals(value.Owner, this))
        {
            throw new ArgumentException("Child is closed or value belongs to another boundary.", nameof(value));
        }

        _builder.EnterChild(this);
        return new(_builder, value.Index, value.Shape, value.Resources, value.Producer, value.Recording);
    }

    private GraphicsValue<TValue> Wrap<TValue>(GraphicsValue<TValue> value) => new(this, value.Index, value.Shape, value.Resources, value.Producer, value.Recording);
}
