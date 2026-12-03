using Lumyte.Execution;
using Lumyte.Pipelines.Execution;

internal static partial class CpuPipelineDemo
{
    private static async Task RunSubPipelinesModeAsync(CpuExecutionMode mode)
    {
        var module = new CpuPipelineModule("sample-subpipelines");
        var release = new TaskCompletionSource<int>(TaskCreationOptions.RunContinuationsAsynchronously);
        int entered = 0;
        int selected = 0;
        int after = 0;
        using CpuPipelineBuilder<int> builder = module.CreateBuilder<int>("whole-child");
        CpuValue<int> childOutput = builder.SubPipeline("prepare", builder.Input, child =>
        {
            CpuValue<int> value = child.Stage("double", child.Input, input =>
            {
                Interlocked.Increment(ref selected);
                return input * 2;
            });
            _ = child.StageAsync<int, int>("unused-async", child.Input, async (input, token) =>
            {
                Interlocked.Increment(ref entered);
                int addition = await release.Task;
                token.ThrowIfCancellationRequested();
                return input + addition;
            });
            return value;
        });
        CpuValue<int> output = builder.Stage("after", childOutput, value =>
        {
            Interlocked.Increment(ref after);
            return value + 1;
        });
        using CompiledCpuPipeline<int, int> program = builder.Build(output);
        Check(entered == 0 && selected == 0 && after == 0, "Subpipeline construction must not run user operations.");
        Check(program.SubPipelines.Count == 1, "A child must retain a structural boundary, not just a name.");
        CpuSubPipelineInfo info = program.SubPipelines[0];
        Check(info.ParentId is null && info.Stages.Contains(info.EntryStage) && info.Stages.Contains(info.ExitStage), "The group must describe its own entry, exit and members.");

        using var definition = new CpuPipelineTemplateBuilder<int>("nested-group-definition");
        CpuTemplateValue<int> templateOutput = definition.SubPipeline("outer", definition.Input, child =>
        {
            CpuValue<int> inner = child.SubPipeline("inner", child.Input, nested =>
                nested.Stage("increment", nested.Input, static value => value + 1));
            return child.Stage("double", inner, static value => value * 2);
        });
        using CpuPipelineTemplate<int, int> template = definition.Build(templateOutput);
        Check(template.SubPipelines.Count == 2 && template.SubPipelines.Count(group => group.ParentId is not null) == 1, "Nested groups must preserve structural parent identities.");
        using CpuTemplateBinding<int, int> binding = module.RegisterTemplate("nested-groups", template, new() { MaxInstances = 2 });
        template.Dispose();

        var runtime = new ExecutionRuntime([module]);
        runtime.PrepareOnCurrentHost(OwnerPlacement.Host, mode, 1, new ExecutionOptions());
        try
        {
            ValueTask starting = runtime.StartAsync();
            PumpUntil(runtime, () => starting.IsCompleted);
            await starting;

            ValueTask<int> result = program.ExecuteAsync(3);
            PumpUntil(runtime, () => Volatile.Read(ref entered) == 1 && Volatile.Read(ref selected) == 1);
            Check(!result.IsCompleted && Volatile.Read(ref after) == 0, "An early selected output must not release the parent while an unused child is suspended.");
            release.SetResult(10);
            PumpUntil(runtime, () => result.IsCompleted);
            Check(await result == 7 && after == 1, "The parent must resume once after all child members terminate.");

            using CompiledCpuPipeline<int, int> first = binding.CreateInstance();
            using CompiledCpuPipeline<int, int> second = binding.CreateInstance();
            Check(first.SubPipelines.Count == 2 && second.SubPipelines.Count == 2, "Registered instances must retain nested group metadata.");
            ValueTask<int> a = first.ExecuteAsync(3);
            ValueTask<int> b = second.ExecuteAsync(7);
            PumpUntil(runtime, () => a.IsCompleted && b.IsCompleted);
            Check(await a == 8 && await b == 16, "Registered subpipelines must have independent typed slots and completion state.");
            Console.WriteLine($"CPU subpipelines: {mode}, one worker; whole-child completion, nested boundaries and retained template instances passed (managed; no GPU).");
        }
        finally
        {
            release.TrySetResult(0);
            ValueTask stopping = runtime.StopAsync();
            PumpUntil(runtime, () => stopping.IsCompleted);
            await stopping;
        }
    }
}
