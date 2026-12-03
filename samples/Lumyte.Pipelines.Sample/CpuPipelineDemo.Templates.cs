using Lumyte.Execution;
using Lumyte.Pipelines.Execution;

internal static partial class CpuPipelineDemo
{
    private static async Task RunTemplatesModeAsync(CpuExecutionMode mode)
    {
        int producerCalls = 0;
        using var source = new CpuPipelineTemplateBuilder<int>("increment-definition");
        CpuTemplateValue<int> next = source.Stage("increment", source.Input, value =>
        {
            Interlocked.Increment(ref producerCalls);
            return value + 1;
        });
        using CpuPipelineTemplate<int, int> increment = source.Build(next);
        using var nestedSource = new CpuPipelineTemplateBuilder<int>("nested-definition");
        CpuTemplateValue<int> nestedInput = nestedSource.Invoke("increment", increment, nestedSource.Input);
        using CpuPipelineTemplate<int, int> nested = nestedSource.Build(nestedSource.Stage("double", nestedInput, static value => value * 2));

        var module = new CpuPipelineModule("sample-templates");
        using CpuPipelineBuilder<int> composedSource = module.CreateBuilder<int>("two-calls-and-sharing");
        CpuValue<int> left = composedSource.Invoke("left", increment, composedSource.Input);
        CpuValue<int> right = composedSource.Invoke("right", increment, composedSource.Input);
        CpuValue<int> shared = composedSource.Stage("share-left", left, left, static (a, b) => a + b);
        using CompiledCpuPipeline<int, int> composed = composedSource.Build(composedSource.Stage("sum", shared, right, static (a, b) => a + b));
        using CpuTemplateBinding<int, int> binding = module.RegisterTemplate("numbers", nested, new() { MaxInstances = 2 });

        int outerCalls = 0;
        using CpuPipelineBuilder<bool> conditionalSource = module.CreateBuilder<bool>("conditional-call");
        CpuBranch condition = conditionalSource.Branch("choose", conditionalSource.Input);
        CpuValue<int> outer = conditionalSource.Stage("outer", conditionalSource.Input, _ =>
        {
            Interlocked.Increment(ref outerCalls);
            return 3;
        });
        CpuValue<int> selected = conditionalSource.Invoke("conditional-template", nested, outer, condition.True);
        CpuValue<int> fallback = conditionalSource.Stage("fallback", conditionalSource.Input, static _ => 99, condition.False);
        using CompiledCpuPipeline<bool, int> conditional = conditionalSource.Build(conditionalSource.Merge("result", selected, fallback));

        var entered = new TaskCompletionSource(TaskCreationOptions.RunContinuationsAsynchronously);
        var release = new TaskCompletionSource<int>(TaskCreationOptions.RunContinuationsAsynchronously);
        int yesCalls = 0;
        int noCalls = 0;
        using var choices = new CpuPipelineTemplateBuilder<TemplateRequest>("async-choice-definition");
        CpuBranch choice = choices.Branch("choose", choices.Stage("decision", choices.Input, static input => input.Selected));
        CpuTemplateValue<int> yes = choices.StageAsync(
            "yes",
            choices.Input,
            async (input, token) =>
        {
            Interlocked.Increment(ref yesCalls);
            entered.SetResult();
            int addition = await release.Task;
            token.ThrowIfCancellationRequested();
            return input.Value + addition;
        },
            choice.True);
        CpuTemplateValue<int> no = choices.Stage(
            "no",
            choices.Input,
            input =>
        {
            Interlocked.Increment(ref noCalls);
            return input.Value - 1;
        },
            choice.False);
        using CpuPipelineTemplate<TemplateRequest, int> choiceTemplate = choices.Build(choices.Merge("merge", yes, no));
        using CpuTemplateBinding<TemplateRequest, int> choiceBinding = module.RegisterTemplate("choices", choiceTemplate, new() { MaxInstances = 2 });

        // Already imported programs and registrations retain immutable definitions.
        increment.Dispose();
        nested.Dispose();
        choiceTemplate.Dispose();
        var runtime = new ExecutionRuntime([module]);
        runtime.PrepareOnCurrentHost(OwnerPlacement.Host, mode, 1, new ExecutionOptions());
        try
        {
            ValueTask starting = runtime.StartAsync();
            PumpUntil(runtime, () => starting.IsCompleted);
            await starting;
            ValueTask<int> composedResult = composed.ExecuteAsync(3);
            PumpUntil(runtime, () => composedResult.IsCompleted);
            Check(await composedResult == 12 && producerCalls == 2, "Two template calls are independent while reusing a returned value shares its producer.");
            ValueTask<int> conditionalResult = conditional.ExecuteAsync(false);
            PumpUntil(runtime, () => conditionalResult.IsCompleted);
            Check(await conditionalResult == 99 && outerCalls == 1 && producerCalls == 2, "A skipped template must not gate its outer producer or run internal work.");

            using (CompiledCpuPipeline<int, int> first = binding.CreateInstance())
            using (CompiledCpuPipeline<int, int> second = binding.CreateInstance())
            {
                CheckTemplateCapacity(binding);
                ValueTask<int> firstResult = first.ExecuteAsync(2);
                ValueTask<int> secondResult = second.ExecuteAsync(8);
                PumpUntil(runtime, () => firstResult.IsCompleted && secondResult.IsCompleted);
                Check(await firstResult == 6 && await secondResult == 18, "Parallel template instances must not mix typed slots or inputs.");
                CheckTemplateCapacity(binding);
            }

            using (CompiledCpuPipeline<int, int> nextInstance = binding.CreateInstance())
            {
                binding.Dispose();
                ValueTask<int> nextResult = nextInstance.ExecuteAsync(10);
                PumpUntil(runtime, () => nextResult.IsCompleted);
                Check(await nextResult == 22, "Successful disposal returns capacity; closing the binding preserves an already created instance.");
                bool closed = false;
                try
                {
                    using CompiledCpuPipeline<int, int> unused = binding.CreateInstance();
                }
                catch (ObjectDisposedException)
                {
                    closed = true;
                }

                Check(closed, "A closed binding must reject new instances.");
            }

            using CompiledCpuPipeline<TemplateRequest, int> delayed = choiceBinding.CreateInstance();
            using CompiledCpuPipeline<TemplateRequest, int> immediate = choiceBinding.CreateInstance();
            ValueTask<int> delayedResult = delayed.ExecuteAsync(new(5, true));
            ValueTask<int> immediateResult = immediate.ExecuteAsync(new(10, false));
            PumpUntil(runtime, () => entered.Task.IsCompleted && immediateResult.IsCompleted);
            Check(!delayedResult.IsCompleted && await immediateResult == 9 && yesCalls == 1 && noCalls == 1, "A suspended instance must not block or select branches for another instance.");
            release.SetResult(3);
            PumpUntil(runtime, () => delayedResult.IsCompleted);
            Check(await delayedResult == 8 && producerCalls == 5, "Actual asynchronous completion and fresh per-input template instantiation must be retained.");
            Console.WriteLine($"CPU templates: {mode}, one worker; nested invocation, conditional activation, isolated instances, capacity and retained definitions passed (managed; no GPU).");
        }
        finally
        {
            ValueTask stopping = runtime.StopAsync();
            PumpUntil(runtime, () => stopping.IsCompleted);
            await stopping;
        }
    }

    private static void CheckTemplateCapacity(CpuTemplateBinding<int, int> binding)
    {
        bool exhausted = false;
        try
        {
            using CompiledCpuPipeline<int, int> unexpected = binding.CreateInstance();
        }
        catch (InvalidOperationException)
        {
            exhausted = true;
        }

        Check(exhausted, "Created and observed-but-undisposed instances must retain their capacity.");
    }

    private sealed record TemplateRequest(int Value, bool Selected);
}
