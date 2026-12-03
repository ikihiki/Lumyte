namespace Lumyte.Pipelines.Execution;

internal sealed partial class CpuGraph
{
    internal int Arity3<T1, T2, T3, TResult>(string name, int input1, int input2, int input3, Func<T1, T2, T3, TResult> operation, CpuCondition condition)
    {
        ArgumentNullException.ThrowIfNull(operation);
        int output = _factories.Count;
        return Add(name, [input1, input2, input3], condition, new CpuNodeFactory((slots, map) => new CpuNode3<T1, T2, T3, TResult>(slots.Get<T1>(map[input1]), slots.Get<T2>(map[input2]), slots.Get<T3>(map[input3]), slots.Get<TResult>(map[output]), operation)));
    }

    internal int AsyncArity3<T1, T2, T3, TResult>(string name, int input1, int input2, int input3, Func<T1, T2, T3, CancellationToken, ValueTask<TResult>> operation, CpuCondition condition)
    {
        ArgumentNullException.ThrowIfNull(operation);
        int output = _factories.Count;
        return Add(name, [input1, input2, input3], condition, new CpuNodeFactory((slots, map) => new CpuAsyncNode3<T1, T2, T3, TResult>(slots.Get<T1>(map[input1]), slots.Get<T2>(map[input2]), slots.Get<T3>(map[input3]), slots.Get<TResult>(map[output]), operation), true));
    }

    internal int Arity4<T1, T2, T3, T4, TResult>(string name, int input1, int input2, int input3, int input4, Func<T1, T2, T3, T4, TResult> operation, CpuCondition condition)
    {
        ArgumentNullException.ThrowIfNull(operation);
        int output = _factories.Count;
        return Add(name, [input1, input2, input3, input4], condition, new CpuNodeFactory((slots, map) => new CpuNode4<T1, T2, T3, T4, TResult>(slots.Get<T1>(map[input1]), slots.Get<T2>(map[input2]), slots.Get<T3>(map[input3]), slots.Get<T4>(map[input4]), slots.Get<TResult>(map[output]), operation)));
    }

    internal int AsyncArity4<T1, T2, T3, T4, TResult>(string name, int input1, int input2, int input3, int input4, Func<T1, T2, T3, T4, CancellationToken, ValueTask<TResult>> operation, CpuCondition condition)
    {
        ArgumentNullException.ThrowIfNull(operation);
        int output = _factories.Count;
        return Add(name, [input1, input2, input3, input4], condition, new CpuNodeFactory((slots, map) => new CpuAsyncNode4<T1, T2, T3, T4, TResult>(slots.Get<T1>(map[input1]), slots.Get<T2>(map[input2]), slots.Get<T3>(map[input3]), slots.Get<T4>(map[input4]), slots.Get<TResult>(map[output]), operation), true));
    }

    internal int Arity5<T1, T2, T3, T4, T5, TResult>(string name, int input1, int input2, int input3, int input4, int input5, Func<T1, T2, T3, T4, T5, TResult> operation, CpuCondition condition)
    {
        ArgumentNullException.ThrowIfNull(operation);
        int output = _factories.Count;
        return Add(name, [input1, input2, input3, input4, input5], condition, new CpuNodeFactory((slots, map) => new CpuNode5<T1, T2, T3, T4, T5, TResult>(slots.Get<T1>(map[input1]), slots.Get<T2>(map[input2]), slots.Get<T3>(map[input3]), slots.Get<T4>(map[input4]), slots.Get<T5>(map[input5]), slots.Get<TResult>(map[output]), operation)));
    }

    internal int AsyncArity5<T1, T2, T3, T4, T5, TResult>(string name, int input1, int input2, int input3, int input4, int input5, Func<T1, T2, T3, T4, T5, CancellationToken, ValueTask<TResult>> operation, CpuCondition condition)
    {
        ArgumentNullException.ThrowIfNull(operation);
        int output = _factories.Count;
        return Add(name, [input1, input2, input3, input4, input5], condition, new CpuNodeFactory((slots, map) => new CpuAsyncNode5<T1, T2, T3, T4, T5, TResult>(slots.Get<T1>(map[input1]), slots.Get<T2>(map[input2]), slots.Get<T3>(map[input3]), slots.Get<T4>(map[input4]), slots.Get<T5>(map[input5]), slots.Get<TResult>(map[output]), operation), true));
    }

    internal int Arity6<T1, T2, T3, T4, T5, T6, TResult>(string name, int input1, int input2, int input3, int input4, int input5, int input6, Func<T1, T2, T3, T4, T5, T6, TResult> operation, CpuCondition condition)
    {
        ArgumentNullException.ThrowIfNull(operation);
        int output = _factories.Count;
        return Add(name, [input1, input2, input3, input4, input5, input6], condition, new CpuNodeFactory((slots, map) => new CpuNode6<T1, T2, T3, T4, T5, T6, TResult>(slots.Get<T1>(map[input1]), slots.Get<T2>(map[input2]), slots.Get<T3>(map[input3]), slots.Get<T4>(map[input4]), slots.Get<T5>(map[input5]), slots.Get<T6>(map[input6]), slots.Get<TResult>(map[output]), operation)));
    }

    internal int AsyncArity6<T1, T2, T3, T4, T5, T6, TResult>(string name, int input1, int input2, int input3, int input4, int input5, int input6, Func<T1, T2, T3, T4, T5, T6, CancellationToken, ValueTask<TResult>> operation, CpuCondition condition)
    {
        ArgumentNullException.ThrowIfNull(operation);
        int output = _factories.Count;
        return Add(name, [input1, input2, input3, input4, input5, input6], condition, new CpuNodeFactory((slots, map) => new CpuAsyncNode6<T1, T2, T3, T4, T5, T6, TResult>(slots.Get<T1>(map[input1]), slots.Get<T2>(map[input2]), slots.Get<T3>(map[input3]), slots.Get<T4>(map[input4]), slots.Get<T5>(map[input5]), slots.Get<T6>(map[input6]), slots.Get<TResult>(map[output]), operation), true));
    }

    internal int Arity7<T1, T2, T3, T4, T5, T6, T7, TResult>(string name, int input1, int input2, int input3, int input4, int input5, int input6, int input7, Func<T1, T2, T3, T4, T5, T6, T7, TResult> operation, CpuCondition condition)
    {
        ArgumentNullException.ThrowIfNull(operation);
        int output = _factories.Count;
        return Add(name, [input1, input2, input3, input4, input5, input6, input7], condition, new CpuNodeFactory((slots, map) => new CpuNode7<T1, T2, T3, T4, T5, T6, T7, TResult>(slots.Get<T1>(map[input1]), slots.Get<T2>(map[input2]), slots.Get<T3>(map[input3]), slots.Get<T4>(map[input4]), slots.Get<T5>(map[input5]), slots.Get<T6>(map[input6]), slots.Get<T7>(map[input7]), slots.Get<TResult>(map[output]), operation)));
    }

    internal int AsyncArity7<T1, T2, T3, T4, T5, T6, T7, TResult>(string name, int input1, int input2, int input3, int input4, int input5, int input6, int input7, Func<T1, T2, T3, T4, T5, T6, T7, CancellationToken, ValueTask<TResult>> operation, CpuCondition condition)
    {
        ArgumentNullException.ThrowIfNull(operation);
        int output = _factories.Count;
        return Add(name, [input1, input2, input3, input4, input5, input6, input7], condition, new CpuNodeFactory((slots, map) => new CpuAsyncNode7<T1, T2, T3, T4, T5, T6, T7, TResult>(slots.Get<T1>(map[input1]), slots.Get<T2>(map[input2]), slots.Get<T3>(map[input3]), slots.Get<T4>(map[input4]), slots.Get<T5>(map[input5]), slots.Get<T6>(map[input6]), slots.Get<T7>(map[input7]), slots.Get<TResult>(map[output]), operation), true));
    }

    internal int Arity8<T1, T2, T3, T4, T5, T6, T7, T8, TResult>(string name, int input1, int input2, int input3, int input4, int input5, int input6, int input7, int input8, Func<T1, T2, T3, T4, T5, T6, T7, T8, TResult> operation, CpuCondition condition)
    {
        ArgumentNullException.ThrowIfNull(operation);
        int output = _factories.Count;
        return Add(name, [input1, input2, input3, input4, input5, input6, input7, input8], condition, new CpuNodeFactory((slots, map) => new CpuNode8<T1, T2, T3, T4, T5, T6, T7, T8, TResult>(slots.Get<T1>(map[input1]), slots.Get<T2>(map[input2]), slots.Get<T3>(map[input3]), slots.Get<T4>(map[input4]), slots.Get<T5>(map[input5]), slots.Get<T6>(map[input6]), slots.Get<T7>(map[input7]), slots.Get<T8>(map[input8]), slots.Get<TResult>(map[output]), operation)));
    }

    internal int AsyncArity8<T1, T2, T3, T4, T5, T6, T7, T8, TResult>(string name, int input1, int input2, int input3, int input4, int input5, int input6, int input7, int input8, Func<T1, T2, T3, T4, T5, T6, T7, T8, CancellationToken, ValueTask<TResult>> operation, CpuCondition condition)
    {
        ArgumentNullException.ThrowIfNull(operation);
        int output = _factories.Count;
        return Add(name, [input1, input2, input3, input4, input5, input6, input7, input8], condition, new CpuNodeFactory((slots, map) => new CpuAsyncNode8<T1, T2, T3, T4, T5, T6, T7, T8, TResult>(slots.Get<T1>(map[input1]), slots.Get<T2>(map[input2]), slots.Get<T3>(map[input3]), slots.Get<T4>(map[input4]), slots.Get<T5>(map[input5]), slots.Get<T6>(map[input6]), slots.Get<T7>(map[input7]), slots.Get<T8>(map[input8]), slots.Get<TResult>(map[output]), operation), true));
    }

    internal int Arity9<T1, T2, T3, T4, T5, T6, T7, T8, T9, TResult>(string name, int input1, int input2, int input3, int input4, int input5, int input6, int input7, int input8, int input9, Func<T1, T2, T3, T4, T5, T6, T7, T8, T9, TResult> operation, CpuCondition condition)
    {
        ArgumentNullException.ThrowIfNull(operation);
        int output = _factories.Count;
        return Add(name, [input1, input2, input3, input4, input5, input6, input7, input8, input9], condition, new CpuNodeFactory((slots, map) => new CpuNode9<T1, T2, T3, T4, T5, T6, T7, T8, T9, TResult>(slots.Get<T1>(map[input1]), slots.Get<T2>(map[input2]), slots.Get<T3>(map[input3]), slots.Get<T4>(map[input4]), slots.Get<T5>(map[input5]), slots.Get<T6>(map[input6]), slots.Get<T7>(map[input7]), slots.Get<T8>(map[input8]), slots.Get<T9>(map[input9]), slots.Get<TResult>(map[output]), operation)));
    }

    internal int AsyncArity9<T1, T2, T3, T4, T5, T6, T7, T8, T9, TResult>(string name, int input1, int input2, int input3, int input4, int input5, int input6, int input7, int input8, int input9, Func<T1, T2, T3, T4, T5, T6, T7, T8, T9, CancellationToken, ValueTask<TResult>> operation, CpuCondition condition)
    {
        ArgumentNullException.ThrowIfNull(operation);
        int output = _factories.Count;
        return Add(name, [input1, input2, input3, input4, input5, input6, input7, input8, input9], condition, new CpuNodeFactory((slots, map) => new CpuAsyncNode9<T1, T2, T3, T4, T5, T6, T7, T8, T9, TResult>(slots.Get<T1>(map[input1]), slots.Get<T2>(map[input2]), slots.Get<T3>(map[input3]), slots.Get<T4>(map[input4]), slots.Get<T5>(map[input5]), slots.Get<T6>(map[input6]), slots.Get<T7>(map[input7]), slots.Get<T8>(map[input8]), slots.Get<T9>(map[input9]), slots.Get<TResult>(map[output]), operation), true));
    }

    internal int Arity10<T1, T2, T3, T4, T5, T6, T7, T8, T9, T10, TResult>(string name, int input1, int input2, int input3, int input4, int input5, int input6, int input7, int input8, int input9, int input10, Func<T1, T2, T3, T4, T5, T6, T7, T8, T9, T10, TResult> operation, CpuCondition condition)
    {
        ArgumentNullException.ThrowIfNull(operation);
        int output = _factories.Count;
        return Add(name, [input1, input2, input3, input4, input5, input6, input7, input8, input9, input10], condition, new CpuNodeFactory((slots, map) => new CpuNode10<T1, T2, T3, T4, T5, T6, T7, T8, T9, T10, TResult>(slots.Get<T1>(map[input1]), slots.Get<T2>(map[input2]), slots.Get<T3>(map[input3]), slots.Get<T4>(map[input4]), slots.Get<T5>(map[input5]), slots.Get<T6>(map[input6]), slots.Get<T7>(map[input7]), slots.Get<T8>(map[input8]), slots.Get<T9>(map[input9]), slots.Get<T10>(map[input10]), slots.Get<TResult>(map[output]), operation)));
    }

    internal int AsyncArity10<T1, T2, T3, T4, T5, T6, T7, T8, T9, T10, TResult>(string name, int input1, int input2, int input3, int input4, int input5, int input6, int input7, int input8, int input9, int input10, Func<T1, T2, T3, T4, T5, T6, T7, T8, T9, T10, CancellationToken, ValueTask<TResult>> operation, CpuCondition condition)
    {
        ArgumentNullException.ThrowIfNull(operation);
        int output = _factories.Count;
        return Add(name, [input1, input2, input3, input4, input5, input6, input7, input8, input9, input10], condition, new CpuNodeFactory((slots, map) => new CpuAsyncNode10<T1, T2, T3, T4, T5, T6, T7, T8, T9, T10, TResult>(slots.Get<T1>(map[input1]), slots.Get<T2>(map[input2]), slots.Get<T3>(map[input3]), slots.Get<T4>(map[input4]), slots.Get<T5>(map[input5]), slots.Get<T6>(map[input6]), slots.Get<T7>(map[input7]), slots.Get<T8>(map[input8]), slots.Get<T9>(map[input9]), slots.Get<T10>(map[input10]), slots.Get<TResult>(map[output]), operation), true));
    }
}
