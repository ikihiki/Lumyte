namespace Lumyte.Pipelines.Execution;

/// <summary>A private child construction scope, closed after its configuration callback returns. No execution or runtime is created.</summary>
/// <typeparam name="TInput">The input type.</typeparam>
public sealed partial class CpuSubPipelineBuilder<TInput>
{
    private readonly CpuGraph _graph;

    internal CpuSubPipelineBuilder(PipelineBudget budget, bool synchronousOnly = false, int depth = 0)
    {
        _graph = new CpuGraph(budget, synchronousOnly, depth);
        _graph.Input<TInput>();
    }

    /// <summary>Gets the typed input symbol.</summary>
    public CpuValue<TInput> Input => new(_graph.Owner, 0);

    /// <summary>Adds a typed operation without evaluating it.</summary>
    /// <typeparam name="T">The unary argument type.</typeparam>
    /// <typeparam name="TResult">The operation result type.</typeparam>
    /// <param name="name">Unique stage name.</param>
    /// <param name="input">The typed input.</param>
    /// <param name="operation">The typed operation.</param>
    /// <param name="condition">Optional local branch condition.</param>
    /// <returns>The output symbol.</returns>
    public CpuValue<TResult> Stage<T, TResult>(string name, CpuValue<T> input, Func<T, TResult> operation, CpuCondition condition = default)
        => new(_graph.Owner, _graph.Unary(name, Verify(input, condition), operation, condition));

    /// <summary>Adds a typed operation without evaluating it.</summary>
    /// <typeparam name="TLeft">The first argument type.</typeparam>
    /// <typeparam name="TRight">The second argument type.</typeparam>
    /// <typeparam name="TResult">The operation result type.</typeparam>
    /// <param name="name">Unique stage name.</param>
    /// <param name="left">The typed left.</param>
    /// <param name="right">The typed right.</param>
    /// <param name="operation">The typed operation.</param>
    /// <param name="condition">Optional local branch condition.</param>
    /// <returns>The output symbol.</returns>
    public CpuValue<TResult> Stage<TLeft, TRight, TResult>(string name, CpuValue<TLeft> left, CpuValue<TRight> right, Func<TLeft, TRight, TResult> operation, CpuCondition condition = default)
        => new(_graph.Owner, _graph.Binary(name, Verify(left, condition), Verify(right), operation, condition));

    /// <summary>Adds a typed operation without evaluating it.</summary>
    /// <typeparam name="T">The unary argument type.</typeparam>
    /// <typeparam name="TResult">The operation result type.</typeparam>
    /// <param name="name">Unique stage name.</param>
    /// <param name="input">The typed input.</param>
    /// <param name="operation">The typed operation.</param>
    /// <param name="condition">Optional local branch condition.</param>
    /// <returns>The output symbol.</returns>
    public CpuValue<TResult> StageAsync<T, TResult>(string name, CpuValue<T> input, Func<T, CancellationToken, ValueTask<TResult>> operation, CpuCondition condition = default)
        => new(_graph.Owner, _graph.AsyncUnary(name, Verify(input, condition), operation, condition));

    /// <summary>Adds a typed operation without evaluating it.</summary>
    /// <typeparam name="TLeft">The first argument type.</typeparam>
    /// <typeparam name="TRight">The second argument type.</typeparam>
    /// <typeparam name="TResult">The operation result type.</typeparam>
    /// <param name="name">Unique stage name.</param>
    /// <param name="left">The typed left.</param>
    /// <param name="right">The typed right.</param>
    /// <param name="operation">The typed operation.</param>
    /// <param name="condition">Optional local branch condition.</param>
    /// <returns>The output symbol.</returns>
    public CpuValue<TResult> StageAsync<TLeft, TRight, TResult>(string name, CpuValue<TLeft> left, CpuValue<TRight> right, Func<TLeft, TRight, CancellationToken, ValueTask<TResult>> operation, CpuCondition condition = default)
        => new(_graph.Owner, _graph.AsyncBinary(name, Verify(left, condition), Verify(right), operation, condition));

    /// <summary>Adds a boolean control node.</summary>
    /// <param name="name">Unique stage name.</param>
    /// <param name="decision">The boolean value.</param>
    /// <returns>Local branch conditions.</returns>
    public CpuBranch Branch(string name, CpuValue<bool> decision) => _graph.Branch(name, Verify(decision));

    /// <summary>Selects exactly one available candidate.</summary>
    /// <typeparam name="T">The result type.</typeparam>
    /// <param name="name">Unique stage name.</param>
    /// <param name="left">First candidate.</param>
    /// <param name="right">Distinct second candidate.</param>
    /// <returns>The selected symbol.</returns>
    public CpuValue<T> Merge<T>(string name, CpuValue<T> left, CpuValue<T> right)
    {
        if (left.Owner == right.Owner && left.Stage == right.Stage)
        {
            throw new ArgumentException("Merge requires distinct candidates.", nameof(right));
        }

        return new(_graph.Owner, _graph.Merge<T>(name, Verify(left), Verify(right)));
    }

    /// <summary>Appends an independent invocation of immutable template metadata.</summary>
    /// <typeparam name="T">The template input type.</typeparam>
    /// <typeparam name="TOutput">The output type.</typeparam>
    /// <param name="name">Unique invocation name.</param>
    /// <param name="template">The open template to pin.</param>
    /// <param name="input">The local input symbol.</param>
    /// <param name="condition">Optional activation condition.</param>
    /// <returns>The invocation output.</returns>
    public CpuValue<TOutput> Invoke<T, TOutput>(string name, CpuPipelineTemplate<T, TOutput> template, CpuValue<T> input, CpuCondition condition = default)
        => new(_graph.Owner, _graph.Invoke(name, template, Verify(input, condition), condition));

    /// <summary>Constructs a private child graph whose exported value waits for every child member to terminate.</summary>
    /// <typeparam name="T">The child input type.</typeparam>
    /// <typeparam name="TOutput">The exported output type.</typeparam>
    /// <param name="name">Unique structural call-site name.</param>
    /// <param name="input">The parent input symbol.</param>
    /// <param name="configure">Runs once during construction; returns the sole child-owned export.</param>
    /// <param name="condition">Optional child activation condition.</param>
    /// <returns>A parent-owned value released after the entire child group terminates successfully.</returns>
    public CpuValue<TOutput> SubPipeline<T, TOutput>(string name, CpuValue<T> input, Func<CpuSubPipelineBuilder<T>, CpuValue<TOutput>> configure, CpuCondition condition = default)
        => new(_graph.Owner, _graph.SubPipeline(name, Verify(input, condition), configure, condition));

    /// <summary>Constructs a private child graph with an explicit dispatch mode. SingleCommand rejects all asynchronous members.</summary>
    /// <typeparam name="T">Child input type.</typeparam>
    /// <typeparam name="TOutput">Export type.</typeparam>
    /// <param name="name">Unique structural name.</param>
    /// <param name="input">Parent input symbol.</param>
    /// <param name="configure">Construction-only child callback.</param>
    /// <param name="executionMode">Child dispatch mode.</param>
    /// <param name="condition">Optional activation condition.</param>
    /// <returns>The parent-owned completion export.</returns>
    public CpuValue<TOutput> SubPipeline<T, TOutput>(string name, CpuValue<T> input, Func<CpuSubPipelineBuilder<T>, CpuValue<TOutput>> configure, CpuSubPipelineExecutionMode executionMode, CpuCondition condition = default)
        => new(_graph.Owner, _graph.SubPipeline(name, Verify(input, condition), configure, condition, executionMode));

    internal int VerifyOutput<T>(CpuValue<T> value) => Verify(value);

    internal CpuDefinition Freeze() => _graph.Freeze();

    internal void Close() => _graph.Close();

    private int Verify<T>(CpuValue<T> value, CpuCondition condition = default)
    {
        if (condition.Owner is not null && condition.Owner != _graph.Owner)
        {
            throw new ArgumentException("Foreign branch condition.", nameof(condition));
        }

        return _graph.Verify(value.Owner, value.Stage);
    }
}
