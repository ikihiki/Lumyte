using Xunit;

namespace Lumyte.Pipelines.Execution.Tests;

/// <summary>Explicitly synchronized admission races preserve capacity and existing pins.</summary>
public sealed class TemplateRaceTests
{
    /// <summary>Concurrent creators reserve the default single slot atomically.</summary>
    [Fact]
    public void ConcurrentCreateHasOneCapacityWinner()
    {
        using var source = new CpuPipelineTemplateBuilder<int>("identity");
        using CpuPipelineTemplate<int, int> template = source.Build(source.Input);
        var module = new CpuPipelineModule("cpu");
        using CpuTemplateBinding<int, int> binding = module.RegisterTemplate("one", template);
        using var fixture = new CpuFixture(module);
        using var barrier = new Barrier(3);
        CompiledCpuPipeline<int, int>? first = null;
        CompiledCpuPipeline<int, int>? second = null;
        Exception? firstError = null;
        Exception? secondError = null;
        var left = new Thread(() =>
        {
            barrier.SignalAndWait();
            try
            {
                first = binding.CreateInstance();
            }
            catch (Exception error)
            {
                firstError = error;
            }
        });
        var right = new Thread(() =>
        {
            barrier.SignalAndWait();
            try
            {
                second = binding.CreateInstance();
            }
            catch (Exception error)
            {
                secondError = error;
            }
        });
        left.Start();
        right.Start();
        barrier.SignalAndWait();
        Assert.True(left.Join(TimeSpan.FromSeconds(5)));
        Assert.True(right.Join(TimeSpan.FromSeconds(5)));
        Assert.True((first is null) != (second is null));
        Assert.IsType<InvalidOperationException>(firstError ?? secondError);
        using CompiledCpuPipeline<int, int> winner = first ?? second!;
        Assert.Equal(7, fixture.Wait(winner.ExecuteAsync(7)));
        winner.Dispose();
        using CompiledCpuPipeline<int, int> restored = binding.CreateInstance();
    }

    /// <summary>Closing and creating race on one gate; an admitted instance survives closure.</summary>
    [Fact]
    public void BindingCloseVersusCreateIsAtomic()
    {
        using var source = new CpuPipelineTemplateBuilder<int>("identity");
        using CpuPipelineTemplate<int, int> template = source.Build(source.Input);
        var module = new CpuPipelineModule("cpu");
        using CpuTemplateBinding<int, int> binding = module.RegisterTemplate("one", template);
        using var fixture = new CpuFixture(module);
        using var barrier = new Barrier(2);
        CompiledCpuPipeline<int, int>? instance = null;
        Exception? failure = null;
        var creator = new Thread(() =>
        {
            barrier.SignalAndWait();
            try
            {
                instance = binding.CreateInstance();
            }
            catch (Exception error)
            {
                failure = error;
            }
        });
        creator.Start();
        barrier.SignalAndWait();
        binding.Dispose();
        Assert.True(creator.Join(TimeSpan.FromSeconds(5)));
        if (instance is null)
        {
            Assert.IsType<ObjectDisposedException>(failure);
        }
        else
        {
            using (instance)
            {
                Assert.Equal(8, fixture.Wait(instance.ExecuteAsync(8)));
            }
        }

        Assert.Throws<ObjectDisposedException>(() => binding.CreateInstance());
    }

    /// <summary>Template close and definition pin acquisition serialize without invalidating the winner.</summary>
    [Fact]
    public void TemplateCloseVersusRegisterPinIsAtomic()
    {
        using var source = new CpuPipelineTemplateBuilder<int>("identity");
        using CpuPipelineTemplate<int, int> template = source.Build(source.Input);
        var module = new CpuPipelineModule("cpu");
        using var barrier = new Barrier(2);
        CpuTemplateBinding<int, int>? binding = null;
        Exception? failure = null;
        var registrar = new Thread(() =>
        {
            barrier.SignalAndWait();
            try
            {
                binding = module.RegisterTemplate("pin", template);
            }
            catch (Exception error)
            {
                failure = error;
            }
        });
        registrar.Start();
        barrier.SignalAndWait();
        template.Dispose();
        Assert.True(registrar.Join(TimeSpan.FromSeconds(5)));
        if (binding is null)
        {
            Assert.IsType<ObjectDisposedException>(failure);
            using CpuPipelineBuilder<int> recovered = module.CreateBuilder<int>("pin");
        }
        else
        {
            using (binding)
            using (var fixture = new CpuFixture(module))
            using (CompiledCpuPipeline<int, int> instance = binding.CreateInstance())
            {
                Assert.Equal(9, fixture.Wait(instance.ExecuteAsync(9)));
            }
        }
    }

    /// <summary>Both pin-before-close and close-before-pin orderings are tested with explicit handshakes.</summary>
    /// <param name="closeFirst">Whether closure precedes the attempted admission.</param>
    [Theory]
    [InlineData(false)]
    [InlineData(true)]
    public void OrderedInvokePinClosure(bool closeFirst)
    {
        using var source = new CpuPipelineTemplateBuilder<int>("identity");
        using CpuPipelineTemplate<int, int> template = source.Build(source.Input);
        using var caller = new CpuPipelineTemplateBuilder<int>("caller");
        using var ready = new ManualResetEventSlim();
        using var proceed = new ManualResetEventSlim();
        CpuTemplateValue<int> output = default;
        Exception? failure = null;
        var writer = new Thread(() =>
        {
            if (closeFirst)
            {
                ready.Set();
                Assert.True(proceed.Wait(TimeSpan.FromSeconds(5)));
            }

            try
            {
                output = caller.Invoke("call", template, caller.Input);
            }
            catch (Exception error)
            {
                failure = error;
            }

            if (!closeFirst)
            {
                ready.Set();
                Assert.True(proceed.Wait(TimeSpan.FromSeconds(5)));
            }
        });
        writer.Start();
        Assert.True(ready.Wait(TimeSpan.FromSeconds(5)));
        template.Dispose();
        proceed.Set();
        Assert.True(writer.Join(TimeSpan.FromSeconds(5)));
        if (closeFirst)
        {
            Assert.IsType<ObjectDisposedException>(failure);
            using CpuPipelineTemplate<int, int> recovered = caller.Build(caller.Input);
        }
        else
        {
            Assert.Null(failure);
            using CpuPipelineTemplate<int, int> pinned = caller.Build(output);
            var module = new CpuPipelineModule("cpu");
            using CpuTemplateBinding<int, int> binding = module.RegisterTemplate("pinned", pinned);
            using var fixture = new CpuFixture(module);
            using CompiledCpuPipeline<int, int> instance = binding.CreateInstance();
            Assert.Equal(10, fixture.Wait(instance.ExecuteAsync(10)));
        }
    }
}
