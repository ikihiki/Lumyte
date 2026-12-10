using BenchmarkDotNet.Attributes;
using Lumyte.Pipelines;
using Lumyte.Pipelines.Execution;

namespace Lumyte.Execution.Benchmark;

/// <summary>Compares equal one-stage work with manual state and differential session publication.</summary>
[MemoryDiagnoser]
[BenchmarkCategory("Screening", "Comparison", "Diagnostic")]
public class PipelineSessionBenchmarks
{
    private ExecutionRuntime _runtime = null!;
    private PipelineSession _session = null!;
    private CpuTemplateBinding<int, int> _manual = null!;
    private CpuTemplateBinding<PipelineStateInput<int>, int> _managed = null!;
    private int _manualValue;

    /// <summary>Gets or sets the number of declared slots; only the first is accessed.</summary>
    [Params(1, 1024)]
    public int Slots { get; set; }

    /// <summary>Gets or sets a value indicating whether the operation updates one slot or only reads it.</summary>
    [Params(false, true)]
    public bool Write { get; set; }

    /// <summary>Builds and registers both definitions outside the measured operations.</summary>
    [GlobalSetup]
    public void Setup()
    {
        var layout = new PipelineStateLayoutBuilder();
        PipelineStateSlot<int> value = layout.State("value", 0);
        for (int i = 1; i < Slots; i++)
        {
            layout.State("unused-" + i, 0);
        }

        _session = new(layout.Build(), new());
        using var manual = new CpuPipelineTemplateBuilder<int>("manual");
        using CpuPipelineTemplate<int, int> manualTemplate = manual.Build(manual.Stage("work", manual.Input, input =>
        {
            if (Write)
            {
                _manualValue = unchecked(_manualValue + input);
            }

            return _manualValue;
        }));
        using var managed = new CpuPipelineTemplateBuilder<PipelineStateInput<int>>("session");
        using CpuPipelineTemplate<PipelineStateInput<int>, int> managedTemplate = managed.Build(managed.Stage("work", managed.Input, input =>
        {
            int result = input.State.Read(value);
            if (Write)
            {
                result = unchecked(result + input.Input);
                input.State.Write(value, result);
            }

            return result;
        }));
        var module = new CpuPipelineModule("state-comparison");
        _manual = module.RegisterTemplate("manual", manualTemplate);
        _managed = module.RegisterTemplate("session", managedTemplate);
        _runtime = new([module]);
        _runtime.PrepareOnCurrentHost(OwnerPlacement.Host, CpuExecutionMode.Cooperative, 1, new ExecutionOptions());
        ValueTask start = _runtime.StartAsync();
        PumpUntil(() => start.IsCompleted);
        start.GetAwaiter().GetResult();
    }

    /// <summary>Creates the same one-shot runtime program with caller-managed state.</summary>
    /// <returns>The retained value.</returns>
    [Benchmark(Baseline = true)]
    public int Manual()
    {
        using CompiledCpuPipeline<int, int> instance = _manual.CreateInstance();
        ValueTask<int> result = instance.ExecuteAsync(1);
        PumpUntil(() => result.IsCompleted);
        return result.GetAwaiter().GetResult();
    }

    /// <summary>Creates a one-shot program and publishes only its changed state.</summary>
    /// <returns>The retained value.</returns>
    [Benchmark]
    public int Session()
    {
        ValueTask<int> result = _session.ExecuteAsync(_managed, 1);
        PumpUntil(() => result.IsCompleted);
        return result.GetAwaiter().GetResult();
    }

    /// <summary>Closes the session and runtime after measurements.</summary>
    [GlobalCleanup]
    public void Cleanup()
    {
        _session.DisposeAsync().GetAwaiter().GetResult();
        _manual.Dispose();
        _managed.Dispose();
        ValueTask stop = _runtime.StopAsync();
        PumpUntil(() => stop.IsCompleted);
        stop.GetAwaiter().GetResult();
    }

    private void PumpUntil(Func<bool> completed)
    {
        while (!completed())
        {
            _runtime.PumpJobs(32, TimeSpan.FromMilliseconds(2));
            _runtime.PumpHostLifecycle(32, TimeSpan.FromMilliseconds(2));
            Thread.Yield();
        }
    }
}
