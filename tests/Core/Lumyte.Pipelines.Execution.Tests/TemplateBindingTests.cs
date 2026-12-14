using Lumyte.Execution;
using Xunit;

namespace Lumyte.Pipelines.Execution.Tests;

/// <summary>Fixed registrations, admission boundaries and instance capacity accounting.</summary>
public sealed class TemplateBindingTests
{
    /// <summary>Only successful disposal returns a slot, including completed and observed roots.</summary>
    [Fact]
    public void CapacityLastsUntilSuccessfulDispose()
    {
        var entered = new TaskCompletionSource(TaskCreationOptions.RunContinuationsAsynchronously);
        var release = new TaskCompletionSource<int>(TaskCreationOptions.RunContinuationsAsynchronously);
        using var source = new CpuPipelineTemplateBuilder<int>("capacity");
        using CpuPipelineTemplate<int, int> template = source.Build(source.StageAsync<int, int>("wait", source.Input, async (value, _) =>
        {
            entered.TrySetResult();
            return value + await release.Task;
        }));
        var module = new CpuPipelineModule("cpu");
        using CpuTemplateBinding<int, int> binding = module.RegisterTemplate("capacity", template);
        Assert.Equal(1, binding.MaxInstances);
        Assert.Throws<InvalidOperationException>(() => binding.CreateInstance());
        using var fixture = new CpuFixture(module);
        using CompiledCpuPipeline<int, int> instance = binding.CreateInstance();
        Assert.Throws<InvalidOperationException>(() => binding.CreateInstance());
        ValueTask<int> result = instance.ExecuteAsync(10);
        fixture.Until(() => entered.Task.IsCompleted);
        Assert.Throws<InvalidOperationException>(() => instance.Dispose());
        Assert.Throws<InvalidOperationException>(() => binding.CreateInstance());
        release.SetResult(1);
        fixture.Until(() => result.IsCompleted);
        Assert.Throws<InvalidOperationException>(() => instance.Dispose());
        Assert.Throws<InvalidOperationException>(() => binding.CreateInstance());
        Assert.Equal(11, CpuFixture.Read(result));
        Assert.Throws<InvalidOperationException>(() => binding.CreateInstance());
        instance.Dispose();
        instance.Dispose();
        using CompiledCpuPipeline<int, int> next = binding.CreateInstance();
        Assert.Equal(21, fixture.Wait(next.ExecuteAsync(20)));
    }

    /// <summary>Root capacity rejection consumes execution but not the binding's reservation until disposal.</summary>
    [Fact]
    public void QueueFullRejectedInstanceStillOwnsItsSlot()
    {
        using var source = new CpuPipelineTemplateBuilder<int>("identity");
        using CpuPipelineTemplate<int, int> template = source.Build(source.Input);
        var module = new CpuPipelineModule("cpu");
        using CpuTemplateBinding<int, int> binding = module.RegisterTemplate("queue", template, new CpuTemplateOptions { MaxInstances = 2 });
        using var fixture = new CpuFixture(module, options: new ExecutionOptions { MaxCommands = 1, MaxInFlightRuns = 1 });
        using CompiledCpuPipeline<int, int> first = binding.CreateInstance();
        using CompiledCpuPipeline<int, int> second = binding.CreateInstance();
        ValueTask<int> pending = first.ExecuteAsync(10);
        ValueTask<int> rejected = second.ExecuteAsync(20);
        Assert.Throws<ExecutionQueueFullException>(() => CpuFixture.Read(rejected));
        Assert.Throws<InvalidOperationException>(() => second.ExecuteAsync(21));
        Assert.Throws<InvalidOperationException>(() => binding.CreateInstance());
        second.Dispose();
        using CompiledCpuPipeline<int, int> unused = binding.CreateInstance();
        Assert.Equal(10, fixture.Wait(pending));
    }

    /// <summary>Creation is allowed after Declare but execution still obeys the existing runtime admission.</summary>
    [Fact]
    public void DeclaredAndStoppedAreNotRunningAdmission()
    {
        using var source = new CpuPipelineTemplateBuilder<int>("identity");
        using CpuPipelineTemplate<int, int> template = source.Build(source.Input);
        var module = new CpuPipelineModule("cpu");
        using CpuTemplateBinding<int, int> binding = module.RegisterTemplate("identity", template);
        var runtime = new ExecutionRuntime([module]);
        using (CompiledCpuPipeline<int, int> early = binding.CreateInstance())
        {
            Assert.Throws<InvalidOperationException>(() => CpuFixture.Read(early.ExecuteAsync(1)));
            Assert.Throws<InvalidOperationException>(() => early.ExecuteAsync(2));
        }

        runtime.PrepareOnCurrentHost(OwnerPlacement.Host, CpuExecutionMode.Cooperative, 1, new ExecutionOptions());
        ValueTask stop = runtime.StopAsync();
        long deadline = Environment.TickCount64 + 10000;
        while (!stop.IsCompleted && Environment.TickCount64 < deadline)
        {
            runtime.PumpHostLifecycle(32, TimeSpan.FromMilliseconds(2));
            runtime.PumpJobs(32, TimeSpan.FromMilliseconds(2));
            Thread.Yield();
        }

        CpuFixture.Read(stop);
        using CompiledCpuPipeline<int, int> late = binding.CreateInstance();
        Assert.Throws<InvalidOperationException>(() => CpuFixture.Read(late.ExecuteAsync(3)));
    }

    /// <summary>Closing either public admission object does not invalidate previously acquired pins or instances.</summary>
    [Fact]
    public void ClosingPreservesPinnedDefinitionsAndExistingInstances()
    {
        using var source = new CpuPipelineTemplateBuilder<int>("increment");
        using CpuPipelineTemplate<int, int> template = source.Build(source.Stage("next", source.Input, static value => value + 1));
        var module = new CpuPipelineModule("cpu");
        using CpuTemplateBinding<int, int> binding = module.RegisterTemplate("increment", template);
        template.Dispose();
        template.Dispose();
        Assert.Throws<ObjectDisposedException>(() => module.RegisterTemplate("closed", template));
        using var fixture = new CpuFixture(module);
        using CompiledCpuPipeline<int, int> instance = binding.CreateInstance();
        binding.Dispose();
        binding.Dispose();
        Assert.Throws<ObjectDisposedException>(() => binding.CreateInstance());
        Assert.Equal(11, fixture.Wait(instance.ExecuteAsync(10)));
    }

    /// <summary>Registration failure does not reserve names and all registrations fail closed if Declare fails.</summary>
    [Fact]
    public void RegistrationRollbackAndDeclarationFailure()
    {
        using var source = new CpuPipelineTemplateBuilder<int>("identity");
        using CpuPipelineTemplate<int, int> template = source.Build(source.Input);
        var module = new CpuPipelineModule("cpu");
        Assert.Throws<ArgumentOutOfRangeException>(() => module.RegisterTemplate("name", template, new CpuTemplateOptions { MaxInstances = 0 }));
        using CpuTemplateBinding<int, int> binding = module.RegisterTemplate("name", template);
        Assert.Throws<ArgumentException>(() => module.CreateBuilder<int>("name"));
        Assert.Throws<ArgumentException>(() => module.RegisterTemplate("name", template));
        using CpuPipelineBuilder<int> forgotten = module.CreateBuilder<int>("unfinished");
        Assert.Throws<InvalidOperationException>(() => new ExecutionRuntime([module]));
        forgotten.Dispose();
        Assert.Throws<InvalidOperationException>(() => binding.CreateInstance());
        Assert.Throws<InvalidOperationException>(() => module.RegisterTemplate("late", template));
    }

    /// <summary>A stopped registration can allocate and dispose many instances without re-declaring any endpoint.</summary>
    [Fact]
    public void RepeatedInstancesUseOneFrozenRegistration()
    {
        using var source = new CpuPipelineTemplateBuilder<int>("increment");
        using CpuPipelineTemplate<int, int> template = source.Build(source.Stage("next", source.Input, static value => value + 1));
        var module = new CpuPipelineModule("cpu");
        using CpuTemplateBinding<int, int> binding = module.RegisterTemplate("loop", template);
        using var fixture = new CpuFixture(module);
        for (int i = 0; i < 64; i++)
        {
            using CompiledCpuPipeline<int, int> instance = binding.CreateInstance();
            Assert.Equal(i + 1, fixture.Wait(instance.ExecuteAsync(i)));
        }

        Assert.Throws<InvalidOperationException>(() => new ExecutionRuntime([module]));
    }
}
