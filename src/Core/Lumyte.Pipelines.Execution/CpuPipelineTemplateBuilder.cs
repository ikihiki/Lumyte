namespace Lumyte.Pipelines.Execution;

/// <summary>Typed metadata construction scope. No user operation runs during construction.</summary>
/// <typeparam name="TInput">The input type.</typeparam>
public sealed partial class CpuPipelineTemplateBuilder<TInput> : IDisposable
{
    private readonly CpuGraph _graph;
    private readonly string _name;

    /// <summary>Initializes a new instance of the <see cref="CpuPipelineTemplateBuilder{TInput}"/> class.</summary>
    /// <param name="name">The diagnostic name.</param>
    /// <param name="budget">Finite metadata capacities.</param>
    public CpuPipelineTemplateBuilder(string name, PipelineBudget? budget = null)
    {
        ArgumentException.ThrowIfNullOrWhiteSpace(name);
        _name = name;
        _graph = new CpuGraph(budget);
        _graph.Input<TInput>();
    }

    /// <summary>Gets the typed input symbol.</summary>
    public CpuTemplateValue<TInput> Input => new(_graph.Owner, 0);

    /// <summary>Adds a typed operation without evaluating it.</summary>
    /// <typeparam name="T">The unary argument type.</typeparam>
    /// <typeparam name="TResult">The operation result type.</typeparam>
    /// <param name="name">Unique stage name.</param>
    /// <param name="input">The typed input.</param>
    /// <param name="operation">The typed operation.</param>
    /// <param name="condition">Optional local branch condition.</param>
    /// <returns>The output symbol.</returns>
    public CpuTemplateValue<TResult> Stage<T, TResult>(string name, CpuTemplateValue<T> input, Func<T, TResult> operation, CpuCondition condition = default)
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
    public CpuTemplateValue<TResult> Stage<TLeft, TRight, TResult>(string name, CpuTemplateValue<TLeft> left, CpuTemplateValue<TRight> right, Func<TLeft, TRight, TResult> operation, CpuCondition condition = default)
        => new(_graph.Owner, _graph.Binary(name, Verify(left, condition), Verify(right), operation, condition));

    /// <summary>Adds a typed operation without evaluating it.</summary>
    /// <typeparam name="T">The unary argument type.</typeparam>
    /// <typeparam name="TResult">The operation result type.</typeparam>
    /// <param name="name">Unique stage name.</param>
    /// <param name="input">The typed input.</param>
    /// <param name="operation">The typed operation.</param>
    /// <param name="condition">Optional local branch condition.</param>
    /// <returns>The output symbol.</returns>
    public CpuTemplateValue<TResult> StageAsync<T, TResult>(string name, CpuTemplateValue<T> input, Func<T, CancellationToken, ValueTask<TResult>> operation, CpuCondition condition = default)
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
    public CpuTemplateValue<TResult> StageAsync<TLeft, TRight, TResult>(string name, CpuTemplateValue<TLeft> left, CpuTemplateValue<TRight> right, Func<TLeft, TRight, CancellationToken, ValueTask<TResult>> operation, CpuCondition condition = default)
        => new(_graph.Owner, _graph.AsyncBinary(name, Verify(left, condition), Verify(right), operation, condition));

    /// <summary>Adds a boolean control node.</summary>
    /// <param name="name">Unique stage name.</param>
    /// <param name="decision">The boolean value.</param>
    /// <returns>Local branch conditions.</returns>
    public CpuBranch Branch(string name, CpuTemplateValue<bool> decision) => _graph.Branch(name, Verify(decision));

    /// <summary>Selects exactly one available candidate.</summary>
    /// <typeparam name="T">The result type.</typeparam>
    /// <param name="name">Unique stage name.</param>
    /// <param name="left">First candidate.</param>
    /// <param name="right">Distinct second candidate.</param>
    /// <returns>The selected symbol.</returns>
    public CpuTemplateValue<T> Merge<T>(string name, CpuTemplateValue<T> left, CpuTemplateValue<T> right) => new(_graph.Owner, _graph.Merge<T>(name, Verify(left), Verify(right)));

    /// <summary>Appends an independent invocation of immutable template metadata.</summary>
    /// <typeparam name="T">The template input type.</typeparam>
    /// <typeparam name="TOutput">The output type.</typeparam>
    /// <param name="name">Unique invocation name.</param>
    /// <param name="template">The open template to pin.</param>
    /// <param name="input">The local input symbol.</param>
    /// <param name="condition">Optional activation condition.</param>
    /// <returns>The invocation output.</returns>
    public CpuTemplateValue<TOutput> Invoke<T, TOutput>(string name, CpuPipelineTemplate<T, TOutput> template, CpuTemplateValue<T> input, CpuCondition condition = default)
        => new(_graph.Owner, _graph.Invoke(name, template, Verify(input, condition), condition));

    /// <summary>Constructs a private child graph whose exported value waits for every child member to terminate.</summary>
    /// <typeparam name="T">The child input type.</typeparam>
    /// <typeparam name="TOutput">The exported output type.</typeparam>
    /// <param name="name">Unique structural call-site name.</param>
    /// <param name="input">The parent input symbol.</param>
    /// <param name="configure">Runs once during construction; returns the sole child-owned export.</param>
    /// <param name="condition">Optional child activation condition.</param>
    /// <returns>A parent-owned value released after the entire child group terminates successfully.</returns>
    public CpuTemplateValue<TOutput> SubPipeline<T, TOutput>(string name, CpuTemplateValue<T> input, Func<CpuSubPipelineBuilder<T>, CpuValue<TOutput>> configure, CpuCondition condition = default)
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
    public CpuTemplateValue<TOutput> SubPipeline<T, TOutput>(string name, CpuTemplateValue<T> input, Func<CpuSubPipelineBuilder<T>, CpuValue<TOutput>> configure, CpuSubPipelineExecutionMode executionMode, CpuCondition condition = default)
        => new(_graph.Owner, _graph.SubPipeline(name, Verify(input, condition), configure, condition, executionMode));

    /// <summary>Seals construction on the first attempt, including failed validation.</summary>
    /// <typeparam name="TOutput">The output type.</typeparam>
    /// <param name="output">The local selected output.</param>
    /// <returns>The immutable template.</returns>
    public CpuPipelineTemplate<TInput, TOutput> Build<TOutput>(CpuTemplateValue<TOutput> output)
    {
        _graph.VerifyConstructionAllowed();
        try
        {
            int selected = Verify(output);
            CpuDefinition definition = _graph.Freeze();
            return new CpuPipelineTemplate<TInput, TOutput>(_name, definition, selected);
        }
        finally
        {
            _graph.Close();
        }
    }

    /// <summary>Abandons the scope without invalidating completed products.</summary>
    public void Dispose()
    {
        _graph.VerifyDisposalAllowed();
        _graph.Close();
    }

    private int Verify<T>(CpuTemplateValue<T> value, CpuCondition condition = default)
    {
        if (condition.Owner is not null && condition.Owner != _graph.Owner)
        {
            throw new ArgumentException("Foreign branch condition.", nameof(condition));
        }

        return _graph.Verify(value.Owner, value.Stage);
    }
}
