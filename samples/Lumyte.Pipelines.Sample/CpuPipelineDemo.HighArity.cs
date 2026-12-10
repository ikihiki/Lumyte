using Lumyte.Execution;
using Lumyte.Pipelines.Execution;

internal static partial class CpuPipelineDemo
{
    private static async Task RunHighArityModeAsync(CpuExecutionMode mode)
    {
        var module = new CpuPipelineModule("sample-ten-inputs");
        using CpuPipelineBuilder<int> normal = module.CreateBuilder<int>("normal-ten");
        using CompiledCpuPipeline<int, string> program = normal.Build(DeclareNormalTen(normal));
        using var source = new CpuPipelineTemplateBuilder<int>("template-ten");
        using CpuPipelineTemplate<int, string> template = source.Build(DeclareTemplateTen(source));
        using CpuTemplateBinding<int, string> binding = module.RegisterTemplate("registered-ten", template, new() { MaxInstances = 2 });
        using CpuPipelineBuilder<int> grouped = module.CreateBuilder<int>("subpipeline-ten");
        CpuValue<string> exported = grouped.SubPipeline("ten-input-child", grouped.Input, DeclareChildTen);
        using CompiledCpuPipeline<int, string> childProgram = grouped.Build(exported);
        Check(childProgram.SubPipelines.Count == 1, "Direct ten-input stages must preserve the child boundary.");
        template.Dispose();

        var runtime = new ExecutionRuntime([module]);
        runtime.PrepareOnCurrentHost(OwnerPlacement.Host, mode, 1, new ExecutionOptions());
        try
        {
            ValueTask starting = runtime.StartAsync();
            PumpUntil(runtime, () => starting.IsCompleted);
            await starting;
            ValueTask<string> normalResult = program.ExecuteAsync(1);
            ValueTask<string> childResult = childProgram.ExecuteAsync(9);
            using CompiledCpuPipeline<int, string> first = binding.CreateInstance();
            using CompiledCpuPipeline<int, string> second = binding.CreateInstance();
            ValueTask<string> firstResult = first.ExecuteAsync(2);
            ValueTask<string> secondResult = second.ExecuteAsync(7);
            PumpUntil(runtime, () => normalResult.IsCompleted && childResult.IsCompleted && firstResult.IsCompleted && secondResult.IsCompleted);
            Check(await normalResult == ExpectedTen(1), "Normal direct ten-input sync/async arguments must preserve heterogeneous ordering.");
            Check(await childResult == ExpectedTen(9), "Child direct ten-input stages must finish before publishing their export.");
            Check(await firstResult == ExpectedTen(2) && await secondResult == ExpectedTen(7), "Template direct ten-input instances must not share slots or completion state.");
            Console.WriteLine($"CPU direct inputs: {mode}, one worker; ten heterogeneous inputs, sync/async, normal/template/subpipeline scopes passed (managed; no GPU).");
        }
        finally
        {
            ValueTask stopping = runtime.StopAsync();
            PumpUntil(runtime, () => stopping.IsCompleted);
            await stopping;
        }
    }

    private static CpuValue<string> DeclareNormalTen(CpuPipelineBuilder<int> builder)
    {
        CpuValue<int> a = builder.Input;
        CpuValue<string> b = builder.Stage("b", builder.Input, static _ => "two");
        CpuValue<long> c = builder.Stage("c", builder.Input, static _ => 3L);
        CpuValue<float> d = builder.Stage("d", builder.Input, static _ => 4f);
        CpuValue<double> e = builder.Stage("e", builder.Input, static _ => 5d);
        CpuValue<decimal> f = builder.Stage("f", builder.Input, static _ => 6m);
        CpuValue<short> g = builder.Stage("g", builder.Input, static _ => (short)7);
        CpuValue<byte> h = builder.Stage("h", builder.Input, static _ => (byte)8);
        CpuValue<char> i = builder.Stage("i", builder.Input, static _ => '9');
        CpuValue<ArityReference> j = builder.Stage("j", builder.Input, static _ => new ArityReference("ten"));
        CpuValue<string> sync = builder.Stage("sync-ten", a, b, c, d, e, f, g, h, i, j, FormatTen);
        CpuValue<string> asynchronous = builder.StageAsync("async-ten", a, b, c, d, e, f, g, h, i, j, FormatTenAsync);
        return builder.Stage("combine", sync, asynchronous, static (left, right) => left + ";" + right);
    }

    private static CpuTemplateValue<string> DeclareTemplateTen(CpuPipelineTemplateBuilder<int> builder)
    {
        CpuTemplateValue<int> a = builder.Input;
        CpuTemplateValue<string> b = builder.Stage("b", builder.Input, static _ => "two");
        CpuTemplateValue<long> c = builder.Stage("c", builder.Input, static _ => 3L);
        CpuTemplateValue<float> d = builder.Stage("d", builder.Input, static _ => 4f);
        CpuTemplateValue<double> e = builder.Stage("e", builder.Input, static _ => 5d);
        CpuTemplateValue<decimal> f = builder.Stage("f", builder.Input, static _ => 6m);
        CpuTemplateValue<short> g = builder.Stage("g", builder.Input, static _ => (short)7);
        CpuTemplateValue<byte> h = builder.Stage("h", builder.Input, static _ => (byte)8);
        CpuTemplateValue<char> i = builder.Stage("i", builder.Input, static _ => '9');
        CpuTemplateValue<ArityReference> j = builder.Stage("j", builder.Input, static _ => new ArityReference("ten"));
        CpuTemplateValue<string> sync = builder.Stage("sync-ten", a, b, c, d, e, f, g, h, i, j, FormatTen);
        CpuTemplateValue<string> asynchronous = builder.StageAsync("async-ten", a, b, c, d, e, f, g, h, i, j, FormatTenAsync);
        return builder.Stage("combine", sync, asynchronous, static (left, right) => left + ";" + right);
    }

    private static CpuValue<string> DeclareChildTen(CpuSubPipelineBuilder<int> builder)
    {
        CpuValue<int> a = builder.Input;
        CpuValue<string> b = builder.Stage("b", builder.Input, static _ => "two");
        CpuValue<long> c = builder.Stage("c", builder.Input, static _ => 3L);
        CpuValue<float> d = builder.Stage("d", builder.Input, static _ => 4f);
        CpuValue<double> e = builder.Stage("e", builder.Input, static _ => 5d);
        CpuValue<decimal> f = builder.Stage("f", builder.Input, static _ => 6m);
        CpuValue<short> g = builder.Stage("g", builder.Input, static _ => (short)7);
        CpuValue<byte> h = builder.Stage("h", builder.Input, static _ => (byte)8);
        CpuValue<char> i = builder.Stage("i", builder.Input, static _ => '9');
        CpuValue<ArityReference> j = builder.Stage("j", builder.Input, static _ => new ArityReference("ten"));
        CpuValue<string> sync = builder.Stage("sync-ten", a, b, c, d, e, f, g, h, i, j, FormatTen);
        CpuValue<string> asynchronous = builder.StageAsync("async-ten", a, b, c, d, e, f, g, h, i, j, FormatTenAsync);
        return builder.Stage("combine", sync, asynchronous, static (left, right) => left + ";" + right);
    }

    private static string FormatTen(int a, string b, long c, float d, double e, decimal f, short g, byte h, char i, ArityReference j)
        => FormattableString.Invariant($"{a}|{b}|{c}|{d}|{e}|{f}|{g}|{h}|{i}|{j.Text}");

    private static async ValueTask<string> FormatTenAsync(int a, string b, long c, float d, double e, decimal f, short g, byte h, char i, ArityReference j, CancellationToken token)
    {
        await Task.Yield();
        token.ThrowIfCancellationRequested();
        return FormatTen(a, b, c, d, e, f, g, h, i, j);
    }

    private static string ExpectedTen(int input)
    {
        string single = FormattableString.Invariant($"{input}|two|3|4|5|6|7|8|9|ten");
        return single + ";" + single;
    }

    private sealed record ArityReference(string Text);
}
