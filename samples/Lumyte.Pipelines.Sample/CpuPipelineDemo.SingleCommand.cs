using Lumyte.Execution;
using Lumyte.Pipelines.Execution;

internal static partial class CpuPipelineDemo
{
    private static async Task RunSingleCommandModeAsync(CpuExecutionMode mode)
    {
        var module = new CpuPipelineModule("sample-single-command");
        using CpuPipelineBuilder<CommandInput> builder = module.CreateBuilder<CommandInput>("single-command");
        _ = builder.StageAsync("parent-async-sibling", builder.Input, ObserveEnvironmentSiblingAsync);
        CpuValue<int> exported = builder.SubPipeline("batch", builder.Input, DeclareCommandChild, executionMode: CpuSubPipelineExecutionMode.SingleCommand);
        using CompiledCpuPipeline<CommandInput, int> program = builder.Build(builder.Stage("after", exported, builder.Input, FinishCommand));
        Check(program.DispatchStageCount < program.StageCount, "SingleCommand must collapse dispatch while retaining logical stage identities.");
        Check(program.SubPipelines.Count == 2 && program.SubPipelines.Any(group => group.ExecutionMode == CpuSubPipelineExecutionMode.SingleCommand), "Nested logical group metadata and the declared mode must survive compilation.");

        using var definition = new CpuPipelineTemplateBuilder<CommandInput>("single-command-template");
        _ = definition.StageAsync("parent-async-sibling", definition.Input, ObserveEnvironmentSiblingAsync);
        CpuTemplateValue<int> templateOutput = definition.SubPipeline("batch", definition.Input, DeclareCommandChild, executionMode: CpuSubPipelineExecutionMode.SingleCommand);
        using CpuPipelineTemplate<CommandInput, int> template = definition.Build(definition.Stage("after", templateOutput, definition.Input, FinishCommand));
        Check(template.DispatchStageCount < template.StageCount, "Templates must retain logical metadata and collapsed dispatch counts.");
        using CpuTemplateBinding<CommandInput, int> binding = module.RegisterTemplate("single-command-instances", template, new() { MaxInstances = 2 });
        template.Dispose();

        var runtime = new ExecutionRuntime([module]);
        runtime.PrepareOnCurrentHost(OwnerPlacement.Host, mode, mode == CpuExecutionMode.ThreadPool ? 4 : 1, new ExecutionOptions());
        try
        {
            ValueTask starting = runtime.StartAsync();
            PumpUntil(runtime, () => starting.IsCompleted);
            await starting;
            var input = new CommandInput(3);
            ValueTask<int> result = program.ExecuteAsync(input);
            using CompiledCpuPipeline<CommandInput, int> first = binding.CreateInstance();
            using CompiledCpuPipeline<CommandInput, int> second = binding.CreateInstance();
            var firstInput = new CommandInput(1);
            var secondInput = new CommandInput(5);
            ValueTask<int> a = first.ExecuteAsync(firstInput);
            ValueTask<int> b = second.ExecuteAsync(secondInput);
            PumpUntil(runtime, () => result.IsCompleted && a.IsCompleted && b.IsCompleted);
            Check(await result == 138 && await a == 118 && await b == 158, "SingleCommand instances must preserve typed inputs, nested work and independent state.");
            Check(input.AsyncSiblingCalls == 1 && firstInput.AsyncSiblingCalls == 1 && secondInput.AsyncSiblingCalls == 1, "A command-scoped Environment must not change parent async sibling dispatch or leak across template instances.");
            Console.WriteLine($"CPU SingleCommand: {mode}; synchronous ten-input work, nested PerStage child, isolated async siblings, logical/dispatch metadata and independent instances passed (managed; no GPU).");
        }
        finally
        {
            ValueTask stopping = runtime.StopAsync();
            PumpUntil(runtime, () => stopping.IsCompleted);
            await stopping;
        }
    }

    private static CpuValue<int> DeclareCommandChild(CpuSubPipelineBuilder<CommandInput> child)
    {
        CpuValue<int> first = child.Stage("increment", child.Input, static input =>
        {
            MarkCommand(input);
            return input.Value + 1;
        });
        CpuValue<int> nested = child.SubPipeline("nested-per-stage", child.Input, inner =>
            inner.Stage("double", inner.Input, static input =>
            {
                MarkCommand(input);
                return input.Value * 2;
            }));
        _ = child.Stage("unused-side-effect", child.Input, static input =>
        {
            MarkCommand(input);
            input.SideEffects++;
            return -1;
        });
        return child.Stage(
            "ten-input",
            first,
            first,
            first,
            first,
            first,
            first,
            first,
            first,
            nested,
            child.Input,
            static (a1, a2, a3, a4, a5, a6, a7, a8, a9, input) =>
            {
                MarkCommand(input);
                return a1 + a2 + a3 + a4 + a5 + a6 + a7 + a8 + a9;
            });
    }

    private static async ValueTask<int> ObserveEnvironmentSiblingAsync(CommandInput input, CancellationToken token)
    {
        await Task.Yield();
        token.ThrowIfCancellationRequested();
        input.AsyncSiblingCalls++;
        return input.Value;
    }

    private static void MarkCommand(CommandInput input) => input.ThreadIds.Add(Environment.CurrentManagedThreadId);

    private static int FinishCommand(int value, CommandInput input)
    {
        Check(input.ThreadIds.Count == 4 && input.ThreadIds.Distinct().Count() == 1 && input.SideEffects == 1, "All child operations must finish on their single handler thread before the parent consumes the export.");
        return value + 100;
    }

    private sealed class CommandInput(int value)
    {
        internal int Value { get; } = value;

        internal List<int> ThreadIds { get; } = [];

        internal int SideEffects { get; set; }

        internal int AsyncSiblingCalls { get; set; }
    }
}
