namespace Lumyte.Pipelines.Execution;

/// <inheritdoc cref="CpuPipelineTemplateBuilder{TInput}"/>
public sealed partial class CpuPipelineTemplateBuilder<TInput>
{
    /// <summary>Adds one strongly typed 3-input synchronous operation without evaluating it.</summary>
    /// <typeparam name="T1">Argument 1 type.</typeparam>
    /// <typeparam name="T2">Argument 2 type.</typeparam>
    /// <typeparam name="T3">Argument 3 type.</typeparam>
    /// <typeparam name="TResult">Result type.</typeparam>
    /// <param name="name">Unique stage name.</param>
    /// <param name="input1">Argument 1 symbol.</param>
    /// <param name="input2">Argument 2 symbol.</param>
    /// <param name="input3">Argument 3 symbol.</param>
    /// <param name="operation">Typed operation.</param>
    /// <param name="condition">Optional local branch condition.</param>
    /// <returns>The result symbol.</returns>
    public CpuTemplateValue<TResult> Stage<T1, T2, T3, TResult>(string name, CpuTemplateValue<T1> input1, CpuTemplateValue<T2> input2, CpuTemplateValue<T3> input3, Func<T1, T2, T3, TResult> operation, CpuCondition condition = default)
        => new(_graph.Owner, _graph.Arity3(name, Verify(input1, condition), Verify(input2), Verify(input3), operation, condition));

    /// <summary>Adds one strongly typed 3-input asynchronous operation without evaluating it.</summary>
    /// <typeparam name="T1">Argument 1 type.</typeparam>
    /// <typeparam name="T2">Argument 2 type.</typeparam>
    /// <typeparam name="T3">Argument 3 type.</typeparam>
    /// <typeparam name="TResult">Result type.</typeparam>
    /// <param name="name">Unique stage name.</param>
    /// <param name="input1">Argument 1 symbol.</param>
    /// <param name="input2">Argument 2 symbol.</param>
    /// <param name="input3">Argument 3 symbol.</param>
    /// <param name="operation">Typed operation, with cancellation token last.</param>
    /// <param name="condition">Optional local branch condition.</param>
    /// <returns>The result symbol.</returns>
    public CpuTemplateValue<TResult> StageAsync<T1, T2, T3, TResult>(string name, CpuTemplateValue<T1> input1, CpuTemplateValue<T2> input2, CpuTemplateValue<T3> input3, Func<T1, T2, T3, CancellationToken, ValueTask<TResult>> operation, CpuCondition condition = default)
        => new(_graph.Owner, _graph.AsyncArity3(name, Verify(input1, condition), Verify(input2), Verify(input3), operation, condition));

    /// <summary>Adds one strongly typed 4-input synchronous operation without evaluating it.</summary>
    /// <typeparam name="T1">Argument 1 type.</typeparam>
    /// <typeparam name="T2">Argument 2 type.</typeparam>
    /// <typeparam name="T3">Argument 3 type.</typeparam>
    /// <typeparam name="T4">Argument 4 type.</typeparam>
    /// <typeparam name="TResult">Result type.</typeparam>
    /// <param name="name">Unique stage name.</param>
    /// <param name="input1">Argument 1 symbol.</param>
    /// <param name="input2">Argument 2 symbol.</param>
    /// <param name="input3">Argument 3 symbol.</param>
    /// <param name="input4">Argument 4 symbol.</param>
    /// <param name="operation">Typed operation.</param>
    /// <param name="condition">Optional local branch condition.</param>
    /// <returns>The result symbol.</returns>
    public CpuTemplateValue<TResult> Stage<T1, T2, T3, T4, TResult>(string name, CpuTemplateValue<T1> input1, CpuTemplateValue<T2> input2, CpuTemplateValue<T3> input3, CpuTemplateValue<T4> input4, Func<T1, T2, T3, T4, TResult> operation, CpuCondition condition = default)
        => new(_graph.Owner, _graph.Arity4(name, Verify(input1, condition), Verify(input2), Verify(input3), Verify(input4), operation, condition));

    /// <summary>Adds one strongly typed 4-input asynchronous operation without evaluating it.</summary>
    /// <typeparam name="T1">Argument 1 type.</typeparam>
    /// <typeparam name="T2">Argument 2 type.</typeparam>
    /// <typeparam name="T3">Argument 3 type.</typeparam>
    /// <typeparam name="T4">Argument 4 type.</typeparam>
    /// <typeparam name="TResult">Result type.</typeparam>
    /// <param name="name">Unique stage name.</param>
    /// <param name="input1">Argument 1 symbol.</param>
    /// <param name="input2">Argument 2 symbol.</param>
    /// <param name="input3">Argument 3 symbol.</param>
    /// <param name="input4">Argument 4 symbol.</param>
    /// <param name="operation">Typed operation, with cancellation token last.</param>
    /// <param name="condition">Optional local branch condition.</param>
    /// <returns>The result symbol.</returns>
    public CpuTemplateValue<TResult> StageAsync<T1, T2, T3, T4, TResult>(string name, CpuTemplateValue<T1> input1, CpuTemplateValue<T2> input2, CpuTemplateValue<T3> input3, CpuTemplateValue<T4> input4, Func<T1, T2, T3, T4, CancellationToken, ValueTask<TResult>> operation, CpuCondition condition = default)
        => new(_graph.Owner, _graph.AsyncArity4(name, Verify(input1, condition), Verify(input2), Verify(input3), Verify(input4), operation, condition));

    /// <summary>Adds one strongly typed 5-input synchronous operation without evaluating it.</summary>
    /// <typeparam name="T1">Argument 1 type.</typeparam>
    /// <typeparam name="T2">Argument 2 type.</typeparam>
    /// <typeparam name="T3">Argument 3 type.</typeparam>
    /// <typeparam name="T4">Argument 4 type.</typeparam>
    /// <typeparam name="T5">Argument 5 type.</typeparam>
    /// <typeparam name="TResult">Result type.</typeparam>
    /// <param name="name">Unique stage name.</param>
    /// <param name="input1">Argument 1 symbol.</param>
    /// <param name="input2">Argument 2 symbol.</param>
    /// <param name="input3">Argument 3 symbol.</param>
    /// <param name="input4">Argument 4 symbol.</param>
    /// <param name="input5">Argument 5 symbol.</param>
    /// <param name="operation">Typed operation.</param>
    /// <param name="condition">Optional local branch condition.</param>
    /// <returns>The result symbol.</returns>
    public CpuTemplateValue<TResult> Stage<T1, T2, T3, T4, T5, TResult>(string name, CpuTemplateValue<T1> input1, CpuTemplateValue<T2> input2, CpuTemplateValue<T3> input3, CpuTemplateValue<T4> input4, CpuTemplateValue<T5> input5, Func<T1, T2, T3, T4, T5, TResult> operation, CpuCondition condition = default)
        => new(_graph.Owner, _graph.Arity5(name, Verify(input1, condition), Verify(input2), Verify(input3), Verify(input4), Verify(input5), operation, condition));

    /// <summary>Adds one strongly typed 5-input asynchronous operation without evaluating it.</summary>
    /// <typeparam name="T1">Argument 1 type.</typeparam>
    /// <typeparam name="T2">Argument 2 type.</typeparam>
    /// <typeparam name="T3">Argument 3 type.</typeparam>
    /// <typeparam name="T4">Argument 4 type.</typeparam>
    /// <typeparam name="T5">Argument 5 type.</typeparam>
    /// <typeparam name="TResult">Result type.</typeparam>
    /// <param name="name">Unique stage name.</param>
    /// <param name="input1">Argument 1 symbol.</param>
    /// <param name="input2">Argument 2 symbol.</param>
    /// <param name="input3">Argument 3 symbol.</param>
    /// <param name="input4">Argument 4 symbol.</param>
    /// <param name="input5">Argument 5 symbol.</param>
    /// <param name="operation">Typed operation, with cancellation token last.</param>
    /// <param name="condition">Optional local branch condition.</param>
    /// <returns>The result symbol.</returns>
    public CpuTemplateValue<TResult> StageAsync<T1, T2, T3, T4, T5, TResult>(string name, CpuTemplateValue<T1> input1, CpuTemplateValue<T2> input2, CpuTemplateValue<T3> input3, CpuTemplateValue<T4> input4, CpuTemplateValue<T5> input5, Func<T1, T2, T3, T4, T5, CancellationToken, ValueTask<TResult>> operation, CpuCondition condition = default)
        => new(_graph.Owner, _graph.AsyncArity5(name, Verify(input1, condition), Verify(input2), Verify(input3), Verify(input4), Verify(input5), operation, condition));

    /// <summary>Adds one strongly typed 6-input synchronous operation without evaluating it.</summary>
    /// <typeparam name="T1">Argument 1 type.</typeparam>
    /// <typeparam name="T2">Argument 2 type.</typeparam>
    /// <typeparam name="T3">Argument 3 type.</typeparam>
    /// <typeparam name="T4">Argument 4 type.</typeparam>
    /// <typeparam name="T5">Argument 5 type.</typeparam>
    /// <typeparam name="T6">Argument 6 type.</typeparam>
    /// <typeparam name="TResult">Result type.</typeparam>
    /// <param name="name">Unique stage name.</param>
    /// <param name="input1">Argument 1 symbol.</param>
    /// <param name="input2">Argument 2 symbol.</param>
    /// <param name="input3">Argument 3 symbol.</param>
    /// <param name="input4">Argument 4 symbol.</param>
    /// <param name="input5">Argument 5 symbol.</param>
    /// <param name="input6">Argument 6 symbol.</param>
    /// <param name="operation">Typed operation.</param>
    /// <param name="condition">Optional local branch condition.</param>
    /// <returns>The result symbol.</returns>
    public CpuTemplateValue<TResult> Stage<T1, T2, T3, T4, T5, T6, TResult>(string name, CpuTemplateValue<T1> input1, CpuTemplateValue<T2> input2, CpuTemplateValue<T3> input3, CpuTemplateValue<T4> input4, CpuTemplateValue<T5> input5, CpuTemplateValue<T6> input6, Func<T1, T2, T3, T4, T5, T6, TResult> operation, CpuCondition condition = default)
        => new(_graph.Owner, _graph.Arity6(name, Verify(input1, condition), Verify(input2), Verify(input3), Verify(input4), Verify(input5), Verify(input6), operation, condition));

    /// <summary>Adds one strongly typed 6-input asynchronous operation without evaluating it.</summary>
    /// <typeparam name="T1">Argument 1 type.</typeparam>
    /// <typeparam name="T2">Argument 2 type.</typeparam>
    /// <typeparam name="T3">Argument 3 type.</typeparam>
    /// <typeparam name="T4">Argument 4 type.</typeparam>
    /// <typeparam name="T5">Argument 5 type.</typeparam>
    /// <typeparam name="T6">Argument 6 type.</typeparam>
    /// <typeparam name="TResult">Result type.</typeparam>
    /// <param name="name">Unique stage name.</param>
    /// <param name="input1">Argument 1 symbol.</param>
    /// <param name="input2">Argument 2 symbol.</param>
    /// <param name="input3">Argument 3 symbol.</param>
    /// <param name="input4">Argument 4 symbol.</param>
    /// <param name="input5">Argument 5 symbol.</param>
    /// <param name="input6">Argument 6 symbol.</param>
    /// <param name="operation">Typed operation, with cancellation token last.</param>
    /// <param name="condition">Optional local branch condition.</param>
    /// <returns>The result symbol.</returns>
    public CpuTemplateValue<TResult> StageAsync<T1, T2, T3, T4, T5, T6, TResult>(string name, CpuTemplateValue<T1> input1, CpuTemplateValue<T2> input2, CpuTemplateValue<T3> input3, CpuTemplateValue<T4> input4, CpuTemplateValue<T5> input5, CpuTemplateValue<T6> input6, Func<T1, T2, T3, T4, T5, T6, CancellationToken, ValueTask<TResult>> operation, CpuCondition condition = default)
        => new(_graph.Owner, _graph.AsyncArity6(name, Verify(input1, condition), Verify(input2), Verify(input3), Verify(input4), Verify(input5), Verify(input6), operation, condition));

    /// <summary>Adds one strongly typed 7-input synchronous operation without evaluating it.</summary>
    /// <typeparam name="T1">Argument 1 type.</typeparam>
    /// <typeparam name="T2">Argument 2 type.</typeparam>
    /// <typeparam name="T3">Argument 3 type.</typeparam>
    /// <typeparam name="T4">Argument 4 type.</typeparam>
    /// <typeparam name="T5">Argument 5 type.</typeparam>
    /// <typeparam name="T6">Argument 6 type.</typeparam>
    /// <typeparam name="T7">Argument 7 type.</typeparam>
    /// <typeparam name="TResult">Result type.</typeparam>
    /// <param name="name">Unique stage name.</param>
    /// <param name="input1">Argument 1 symbol.</param>
    /// <param name="input2">Argument 2 symbol.</param>
    /// <param name="input3">Argument 3 symbol.</param>
    /// <param name="input4">Argument 4 symbol.</param>
    /// <param name="input5">Argument 5 symbol.</param>
    /// <param name="input6">Argument 6 symbol.</param>
    /// <param name="input7">Argument 7 symbol.</param>
    /// <param name="operation">Typed operation.</param>
    /// <param name="condition">Optional local branch condition.</param>
    /// <returns>The result symbol.</returns>
    public CpuTemplateValue<TResult> Stage<T1, T2, T3, T4, T5, T6, T7, TResult>(string name, CpuTemplateValue<T1> input1, CpuTemplateValue<T2> input2, CpuTemplateValue<T3> input3, CpuTemplateValue<T4> input4, CpuTemplateValue<T5> input5, CpuTemplateValue<T6> input6, CpuTemplateValue<T7> input7, Func<T1, T2, T3, T4, T5, T6, T7, TResult> operation, CpuCondition condition = default)
        => new(_graph.Owner, _graph.Arity7(name, Verify(input1, condition), Verify(input2), Verify(input3), Verify(input4), Verify(input5), Verify(input6), Verify(input7), operation, condition));

    /// <summary>Adds one strongly typed 7-input asynchronous operation without evaluating it.</summary>
    /// <typeparam name="T1">Argument 1 type.</typeparam>
    /// <typeparam name="T2">Argument 2 type.</typeparam>
    /// <typeparam name="T3">Argument 3 type.</typeparam>
    /// <typeparam name="T4">Argument 4 type.</typeparam>
    /// <typeparam name="T5">Argument 5 type.</typeparam>
    /// <typeparam name="T6">Argument 6 type.</typeparam>
    /// <typeparam name="T7">Argument 7 type.</typeparam>
    /// <typeparam name="TResult">Result type.</typeparam>
    /// <param name="name">Unique stage name.</param>
    /// <param name="input1">Argument 1 symbol.</param>
    /// <param name="input2">Argument 2 symbol.</param>
    /// <param name="input3">Argument 3 symbol.</param>
    /// <param name="input4">Argument 4 symbol.</param>
    /// <param name="input5">Argument 5 symbol.</param>
    /// <param name="input6">Argument 6 symbol.</param>
    /// <param name="input7">Argument 7 symbol.</param>
    /// <param name="operation">Typed operation, with cancellation token last.</param>
    /// <param name="condition">Optional local branch condition.</param>
    /// <returns>The result symbol.</returns>
    public CpuTemplateValue<TResult> StageAsync<T1, T2, T3, T4, T5, T6, T7, TResult>(string name, CpuTemplateValue<T1> input1, CpuTemplateValue<T2> input2, CpuTemplateValue<T3> input3, CpuTemplateValue<T4> input4, CpuTemplateValue<T5> input5, CpuTemplateValue<T6> input6, CpuTemplateValue<T7> input7, Func<T1, T2, T3, T4, T5, T6, T7, CancellationToken, ValueTask<TResult>> operation, CpuCondition condition = default)
        => new(_graph.Owner, _graph.AsyncArity7(name, Verify(input1, condition), Verify(input2), Verify(input3), Verify(input4), Verify(input5), Verify(input6), Verify(input7), operation, condition));

    /// <summary>Adds one strongly typed 8-input synchronous operation without evaluating it.</summary>
    /// <typeparam name="T1">Argument 1 type.</typeparam>
    /// <typeparam name="T2">Argument 2 type.</typeparam>
    /// <typeparam name="T3">Argument 3 type.</typeparam>
    /// <typeparam name="T4">Argument 4 type.</typeparam>
    /// <typeparam name="T5">Argument 5 type.</typeparam>
    /// <typeparam name="T6">Argument 6 type.</typeparam>
    /// <typeparam name="T7">Argument 7 type.</typeparam>
    /// <typeparam name="T8">Argument 8 type.</typeparam>
    /// <typeparam name="TResult">Result type.</typeparam>
    /// <param name="name">Unique stage name.</param>
    /// <param name="input1">Argument 1 symbol.</param>
    /// <param name="input2">Argument 2 symbol.</param>
    /// <param name="input3">Argument 3 symbol.</param>
    /// <param name="input4">Argument 4 symbol.</param>
    /// <param name="input5">Argument 5 symbol.</param>
    /// <param name="input6">Argument 6 symbol.</param>
    /// <param name="input7">Argument 7 symbol.</param>
    /// <param name="input8">Argument 8 symbol.</param>
    /// <param name="operation">Typed operation.</param>
    /// <param name="condition">Optional local branch condition.</param>
    /// <returns>The result symbol.</returns>
    public CpuTemplateValue<TResult> Stage<T1, T2, T3, T4, T5, T6, T7, T8, TResult>(string name, CpuTemplateValue<T1> input1, CpuTemplateValue<T2> input2, CpuTemplateValue<T3> input3, CpuTemplateValue<T4> input4, CpuTemplateValue<T5> input5, CpuTemplateValue<T6> input6, CpuTemplateValue<T7> input7, CpuTemplateValue<T8> input8, Func<T1, T2, T3, T4, T5, T6, T7, T8, TResult> operation, CpuCondition condition = default)
        => new(_graph.Owner, _graph.Arity8(name, Verify(input1, condition), Verify(input2), Verify(input3), Verify(input4), Verify(input5), Verify(input6), Verify(input7), Verify(input8), operation, condition));

    /// <summary>Adds one strongly typed 8-input asynchronous operation without evaluating it.</summary>
    /// <typeparam name="T1">Argument 1 type.</typeparam>
    /// <typeparam name="T2">Argument 2 type.</typeparam>
    /// <typeparam name="T3">Argument 3 type.</typeparam>
    /// <typeparam name="T4">Argument 4 type.</typeparam>
    /// <typeparam name="T5">Argument 5 type.</typeparam>
    /// <typeparam name="T6">Argument 6 type.</typeparam>
    /// <typeparam name="T7">Argument 7 type.</typeparam>
    /// <typeparam name="T8">Argument 8 type.</typeparam>
    /// <typeparam name="TResult">Result type.</typeparam>
    /// <param name="name">Unique stage name.</param>
    /// <param name="input1">Argument 1 symbol.</param>
    /// <param name="input2">Argument 2 symbol.</param>
    /// <param name="input3">Argument 3 symbol.</param>
    /// <param name="input4">Argument 4 symbol.</param>
    /// <param name="input5">Argument 5 symbol.</param>
    /// <param name="input6">Argument 6 symbol.</param>
    /// <param name="input7">Argument 7 symbol.</param>
    /// <param name="input8">Argument 8 symbol.</param>
    /// <param name="operation">Typed operation, with cancellation token last.</param>
    /// <param name="condition">Optional local branch condition.</param>
    /// <returns>The result symbol.</returns>
    public CpuTemplateValue<TResult> StageAsync<T1, T2, T3, T4, T5, T6, T7, T8, TResult>(string name, CpuTemplateValue<T1> input1, CpuTemplateValue<T2> input2, CpuTemplateValue<T3> input3, CpuTemplateValue<T4> input4, CpuTemplateValue<T5> input5, CpuTemplateValue<T6> input6, CpuTemplateValue<T7> input7, CpuTemplateValue<T8> input8, Func<T1, T2, T3, T4, T5, T6, T7, T8, CancellationToken, ValueTask<TResult>> operation, CpuCondition condition = default)
        => new(_graph.Owner, _graph.AsyncArity8(name, Verify(input1, condition), Verify(input2), Verify(input3), Verify(input4), Verify(input5), Verify(input6), Verify(input7), Verify(input8), operation, condition));

    /// <summary>Adds one strongly typed 9-input synchronous operation without evaluating it.</summary>
    /// <typeparam name="T1">Argument 1 type.</typeparam>
    /// <typeparam name="T2">Argument 2 type.</typeparam>
    /// <typeparam name="T3">Argument 3 type.</typeparam>
    /// <typeparam name="T4">Argument 4 type.</typeparam>
    /// <typeparam name="T5">Argument 5 type.</typeparam>
    /// <typeparam name="T6">Argument 6 type.</typeparam>
    /// <typeparam name="T7">Argument 7 type.</typeparam>
    /// <typeparam name="T8">Argument 8 type.</typeparam>
    /// <typeparam name="T9">Argument 9 type.</typeparam>
    /// <typeparam name="TResult">Result type.</typeparam>
    /// <param name="name">Unique stage name.</param>
    /// <param name="input1">Argument 1 symbol.</param>
    /// <param name="input2">Argument 2 symbol.</param>
    /// <param name="input3">Argument 3 symbol.</param>
    /// <param name="input4">Argument 4 symbol.</param>
    /// <param name="input5">Argument 5 symbol.</param>
    /// <param name="input6">Argument 6 symbol.</param>
    /// <param name="input7">Argument 7 symbol.</param>
    /// <param name="input8">Argument 8 symbol.</param>
    /// <param name="input9">Argument 9 symbol.</param>
    /// <param name="operation">Typed operation.</param>
    /// <param name="condition">Optional local branch condition.</param>
    /// <returns>The result symbol.</returns>
    public CpuTemplateValue<TResult> Stage<T1, T2, T3, T4, T5, T6, T7, T8, T9, TResult>(string name, CpuTemplateValue<T1> input1, CpuTemplateValue<T2> input2, CpuTemplateValue<T3> input3, CpuTemplateValue<T4> input4, CpuTemplateValue<T5> input5, CpuTemplateValue<T6> input6, CpuTemplateValue<T7> input7, CpuTemplateValue<T8> input8, CpuTemplateValue<T9> input9, Func<T1, T2, T3, T4, T5, T6, T7, T8, T9, TResult> operation, CpuCondition condition = default)
        => new(_graph.Owner, _graph.Arity9(name, Verify(input1, condition), Verify(input2), Verify(input3), Verify(input4), Verify(input5), Verify(input6), Verify(input7), Verify(input8), Verify(input9), operation, condition));

    /// <summary>Adds one strongly typed 9-input asynchronous operation without evaluating it.</summary>
    /// <typeparam name="T1">Argument 1 type.</typeparam>
    /// <typeparam name="T2">Argument 2 type.</typeparam>
    /// <typeparam name="T3">Argument 3 type.</typeparam>
    /// <typeparam name="T4">Argument 4 type.</typeparam>
    /// <typeparam name="T5">Argument 5 type.</typeparam>
    /// <typeparam name="T6">Argument 6 type.</typeparam>
    /// <typeparam name="T7">Argument 7 type.</typeparam>
    /// <typeparam name="T8">Argument 8 type.</typeparam>
    /// <typeparam name="T9">Argument 9 type.</typeparam>
    /// <typeparam name="TResult">Result type.</typeparam>
    /// <param name="name">Unique stage name.</param>
    /// <param name="input1">Argument 1 symbol.</param>
    /// <param name="input2">Argument 2 symbol.</param>
    /// <param name="input3">Argument 3 symbol.</param>
    /// <param name="input4">Argument 4 symbol.</param>
    /// <param name="input5">Argument 5 symbol.</param>
    /// <param name="input6">Argument 6 symbol.</param>
    /// <param name="input7">Argument 7 symbol.</param>
    /// <param name="input8">Argument 8 symbol.</param>
    /// <param name="input9">Argument 9 symbol.</param>
    /// <param name="operation">Typed operation, with cancellation token last.</param>
    /// <param name="condition">Optional local branch condition.</param>
    /// <returns>The result symbol.</returns>
    public CpuTemplateValue<TResult> StageAsync<T1, T2, T3, T4, T5, T6, T7, T8, T9, TResult>(string name, CpuTemplateValue<T1> input1, CpuTemplateValue<T2> input2, CpuTemplateValue<T3> input3, CpuTemplateValue<T4> input4, CpuTemplateValue<T5> input5, CpuTemplateValue<T6> input6, CpuTemplateValue<T7> input7, CpuTemplateValue<T8> input8, CpuTemplateValue<T9> input9, Func<T1, T2, T3, T4, T5, T6, T7, T8, T9, CancellationToken, ValueTask<TResult>> operation, CpuCondition condition = default)
        => new(_graph.Owner, _graph.AsyncArity9(name, Verify(input1, condition), Verify(input2), Verify(input3), Verify(input4), Verify(input5), Verify(input6), Verify(input7), Verify(input8), Verify(input9), operation, condition));

    /// <summary>Adds one strongly typed 10-input synchronous operation without evaluating it.</summary>
    /// <typeparam name="T1">Argument 1 type.</typeparam>
    /// <typeparam name="T2">Argument 2 type.</typeparam>
    /// <typeparam name="T3">Argument 3 type.</typeparam>
    /// <typeparam name="T4">Argument 4 type.</typeparam>
    /// <typeparam name="T5">Argument 5 type.</typeparam>
    /// <typeparam name="T6">Argument 6 type.</typeparam>
    /// <typeparam name="T7">Argument 7 type.</typeparam>
    /// <typeparam name="T8">Argument 8 type.</typeparam>
    /// <typeparam name="T9">Argument 9 type.</typeparam>
    /// <typeparam name="T10">Argument 10 type.</typeparam>
    /// <typeparam name="TResult">Result type.</typeparam>
    /// <param name="name">Unique stage name.</param>
    /// <param name="input1">Argument 1 symbol.</param>
    /// <param name="input2">Argument 2 symbol.</param>
    /// <param name="input3">Argument 3 symbol.</param>
    /// <param name="input4">Argument 4 symbol.</param>
    /// <param name="input5">Argument 5 symbol.</param>
    /// <param name="input6">Argument 6 symbol.</param>
    /// <param name="input7">Argument 7 symbol.</param>
    /// <param name="input8">Argument 8 symbol.</param>
    /// <param name="input9">Argument 9 symbol.</param>
    /// <param name="input10">Argument 10 symbol.</param>
    /// <param name="operation">Typed operation.</param>
    /// <param name="condition">Optional local branch condition.</param>
    /// <returns>The result symbol.</returns>
    public CpuTemplateValue<TResult> Stage<T1, T2, T3, T4, T5, T6, T7, T8, T9, T10, TResult>(string name, CpuTemplateValue<T1> input1, CpuTemplateValue<T2> input2, CpuTemplateValue<T3> input3, CpuTemplateValue<T4> input4, CpuTemplateValue<T5> input5, CpuTemplateValue<T6> input6, CpuTemplateValue<T7> input7, CpuTemplateValue<T8> input8, CpuTemplateValue<T9> input9, CpuTemplateValue<T10> input10, Func<T1, T2, T3, T4, T5, T6, T7, T8, T9, T10, TResult> operation, CpuCondition condition = default)
        => new(_graph.Owner, _graph.Arity10(name, Verify(input1, condition), Verify(input2), Verify(input3), Verify(input4), Verify(input5), Verify(input6), Verify(input7), Verify(input8), Verify(input9), Verify(input10), operation, condition));

    /// <summary>Adds one strongly typed 10-input asynchronous operation without evaluating it.</summary>
    /// <typeparam name="T1">Argument 1 type.</typeparam>
    /// <typeparam name="T2">Argument 2 type.</typeparam>
    /// <typeparam name="T3">Argument 3 type.</typeparam>
    /// <typeparam name="T4">Argument 4 type.</typeparam>
    /// <typeparam name="T5">Argument 5 type.</typeparam>
    /// <typeparam name="T6">Argument 6 type.</typeparam>
    /// <typeparam name="T7">Argument 7 type.</typeparam>
    /// <typeparam name="T8">Argument 8 type.</typeparam>
    /// <typeparam name="T9">Argument 9 type.</typeparam>
    /// <typeparam name="T10">Argument 10 type.</typeparam>
    /// <typeparam name="TResult">Result type.</typeparam>
    /// <param name="name">Unique stage name.</param>
    /// <param name="input1">Argument 1 symbol.</param>
    /// <param name="input2">Argument 2 symbol.</param>
    /// <param name="input3">Argument 3 symbol.</param>
    /// <param name="input4">Argument 4 symbol.</param>
    /// <param name="input5">Argument 5 symbol.</param>
    /// <param name="input6">Argument 6 symbol.</param>
    /// <param name="input7">Argument 7 symbol.</param>
    /// <param name="input8">Argument 8 symbol.</param>
    /// <param name="input9">Argument 9 symbol.</param>
    /// <param name="input10">Argument 10 symbol.</param>
    /// <param name="operation">Typed operation, with cancellation token last.</param>
    /// <param name="condition">Optional local branch condition.</param>
    /// <returns>The result symbol.</returns>
    public CpuTemplateValue<TResult> StageAsync<T1, T2, T3, T4, T5, T6, T7, T8, T9, T10, TResult>(string name, CpuTemplateValue<T1> input1, CpuTemplateValue<T2> input2, CpuTemplateValue<T3> input3, CpuTemplateValue<T4> input4, CpuTemplateValue<T5> input5, CpuTemplateValue<T6> input6, CpuTemplateValue<T7> input7, CpuTemplateValue<T8> input8, CpuTemplateValue<T9> input9, CpuTemplateValue<T10> input10, Func<T1, T2, T3, T4, T5, T6, T7, T8, T9, T10, CancellationToken, ValueTask<TResult>> operation, CpuCondition condition = default)
        => new(_graph.Owner, _graph.AsyncArity10(name, Verify(input1, condition), Verify(input2), Verify(input3), Verify(input4), Verify(input5), Verify(input6), Verify(input7), Verify(input8), Verify(input9), Verify(input10), operation, condition));
}
