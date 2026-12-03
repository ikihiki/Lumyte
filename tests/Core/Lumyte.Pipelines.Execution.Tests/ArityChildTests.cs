using Lumyte.Execution;
using Xunit;

namespace Lumyte.Pipelines.Execution.Tests;

/// <summary>Every Child overload is statically compiled and executed with heterogeneous arguments on both one-worker backends.</summary>
public sealed class ArityChildTests
{
    /// <summary>Executes the 3-argument sync overload without packing or runtime dispatch.</summary>
    /// <param name="mode">One-worker backend.</param>
    [Theory]
    [InlineData(CpuExecutionMode.Cooperative)]
    [InlineData(CpuExecutionMode.ThreadPool)]
    public void Sync3(CpuExecutionMode mode)
    {
        var module = new CpuPipelineModule("cpu");
        using CpuPipelineBuilder<int> builder = module.CreateBuilder<int>("program");
        CpuValue<int> output = builder.SubPipeline("child", builder.Input, child =>
        {
            CpuValue<int> v1 = child.Input;
            CpuValue<string> v2 = child.Stage("p2", child.Input, static value => "two");
            CpuValue<long> v3 = child.Stage("p3", child.Input, static value => 3L);
            CpuValue<int> selected = child.Stage("join", v1, v2, v3, static (a1, a2, a3) =>
            {
                Assert.Equal("two", a2);
                Assert.Equal(3L, a3);
                return a1 + 3;
            });
            return selected;
        });
        using CompiledCpuPipeline<int, int> program = builder.Build(output);
        Assert.Equal(6, program.StageCount);
        Assert.Single(program.SubPipelines);
        Assert.Equal(program.StageCount - 1, program.SubPipelines[0].Stages.Count);
        using var fixture = new CpuFixture(module, mode);
        Assert.Equal(10, fixture.Wait(program.ExecuteAsync(7)));
    }

    /// <summary>Executes the 3-argument async overload without packing or runtime dispatch.</summary>
    /// <param name="mode">One-worker backend.</param>
    [Theory]
    [InlineData(CpuExecutionMode.Cooperative)]
    [InlineData(CpuExecutionMode.ThreadPool)]
    public void Async3(CpuExecutionMode mode)
    {
        var module = new CpuPipelineModule("cpu");
        using CpuPipelineBuilder<int> builder = module.CreateBuilder<int>("program");
        CpuValue<int> output = builder.SubPipeline("child", builder.Input, child =>
        {
            CpuValue<int> v1 = child.Input;
            CpuValue<string> v2 = child.Stage("p2", child.Input, static value => "two");
            CpuValue<long> v3 = child.Stage("p3", child.Input, static value => 3L);
            CpuValue<int> selected = child.StageAsync("join", v1, v2, v3, static (a1, a2, a3, token) =>
            {
                Assert.Equal("two", a2);
                Assert.Equal(3L, a3);
                return ValueTask.FromResult(a1 + 3);
            });
            return selected;
        });
        using CompiledCpuPipeline<int, int> program = builder.Build(output);
        Assert.Equal(6, program.StageCount);
        Assert.Single(program.SubPipelines);
        Assert.Equal(program.StageCount - 1, program.SubPipelines[0].Stages.Count);
        using var fixture = new CpuFixture(module, mode);
        Assert.Equal(10, fixture.Wait(program.ExecuteAsync(7)));
    }

    /// <summary>Executes the 4-argument sync overload without packing or runtime dispatch.</summary>
    /// <param name="mode">One-worker backend.</param>
    [Theory]
    [InlineData(CpuExecutionMode.Cooperative)]
    [InlineData(CpuExecutionMode.ThreadPool)]
    public void Sync4(CpuExecutionMode mode)
    {
        var module = new CpuPipelineModule("cpu");
        using CpuPipelineBuilder<int> builder = module.CreateBuilder<int>("program");
        CpuValue<int> output = builder.SubPipeline("child", builder.Input, child =>
        {
            CpuValue<int> v1 = child.Input;
            CpuValue<string> v2 = child.Stage("p2", child.Input, static value => "two");
            CpuValue<long> v3 = child.Stage("p3", child.Input, static value => 3L);
            CpuValue<decimal> v4 = child.Stage("p4", child.Input, static value => 4m);
            CpuValue<int> selected = child.Stage("join", v1, v2, v3, v4, static (a1, a2, a3, a4) =>
            {
                Assert.Equal("two", a2);
                Assert.Equal(3L, a3);
                Assert.Equal(4m, a4);
                return a1 + 4;
            });
            return selected;
        });
        using CompiledCpuPipeline<int, int> program = builder.Build(output);
        Assert.Equal(7, program.StageCount);
        Assert.Single(program.SubPipelines);
        Assert.Equal(program.StageCount - 1, program.SubPipelines[0].Stages.Count);
        using var fixture = new CpuFixture(module, mode);
        Assert.Equal(11, fixture.Wait(program.ExecuteAsync(7)));
    }

    /// <summary>Executes the 4-argument async overload without packing or runtime dispatch.</summary>
    /// <param name="mode">One-worker backend.</param>
    [Theory]
    [InlineData(CpuExecutionMode.Cooperative)]
    [InlineData(CpuExecutionMode.ThreadPool)]
    public void Async4(CpuExecutionMode mode)
    {
        var module = new CpuPipelineModule("cpu");
        using CpuPipelineBuilder<int> builder = module.CreateBuilder<int>("program");
        CpuValue<int> output = builder.SubPipeline("child", builder.Input, child =>
        {
            CpuValue<int> v1 = child.Input;
            CpuValue<string> v2 = child.Stage("p2", child.Input, static value => "two");
            CpuValue<long> v3 = child.Stage("p3", child.Input, static value => 3L);
            CpuValue<decimal> v4 = child.Stage("p4", child.Input, static value => 4m);
            CpuValue<int> selected = child.StageAsync("join", v1, v2, v3, v4, static (a1, a2, a3, a4, token) =>
            {
                Assert.Equal("two", a2);
                Assert.Equal(3L, a3);
                Assert.Equal(4m, a4);
                return ValueTask.FromResult(a1 + 4);
            });
            return selected;
        });
        using CompiledCpuPipeline<int, int> program = builder.Build(output);
        Assert.Equal(7, program.StageCount);
        Assert.Single(program.SubPipelines);
        Assert.Equal(program.StageCount - 1, program.SubPipelines[0].Stages.Count);
        using var fixture = new CpuFixture(module, mode);
        Assert.Equal(11, fixture.Wait(program.ExecuteAsync(7)));
    }

    /// <summary>Executes the 5-argument sync overload without packing or runtime dispatch.</summary>
    /// <param name="mode">One-worker backend.</param>
    [Theory]
    [InlineData(CpuExecutionMode.Cooperative)]
    [InlineData(CpuExecutionMode.ThreadPool)]
    public void Sync5(CpuExecutionMode mode)
    {
        var module = new CpuPipelineModule("cpu");
        using CpuPipelineBuilder<int> builder = module.CreateBuilder<int>("program");
        CpuValue<int> output = builder.SubPipeline("child", builder.Input, child =>
        {
            CpuValue<int> v1 = child.Input;
            CpuValue<string> v2 = child.Stage("p2", child.Input, static value => "two");
            CpuValue<long> v3 = child.Stage("p3", child.Input, static value => 3L);
            CpuValue<decimal> v4 = child.Stage("p4", child.Input, static value => 4m);
            CpuValue<double> v5 = child.Stage("p5", child.Input, static value => 5.0);
            CpuValue<int> selected = child.Stage("join", v1, v2, v3, v4, v5, static (a1, a2, a3, a4, a5) =>
            {
                Assert.Equal("two", a2);
                Assert.Equal(3L, a3);
                Assert.Equal(4m, a4);
                Assert.Equal(5.0, a5);
                return a1 + 5;
            });
            return selected;
        });
        using CompiledCpuPipeline<int, int> program = builder.Build(output);
        Assert.Equal(8, program.StageCount);
        Assert.Single(program.SubPipelines);
        Assert.Equal(program.StageCount - 1, program.SubPipelines[0].Stages.Count);
        using var fixture = new CpuFixture(module, mode);
        Assert.Equal(12, fixture.Wait(program.ExecuteAsync(7)));
    }

    /// <summary>Executes the 5-argument async overload without packing or runtime dispatch.</summary>
    /// <param name="mode">One-worker backend.</param>
    [Theory]
    [InlineData(CpuExecutionMode.Cooperative)]
    [InlineData(CpuExecutionMode.ThreadPool)]
    public void Async5(CpuExecutionMode mode)
    {
        var module = new CpuPipelineModule("cpu");
        using CpuPipelineBuilder<int> builder = module.CreateBuilder<int>("program");
        CpuValue<int> output = builder.SubPipeline("child", builder.Input, child =>
        {
            CpuValue<int> v1 = child.Input;
            CpuValue<string> v2 = child.Stage("p2", child.Input, static value => "two");
            CpuValue<long> v3 = child.Stage("p3", child.Input, static value => 3L);
            CpuValue<decimal> v4 = child.Stage("p4", child.Input, static value => 4m);
            CpuValue<double> v5 = child.Stage("p5", child.Input, static value => 5.0);
            CpuValue<int> selected = child.StageAsync("join", v1, v2, v3, v4, v5, static (a1, a2, a3, a4, a5, token) =>
            {
                Assert.Equal("two", a2);
                Assert.Equal(3L, a3);
                Assert.Equal(4m, a4);
                Assert.Equal(5.0, a5);
                return ValueTask.FromResult(a1 + 5);
            });
            return selected;
        });
        using CompiledCpuPipeline<int, int> program = builder.Build(output);
        Assert.Equal(8, program.StageCount);
        Assert.Single(program.SubPipelines);
        Assert.Equal(program.StageCount - 1, program.SubPipelines[0].Stages.Count);
        using var fixture = new CpuFixture(module, mode);
        Assert.Equal(12, fixture.Wait(program.ExecuteAsync(7)));
    }

    /// <summary>Executes the 6-argument sync overload without packing or runtime dispatch.</summary>
    /// <param name="mode">One-worker backend.</param>
    [Theory]
    [InlineData(CpuExecutionMode.Cooperative)]
    [InlineData(CpuExecutionMode.ThreadPool)]
    public void Sync6(CpuExecutionMode mode)
    {
        var module = new CpuPipelineModule("cpu");
        using CpuPipelineBuilder<int> builder = module.CreateBuilder<int>("program");
        CpuValue<int> output = builder.SubPipeline("child", builder.Input, child =>
        {
            CpuValue<int> v1 = child.Input;
            CpuValue<string> v2 = child.Stage("p2", child.Input, static value => "two");
            CpuValue<long> v3 = child.Stage("p3", child.Input, static value => 3L);
            CpuValue<decimal> v4 = child.Stage("p4", child.Input, static value => 4m);
            CpuValue<double> v5 = child.Stage("p5", child.Input, static value => 5.0);
            CpuValue<bool> v6 = child.Stage("p6", child.Input, static value => true);
            CpuValue<int> selected = child.Stage("join", v1, v2, v3, v4, v5, v6, static (a1, a2, a3, a4, a5, a6) =>
            {
                Assert.Equal("two", a2);
                Assert.Equal(3L, a3);
                Assert.Equal(4m, a4);
                Assert.Equal(5.0, a5);
                Assert.True(a6);
                return a1 + 6;
            });
            return selected;
        });
        using CompiledCpuPipeline<int, int> program = builder.Build(output);
        Assert.Equal(9, program.StageCount);
        Assert.Single(program.SubPipelines);
        Assert.Equal(program.StageCount - 1, program.SubPipelines[0].Stages.Count);
        using var fixture = new CpuFixture(module, mode);
        Assert.Equal(13, fixture.Wait(program.ExecuteAsync(7)));
    }

    /// <summary>Executes the 6-argument async overload without packing or runtime dispatch.</summary>
    /// <param name="mode">One-worker backend.</param>
    [Theory]
    [InlineData(CpuExecutionMode.Cooperative)]
    [InlineData(CpuExecutionMode.ThreadPool)]
    public void Async6(CpuExecutionMode mode)
    {
        var module = new CpuPipelineModule("cpu");
        using CpuPipelineBuilder<int> builder = module.CreateBuilder<int>("program");
        CpuValue<int> output = builder.SubPipeline("child", builder.Input, child =>
        {
            CpuValue<int> v1 = child.Input;
            CpuValue<string> v2 = child.Stage("p2", child.Input, static value => "two");
            CpuValue<long> v3 = child.Stage("p3", child.Input, static value => 3L);
            CpuValue<decimal> v4 = child.Stage("p4", child.Input, static value => 4m);
            CpuValue<double> v5 = child.Stage("p5", child.Input, static value => 5.0);
            CpuValue<bool> v6 = child.Stage("p6", child.Input, static value => true);
            CpuValue<int> selected = child.StageAsync("join", v1, v2, v3, v4, v5, v6, static (a1, a2, a3, a4, a5, a6, token) =>
            {
                Assert.Equal("two", a2);
                Assert.Equal(3L, a3);
                Assert.Equal(4m, a4);
                Assert.Equal(5.0, a5);
                Assert.True(a6);
                return ValueTask.FromResult(a1 + 6);
            });
            return selected;
        });
        using CompiledCpuPipeline<int, int> program = builder.Build(output);
        Assert.Equal(9, program.StageCount);
        Assert.Single(program.SubPipelines);
        Assert.Equal(program.StageCount - 1, program.SubPipelines[0].Stages.Count);
        using var fixture = new CpuFixture(module, mode);
        Assert.Equal(13, fixture.Wait(program.ExecuteAsync(7)));
    }

    /// <summary>Executes the 7-argument sync overload without packing or runtime dispatch.</summary>
    /// <param name="mode">One-worker backend.</param>
    [Theory]
    [InlineData(CpuExecutionMode.Cooperative)]
    [InlineData(CpuExecutionMode.ThreadPool)]
    public void Sync7(CpuExecutionMode mode)
    {
        var module = new CpuPipelineModule("cpu");
        using CpuPipelineBuilder<int> builder = module.CreateBuilder<int>("program");
        CpuValue<int> output = builder.SubPipeline("child", builder.Input, child =>
        {
            CpuValue<int> v1 = child.Input;
            CpuValue<string> v2 = child.Stage("p2", child.Input, static value => "two");
            CpuValue<long> v3 = child.Stage("p3", child.Input, static value => 3L);
            CpuValue<decimal> v4 = child.Stage("p4", child.Input, static value => 4m);
            CpuValue<double> v5 = child.Stage("p5", child.Input, static value => 5.0);
            CpuValue<bool> v6 = child.Stage("p6", child.Input, static value => true);
            CpuValue<char> v7 = child.Stage("p7", child.Input, static value => 'g');
            CpuValue<int> selected = child.Stage("join", v1, v2, v3, v4, v5, v6, v7, static (a1, a2, a3, a4, a5, a6, a7) =>
            {
                Assert.Equal("two", a2);
                Assert.Equal(3L, a3);
                Assert.Equal(4m, a4);
                Assert.Equal(5.0, a5);
                Assert.True(a6);
                Assert.Equal('g', a7);
                return a1 + 7;
            });
            return selected;
        });
        using CompiledCpuPipeline<int, int> program = builder.Build(output);
        Assert.Equal(10, program.StageCount);
        Assert.Single(program.SubPipelines);
        Assert.Equal(program.StageCount - 1, program.SubPipelines[0].Stages.Count);
        using var fixture = new CpuFixture(module, mode);
        Assert.Equal(14, fixture.Wait(program.ExecuteAsync(7)));
    }

    /// <summary>Executes the 7-argument async overload without packing or runtime dispatch.</summary>
    /// <param name="mode">One-worker backend.</param>
    [Theory]
    [InlineData(CpuExecutionMode.Cooperative)]
    [InlineData(CpuExecutionMode.ThreadPool)]
    public void Async7(CpuExecutionMode mode)
    {
        var module = new CpuPipelineModule("cpu");
        using CpuPipelineBuilder<int> builder = module.CreateBuilder<int>("program");
        CpuValue<int> output = builder.SubPipeline("child", builder.Input, child =>
        {
            CpuValue<int> v1 = child.Input;
            CpuValue<string> v2 = child.Stage("p2", child.Input, static value => "two");
            CpuValue<long> v3 = child.Stage("p3", child.Input, static value => 3L);
            CpuValue<decimal> v4 = child.Stage("p4", child.Input, static value => 4m);
            CpuValue<double> v5 = child.Stage("p5", child.Input, static value => 5.0);
            CpuValue<bool> v6 = child.Stage("p6", child.Input, static value => true);
            CpuValue<char> v7 = child.Stage("p7", child.Input, static value => 'g');
            CpuValue<int> selected = child.StageAsync("join", v1, v2, v3, v4, v5, v6, v7, static (a1, a2, a3, a4, a5, a6, a7, token) =>
            {
                Assert.Equal("two", a2);
                Assert.Equal(3L, a3);
                Assert.Equal(4m, a4);
                Assert.Equal(5.0, a5);
                Assert.True(a6);
                Assert.Equal('g', a7);
                return ValueTask.FromResult(a1 + 7);
            });
            return selected;
        });
        using CompiledCpuPipeline<int, int> program = builder.Build(output);
        Assert.Equal(10, program.StageCount);
        Assert.Single(program.SubPipelines);
        Assert.Equal(program.StageCount - 1, program.SubPipelines[0].Stages.Count);
        using var fixture = new CpuFixture(module, mode);
        Assert.Equal(14, fixture.Wait(program.ExecuteAsync(7)));
    }

    /// <summary>Executes the 8-argument sync overload without packing or runtime dispatch.</summary>
    /// <param name="mode">One-worker backend.</param>
    [Theory]
    [InlineData(CpuExecutionMode.Cooperative)]
    [InlineData(CpuExecutionMode.ThreadPool)]
    public void Sync8(CpuExecutionMode mode)
    {
        var module = new CpuPipelineModule("cpu");
        using CpuPipelineBuilder<int> builder = module.CreateBuilder<int>("program");
        CpuValue<int> output = builder.SubPipeline("child", builder.Input, child =>
        {
            CpuValue<int> v1 = child.Input;
            CpuValue<string> v2 = child.Stage("p2", child.Input, static value => "two");
            CpuValue<long> v3 = child.Stage("p3", child.Input, static value => 3L);
            CpuValue<decimal> v4 = child.Stage("p4", child.Input, static value => 4m);
            CpuValue<double> v5 = child.Stage("p5", child.Input, static value => 5.0);
            CpuValue<bool> v6 = child.Stage("p6", child.Input, static value => true);
            CpuValue<char> v7 = child.Stage("p7", child.Input, static value => 'g');
            CpuValue<Guid> v8 = child.Stage("p8", child.Input, static value => Guid.Empty);
            CpuValue<int> selected = child.Stage("join", v1, v2, v3, v4, v5, v6, v7, v8, static (a1, a2, a3, a4, a5, a6, a7, a8) =>
            {
                Assert.Equal("two", a2);
                Assert.Equal(3L, a3);
                Assert.Equal(4m, a4);
                Assert.Equal(5.0, a5);
                Assert.True(a6);
                Assert.Equal('g', a7);
                Assert.Equal(Guid.Empty, a8);
                return a1 + 8;
            });
            return selected;
        });
        using CompiledCpuPipeline<int, int> program = builder.Build(output);
        Assert.Equal(11, program.StageCount);
        Assert.Single(program.SubPipelines);
        Assert.Equal(program.StageCount - 1, program.SubPipelines[0].Stages.Count);
        using var fixture = new CpuFixture(module, mode);
        Assert.Equal(15, fixture.Wait(program.ExecuteAsync(7)));
    }

    /// <summary>Executes the 8-argument async overload without packing or runtime dispatch.</summary>
    /// <param name="mode">One-worker backend.</param>
    [Theory]
    [InlineData(CpuExecutionMode.Cooperative)]
    [InlineData(CpuExecutionMode.ThreadPool)]
    public void Async8(CpuExecutionMode mode)
    {
        var module = new CpuPipelineModule("cpu");
        using CpuPipelineBuilder<int> builder = module.CreateBuilder<int>("program");
        CpuValue<int> output = builder.SubPipeline("child", builder.Input, child =>
        {
            CpuValue<int> v1 = child.Input;
            CpuValue<string> v2 = child.Stage("p2", child.Input, static value => "two");
            CpuValue<long> v3 = child.Stage("p3", child.Input, static value => 3L);
            CpuValue<decimal> v4 = child.Stage("p4", child.Input, static value => 4m);
            CpuValue<double> v5 = child.Stage("p5", child.Input, static value => 5.0);
            CpuValue<bool> v6 = child.Stage("p6", child.Input, static value => true);
            CpuValue<char> v7 = child.Stage("p7", child.Input, static value => 'g');
            CpuValue<Guid> v8 = child.Stage("p8", child.Input, static value => Guid.Empty);
            CpuValue<int> selected = child.StageAsync("join", v1, v2, v3, v4, v5, v6, v7, v8, static (a1, a2, a3, a4, a5, a6, a7, a8, token) =>
            {
                Assert.Equal("two", a2);
                Assert.Equal(3L, a3);
                Assert.Equal(4m, a4);
                Assert.Equal(5.0, a5);
                Assert.True(a6);
                Assert.Equal('g', a7);
                Assert.Equal(Guid.Empty, a8);
                return ValueTask.FromResult(a1 + 8);
            });
            return selected;
        });
        using CompiledCpuPipeline<int, int> program = builder.Build(output);
        Assert.Equal(11, program.StageCount);
        Assert.Single(program.SubPipelines);
        Assert.Equal(program.StageCount - 1, program.SubPipelines[0].Stages.Count);
        using var fixture = new CpuFixture(module, mode);
        Assert.Equal(15, fixture.Wait(program.ExecuteAsync(7)));
    }

    /// <summary>Executes the 9-argument sync overload without packing or runtime dispatch.</summary>
    /// <param name="mode">One-worker backend.</param>
    [Theory]
    [InlineData(CpuExecutionMode.Cooperative)]
    [InlineData(CpuExecutionMode.ThreadPool)]
    public void Sync9(CpuExecutionMode mode)
    {
        var module = new CpuPipelineModule("cpu");
        using CpuPipelineBuilder<int> builder = module.CreateBuilder<int>("program");
        CpuValue<int> output = builder.SubPipeline("child", builder.Input, child =>
        {
            CpuValue<int> v1 = child.Input;
            CpuValue<string> v2 = child.Stage("p2", child.Input, static value => "two");
            CpuValue<long> v3 = child.Stage("p3", child.Input, static value => 3L);
            CpuValue<decimal> v4 = child.Stage("p4", child.Input, static value => 4m);
            CpuValue<double> v5 = child.Stage("p5", child.Input, static value => 5.0);
            CpuValue<bool> v6 = child.Stage("p6", child.Input, static value => true);
            CpuValue<char> v7 = child.Stage("p7", child.Input, static value => 'g');
            CpuValue<Guid> v8 = child.Stage("p8", child.Input, static value => Guid.Empty);
            CpuValue<DateTime> v9 = child.Stage("p9", child.Input, static value => DateTime.UnixEpoch);
            CpuValue<int> selected = child.Stage("join", v1, v2, v3, v4, v5, v6, v7, v8, v9, static (a1, a2, a3, a4, a5, a6, a7, a8, a9) =>
            {
                Assert.Equal("two", a2);
                Assert.Equal(3L, a3);
                Assert.Equal(4m, a4);
                Assert.Equal(5.0, a5);
                Assert.True(a6);
                Assert.Equal('g', a7);
                Assert.Equal(Guid.Empty, a8);
                Assert.Equal(DateTime.UnixEpoch, a9);
                return a1 + 9;
            });
            return selected;
        });
        using CompiledCpuPipeline<int, int> program = builder.Build(output);
        Assert.Equal(12, program.StageCount);
        Assert.Single(program.SubPipelines);
        Assert.Equal(program.StageCount - 1, program.SubPipelines[0].Stages.Count);
        using var fixture = new CpuFixture(module, mode);
        Assert.Equal(16, fixture.Wait(program.ExecuteAsync(7)));
    }

    /// <summary>Executes the 9-argument async overload without packing or runtime dispatch.</summary>
    /// <param name="mode">One-worker backend.</param>
    [Theory]
    [InlineData(CpuExecutionMode.Cooperative)]
    [InlineData(CpuExecutionMode.ThreadPool)]
    public void Async9(CpuExecutionMode mode)
    {
        var module = new CpuPipelineModule("cpu");
        using CpuPipelineBuilder<int> builder = module.CreateBuilder<int>("program");
        CpuValue<int> output = builder.SubPipeline("child", builder.Input, child =>
        {
            CpuValue<int> v1 = child.Input;
            CpuValue<string> v2 = child.Stage("p2", child.Input, static value => "two");
            CpuValue<long> v3 = child.Stage("p3", child.Input, static value => 3L);
            CpuValue<decimal> v4 = child.Stage("p4", child.Input, static value => 4m);
            CpuValue<double> v5 = child.Stage("p5", child.Input, static value => 5.0);
            CpuValue<bool> v6 = child.Stage("p6", child.Input, static value => true);
            CpuValue<char> v7 = child.Stage("p7", child.Input, static value => 'g');
            CpuValue<Guid> v8 = child.Stage("p8", child.Input, static value => Guid.Empty);
            CpuValue<DateTime> v9 = child.Stage("p9", child.Input, static value => DateTime.UnixEpoch);
            CpuValue<int> selected = child.StageAsync("join", v1, v2, v3, v4, v5, v6, v7, v8, v9, static (a1, a2, a3, a4, a5, a6, a7, a8, a9, token) =>
            {
                Assert.Equal("two", a2);
                Assert.Equal(3L, a3);
                Assert.Equal(4m, a4);
                Assert.Equal(5.0, a5);
                Assert.True(a6);
                Assert.Equal('g', a7);
                Assert.Equal(Guid.Empty, a8);
                Assert.Equal(DateTime.UnixEpoch, a9);
                return ValueTask.FromResult(a1 + 9);
            });
            return selected;
        });
        using CompiledCpuPipeline<int, int> program = builder.Build(output);
        Assert.Equal(12, program.StageCount);
        Assert.Single(program.SubPipelines);
        Assert.Equal(program.StageCount - 1, program.SubPipelines[0].Stages.Count);
        using var fixture = new CpuFixture(module, mode);
        Assert.Equal(16, fixture.Wait(program.ExecuteAsync(7)));
    }

    /// <summary>Executes the 10-argument sync overload without packing or runtime dispatch.</summary>
    /// <param name="mode">One-worker backend.</param>
    [Theory]
    [InlineData(CpuExecutionMode.Cooperative)]
    [InlineData(CpuExecutionMode.ThreadPool)]
    public void Sync10(CpuExecutionMode mode)
    {
        var module = new CpuPipelineModule("cpu");
        object marker = new();
        using CpuPipelineBuilder<int> builder = module.CreateBuilder<int>("program");
        CpuValue<int> output = builder.SubPipeline("child", builder.Input, child =>
        {
            CpuValue<int> v1 = child.Input;
            CpuValue<string> v2 = child.Stage("p2", child.Input, static value => "two");
            CpuValue<long> v3 = child.Stage("p3", child.Input, static value => 3L);
            CpuValue<decimal> v4 = child.Stage("p4", child.Input, static value => 4m);
            CpuValue<double> v5 = child.Stage("p5", child.Input, static value => 5.0);
            CpuValue<bool> v6 = child.Stage("p6", child.Input, static value => true);
            CpuValue<char> v7 = child.Stage("p7", child.Input, static value => 'g');
            CpuValue<Guid> v8 = child.Stage("p8", child.Input, static value => Guid.Empty);
            CpuValue<DateTime> v9 = child.Stage("p9", child.Input, static value => DateTime.UnixEpoch);
            CpuValue<object> v10 = child.Stage("p10", child.Input, value => marker);
            CpuValue<int> selected = child.Stage("join", v1, v2, v3, v4, v5, v6, v7, v8, v9, v10, (a1, a2, a3, a4, a5, a6, a7, a8, a9, a10) =>
            {
                Assert.Equal("two", a2);
                Assert.Equal(3L, a3);
                Assert.Equal(4m, a4);
                Assert.Equal(5.0, a5);
                Assert.True(a6);
                Assert.Equal('g', a7);
                Assert.Equal(Guid.Empty, a8);
                Assert.Equal(DateTime.UnixEpoch, a9);
                Assert.Same(marker, a10);
                return a1 + 10;
            });
            return selected;
        });
        using CompiledCpuPipeline<int, int> program = builder.Build(output);
        Assert.Equal(13, program.StageCount);
        Assert.Single(program.SubPipelines);
        Assert.Equal(program.StageCount - 1, program.SubPipelines[0].Stages.Count);
        using var fixture = new CpuFixture(module, mode);
        Assert.Equal(17, fixture.Wait(program.ExecuteAsync(7)));
    }

    /// <summary>Executes the 10-argument async overload without packing or runtime dispatch.</summary>
    /// <param name="mode">One-worker backend.</param>
    [Theory]
    [InlineData(CpuExecutionMode.Cooperative)]
    [InlineData(CpuExecutionMode.ThreadPool)]
    public void Async10(CpuExecutionMode mode)
    {
        var module = new CpuPipelineModule("cpu");
        object marker = new();
        using CpuPipelineBuilder<int> builder = module.CreateBuilder<int>("program");
        CpuValue<int> output = builder.SubPipeline("child", builder.Input, child =>
        {
            CpuValue<int> v1 = child.Input;
            CpuValue<string> v2 = child.Stage("p2", child.Input, static value => "two");
            CpuValue<long> v3 = child.Stage("p3", child.Input, static value => 3L);
            CpuValue<decimal> v4 = child.Stage("p4", child.Input, static value => 4m);
            CpuValue<double> v5 = child.Stage("p5", child.Input, static value => 5.0);
            CpuValue<bool> v6 = child.Stage("p6", child.Input, static value => true);
            CpuValue<char> v7 = child.Stage("p7", child.Input, static value => 'g');
            CpuValue<Guid> v8 = child.Stage("p8", child.Input, static value => Guid.Empty);
            CpuValue<DateTime> v9 = child.Stage("p9", child.Input, static value => DateTime.UnixEpoch);
            CpuValue<object> v10 = child.Stage("p10", child.Input, value => marker);
            CpuValue<int> selected = child.StageAsync("join", v1, v2, v3, v4, v5, v6, v7, v8, v9, v10, (a1, a2, a3, a4, a5, a6, a7, a8, a9, a10, token) =>
            {
                Assert.Equal("two", a2);
                Assert.Equal(3L, a3);
                Assert.Equal(4m, a4);
                Assert.Equal(5.0, a5);
                Assert.True(a6);
                Assert.Equal('g', a7);
                Assert.Equal(Guid.Empty, a8);
                Assert.Equal(DateTime.UnixEpoch, a9);
                Assert.Same(marker, a10);
                return ValueTask.FromResult(a1 + 10);
            });
            return selected;
        });
        using CompiledCpuPipeline<int, int> program = builder.Build(output);
        Assert.Equal(13, program.StageCount);
        Assert.Single(program.SubPipelines);
        Assert.Equal(program.StageCount - 1, program.SubPipelines[0].Stages.Count);
        using var fixture = new CpuFixture(module, mode);
        Assert.Equal(17, fixture.Wait(program.ExecuteAsync(7)));
    }
}
