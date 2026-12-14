using Lumyte.Execution;
using Lumyte.Pipelines;
using Lumyte.Pipelines.Execution;

internal static partial class CpuPipelineDemo
{
    private static async Task RunSessionsModeAsync(CpuExecutionMode mode)
    {
        var layoutBuilder = new PipelineStateLayoutBuilder();
        PipelineStateSlot<int> total = layoutBuilder.State("total", 0);
        PipelineStateLayout layout = layoutBuilder.Build();
        await using var session = new PipelineSession(layout, new());
        await using var other = new PipelineSession(layout, new());
        using var source = new CpuPipelineTemplateBuilder<PipelineStateInput<int>>("session-definition");
        CpuTemplateValue<int> output = source.Stage("accumulate", source.Input, input =>
        {
            int next = checked(input.State.Read(total) + input.Input);
            input.State.Write(total, next);
            return next;
        });
        using CpuPipelineTemplate<PipelineStateInput<int>, int> template = source.Build(output);
        var module = new CpuPipelineModule("sample-session");
        using CpuTemplateBinding<PipelineStateInput<int>, int> binding = module.RegisterTemplate("accumulate", template);
        var runtime = new ExecutionRuntime([module]);
        runtime.PrepareOnCurrentHost(OwnerPlacement.Host, mode, 1, new ExecutionOptions());
        try
        {
            ValueTask starting = runtime.StartAsync();
            PumpUntil(runtime, () => starting.IsCompleted);
            await starting;
            ValueTask<int> first = session.ExecuteAsync(binding, 2);
            PumpUntil(runtime, () => first.IsCompleted);
            Check(await first == 2, "A new session starts from the declared initial state.");
            ValueTask<int> second = session.ExecuteAsync(binding, 3);
            PumpUntil(runtime, () => second.IsCompleted);
            Check(await second == 5, "Session state carries over between one-shot instances.");
            ValueTask<int> separate = other.ExecuteAsync(binding, 7);
            PumpUntil(runtime, () => separate.IsCompleted);
            Check(await separate == 7, "Separate sessions do not share mutable state.");
            await session.ResetAsync();
            ValueTask<int> reset = session.ExecuteAsync(binding, 1);
            PumpUntil(runtime, () => reset.IsCompleted);
            Check(await reset == 1, "Reset restores the declared initial state.");
            Console.WriteLine($"CPU sessions: {mode}; carryover, isolation and reset passed.");
        }
        finally
        {
            ValueTask stopping = runtime.StopAsync();
            PumpUntil(runtime, () => stopping.IsCompleted);
            await stopping;
        }
    }
}
