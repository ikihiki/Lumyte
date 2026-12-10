using System.Runtime.CompilerServices;
using Lumyte.Execution;
using Xunit;

namespace Lumyte.Pipelines.Execution.Tests;

/// <summary>Registered instances retain exact root lifetimes and clear borrowed managed data.</summary>
public sealed class TemplateLifetimeTests
{
    /// <summary>Stopping a runtime drains started instances, while user cancellation suppresses only that instance's successor.</summary>
    /// <param name="cancel">Whether the first instance's user token is canceled.</param>
    /// <param name="mode">The existing CPU backend.</param>
    [Theory]
    [InlineData(false, CpuExecutionMode.Cooperative)]
    [InlineData(true, CpuExecutionMode.Cooperative)]
    [InlineData(false, CpuExecutionMode.ThreadPool)]
    [InlineData(true, CpuExecutionMode.ThreadPool)]
    public void StartedInstancesDrainDuringShutdown(bool cancel, CpuExecutionMode mode)
    {
        var entered = new TaskCompletionSource(TaskCreationOptions.RunContinuationsAsynchronously);
        var release = new TaskCompletionSource(TaskCreationOptions.RunContinuationsAsynchronously);
        using var source = new CpuPipelineTemplateBuilder<int>("stop");
        CpuTemplateValue<int> waiting = source.StageAsync<int, int>("wait", source.Input, async (value, _) =>
        {
            entered.TrySetResult();
            await release.Task;
            return value + 1;
        });
        using CpuPipelineTemplate<int, int> template = source.Build(source.Stage("after", waiting, static value => value * 2));
        var module = new CpuPipelineModule("cpu");
        using CpuTemplateBinding<int, int> binding = module.RegisterTemplate("stop", template, new CpuTemplateOptions { MaxInstances = 2 });
        using var fixture = new CpuFixture(module, mode);
        using CompiledCpuPipeline<int, int> first = binding.CreateInstance();
        using var cancellation = new CancellationTokenSource();
        ValueTask<int> pending = first.ExecuteAsync(10, cancellation.Token);
        fixture.Until(() => entered.Task.IsCompleted);
        if (cancel)
        {
            cancellation.Cancel();
        }

        ValueTask stopping = fixture.Runtime.StopAsync(ShutdownMode.CancelPending);
        Assert.False(pending.IsCompleted);
        release.SetResult();
        fixture.Until(() => pending.IsCompleted && stopping.IsCompleted);
        if (cancel)
        {
            Assert.True(pending.IsCanceled);
            Assert.ThrowsAny<OperationCanceledException>(() => CpuFixture.Read(pending));
        }
        else
        {
            Assert.Equal(22, CpuFixture.Read(pending));
        }

        CpuFixture.Read(stopping);
    }

    /// <summary>Input, output and captured disposable operations are borrowed, never automatically disposed.</summary>
    [Fact]
    public void BorrowedHandlerAndValuesRemainAlive()
    {
        var handler = new Borrowed();
        using var source = new CpuPipelineTemplateBuilder<Borrowed>("borrowed");
        using CpuPipelineTemplate<Borrowed, Borrowed> template = source.Build(source.Stage("same", source.Input, handler.Identity));
        var module = new CpuPipelineModule("cpu");
        using CpuTemplateBinding<Borrowed, Borrowed> binding = module.RegisterTemplate("borrowed", template);
        using var fixture = new CpuFixture(module);
        var input = new Borrowed();
        using CompiledCpuPipeline<Borrowed, Borrowed> instance = binding.CreateInstance();
        Assert.Same(input, fixture.Wait(instance.ExecuteAsync(input)));
        instance.Dispose();
        template.Dispose();
        binding.Dispose();
        Assert.False(input.Disposed);
        Assert.False(handler.Disposed);
    }

    /// <summary>Observed instances retained by the caller no longer root their borrowed input or output.</summary>
    [Fact]
    public void ObservationClearsPerInstanceData()
    {
        using var source = new CpuPipelineTemplateBuilder<Borrowed>("identity");
        using CpuPipelineTemplate<Borrowed, Borrowed> template = source.Build(source.Input);
        var module = new CpuPipelineModule("cpu");
        using CpuTemplateBinding<Borrowed, Borrowed> binding = module.RegisterTemplate("identity", template);
        using var fixture = new CpuFixture(module);
        using CompiledCpuPipeline<Borrowed, Borrowed> instance = binding.CreateInstance();
        WeakReference reference = ExecuteAndForget(fixture, instance);
        for (int i = 0; i < 3 && reference.IsAlive; i++)
        {
            GC.Collect();
            GC.WaitForPendingFinalizers();
            GC.Collect();
        }

        Assert.False(reference.IsAlive);
        GC.KeepAlive(instance);
        Assert.Throws<InvalidOperationException>(() => binding.CreateInstance());
    }

    [MethodImpl(MethodImplOptions.NoInlining)]
    private static WeakReference ExecuteAndForget(CpuFixture fixture, CompiledCpuPipeline<Borrowed, Borrowed> instance)
    {
        var input = new Borrowed();
        var reference = new WeakReference(input);
        Assert.Same(input, fixture.Wait(instance.ExecuteAsync(input)));
        return reference;
    }

    private sealed class Borrowed : IDisposable
    {
        internal bool Disposed { get; private set; }

        public void Dispose() => Disposed = true;

        internal Borrowed Identity(Borrowed value) => value;
    }
}
