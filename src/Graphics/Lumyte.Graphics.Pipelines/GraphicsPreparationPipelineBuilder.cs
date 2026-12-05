namespace Lumyte.Graphics.Pipelines;

/// <summary>Authors typed preparation components without a device, graph handles or runtime work.</summary>
/// <typeparam name="TInput">The fresh invocation input type.</typeparam>
internal sealed class GraphicsPreparationPipelineBuilder<TInput>
{
    private readonly object _owner = new();
    private readonly List<GraphicsPreparationNode> _nodes = [];
    private bool _compiled;

    /// <summary>Gets the borrowed per-invocation input symbol.</summary>
    public GraphicsPreparationValue<TInput> Input => new(_owner, 0);

    /// <summary>Adds an ordered synchronous typed component; disposable outputs transfer ownership immediately.</summary>
    /// <typeparam name="T">The component input type.</typeparam>
    /// <typeparam name="TResult">The component output type.</typeparam>
    /// <param name="name">The immutable diagnostic name.</param>
    /// <param name="input">A symbol from this definition.</param>
    /// <param name="operation">The immutable recipe; transfer partial owners with context.Own.</param>
    /// <returns>The typed output symbol.</returns>
    public GraphicsPreparationValue<TResult> Stage<T, TResult>(string name, GraphicsPreparationValue<T> input, Func<GraphicsTemplatePreparationContext, T, TResult> operation)
    {
        ArgumentNullException.ThrowIfNull(operation);
        return Add<TResult>(new GraphicsPreparationNode<T, TResult>(name, Check(input), (context, value, _) => ValueTask.FromResult(operation(context, value)), false));
    }

    /// <summary>Adds an ordered cancellable asynchronous component; disposable outputs transfer ownership immediately.</summary>
    /// <typeparam name="T">The component input type.</typeparam>
    /// <typeparam name="TResult">The component output type.</typeparam>
    /// <param name="name">The immutable diagnostic name.</param>
    /// <param name="input">A symbol from this definition.</param>
    /// <param name="operation">The immutable recipe; transfer partial owners before suspension.</param>
    /// <returns>The typed output symbol.</returns>
    public GraphicsPreparationValue<TResult> StageAsync<T, TResult>(string name, GraphicsPreparationValue<T> input, Func<GraphicsTemplatePreparationContext, T, CancellationToken, ValueTask<TResult>> operation)
    {
        ArgumentNullException.ThrowIfNull(operation);
        return Add<TResult>(new GraphicsPreparationNode<T, TResult>(name, Check(input), operation, true));
    }

    /// <summary>Invokes an immutable component subpipeline with fresh typed child state.</summary>
    /// <typeparam name="T">The child input type.</typeparam>
    /// <typeparam name="TResult">The child result type.</typeparam>
    /// <param name="name">The immutable diagnostic name.</param>
    /// <param name="input">The parent-owned input symbol.</param>
    /// <param name="pipeline">The reusable child definition, never an executable instance.</param>
    /// <returns>The result released after all started child stages drain.</returns>
    public GraphicsPreparationValue<TResult> SubPipeline<T, TResult>(string name, GraphicsPreparationValue<T> input, GraphicsPreparationPipeline<T, TResult> pipeline)
    {
        ArgumentNullException.ThrowIfNull(pipeline);
        return Add<TResult>(new GraphicsPreparationNode<T, TResult>(name, Check(input), pipeline.ExecuteAsync, pipeline.IsAsynchronous, true));
    }

    /// <summary>Freezes component recipes; no native resource or preparation context is retained.</summary>
    /// <typeparam name="TOutput">The exported result type.</typeparam>
    /// <param name="output">The child-owned output symbol.</param>
    /// <returns>An immutable reusable preparation definition.</returns>
    public GraphicsPreparationPipeline<TInput, TOutput> Compile<TOutput>(GraphicsPreparationValue<TOutput> output)
    {
        int index = Check(output);
        _compiled = true;
        return new(_nodes.ToArray(), index);
    }

    private int Check<T>(GraphicsPreparationValue<T> value)
    {
        ObjectDisposedException.ThrowIf(_compiled, this);
        if (!ReferenceEquals(value.Owner, _owner) || value.Index < 0 || value.Index > _nodes.Count)
        {
            throw new ArgumentException("Preparation value is default or belongs to another definition.", nameof(value));
        }

        return value.Index;
    }

    private GraphicsPreparationValue<T> Add<T>(GraphicsPreparationNode node)
    {
        ArgumentException.ThrowIfNullOrWhiteSpace(node.Name);
        if (node.Name.Length > 256 || _nodes.Count >= 4096)
        {
            throw new ArgumentException("Preparation name or stage budget exceeded.", nameof(node));
        }

        _nodes.Add(node);
        return new(_owner, _nodes.Count);
    }
}
