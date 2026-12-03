using Lumyte.Execution;
using Xunit;

namespace Lumyte.Pipelines.Execution.Tests;

/// <summary>All strongly typed synchronous node families execute directly in a single command.</summary>
public sealed class SingleCommandArityTests
{
    /// <summary>Runs heterogeneous arity 1 inline without packing.</summary>
    /// <param name="mode">Backend.</param>
    [Theory]
    [InlineData(CpuExecutionMode.Cooperative)]
    [InlineData(CpuExecutionMode.ThreadPool)]
    public void Inline1(CpuExecutionMode mode)
    {
        var module = new CpuPipelineModule("cpu");
        using CpuPipelineBuilder<int> builder = module.CreateBuilder<int>("arity");
        Func<CpuSubPipelineBuilder<int>, CpuValue<int>> configure = child =>
        {
            CpuValue<int> v1 = child.Input;
            return child.Stage("join", v1, static (a1) =>
            {
                Assert.IsType<CpuBoundaryRunner>(CpuCommandContext.Identity);
                return a1 + 1;
            });
        };
        CpuValue<int> output = builder.SubPipeline("child", builder.Input, configure, CpuSubPipelineExecutionMode.SingleCommand);
        using CompiledCpuPipeline<int, int> program = builder.Build(output);
        Assert.Equal(4, program.StageCount);
        Assert.Equal(2, program.DispatchStageCount);
        using var fixture = new CpuFixture(module, mode, mode == CpuExecutionMode.Cooperative ? 1 : 3);
        Assert.Equal(8, fixture.Wait(program.ExecuteAsync(7)));
    }

    /// <summary>Runs heterogeneous arity 2 inline without packing.</summary>
    /// <param name="mode">Backend.</param>
    [Theory]
    [InlineData(CpuExecutionMode.Cooperative)]
    [InlineData(CpuExecutionMode.ThreadPool)]
    public void Inline2(CpuExecutionMode mode)
    {
        var module = new CpuPipelineModule("cpu");
        using CpuPipelineBuilder<int> builder = module.CreateBuilder<int>("arity");
        Func<CpuSubPipelineBuilder<int>, CpuValue<int>> configure = child =>
        {
            CpuValue<int> v1 = child.Input;
            CpuValue<string> v2 = child.Stage("p2", child.Input, static value => "two");
            return child.Stage("join", v1, v2, static (a1, a2) =>
            {
                Assert.IsType<CpuBoundaryRunner>(CpuCommandContext.Identity);
                Assert.Equal("two", a2);
                return a1 + 2;
            });
        };
        CpuValue<int> output = builder.SubPipeline("child", builder.Input, configure, CpuSubPipelineExecutionMode.SingleCommand);
        using CompiledCpuPipeline<int, int> program = builder.Build(output);
        Assert.Equal(5, program.StageCount);
        Assert.Equal(2, program.DispatchStageCount);
        using var fixture = new CpuFixture(module, mode, mode == CpuExecutionMode.Cooperative ? 1 : 3);
        Assert.Equal(9, fixture.Wait(program.ExecuteAsync(7)));
    }

    /// <summary>Runs heterogeneous arity 3 inline without packing.</summary>
    /// <param name="mode">Backend.</param>
    [Theory]
    [InlineData(CpuExecutionMode.Cooperative)]
    [InlineData(CpuExecutionMode.ThreadPool)]
    public void Inline3(CpuExecutionMode mode)
    {
        var module = new CpuPipelineModule("cpu");
        using CpuPipelineBuilder<int> builder = module.CreateBuilder<int>("arity");
        Func<CpuSubPipelineBuilder<int>, CpuValue<int>> configure = child =>
        {
            CpuValue<int> v1 = child.Input;
            CpuValue<string> v2 = child.Stage("p2", child.Input, static value => "two");
            CpuValue<long> v3 = child.Stage("p3", child.Input, static value => 3L);
            return child.Stage("join", v1, v2, v3, static (a1, a2, a3) =>
            {
                Assert.IsType<CpuBoundaryRunner>(CpuCommandContext.Identity);
                Assert.Equal("two", a2);
                Assert.Equal(3L, a3);
                return a1 + 3;
            });
        };
        CpuValue<int> output = builder.SubPipeline("child", builder.Input, configure, CpuSubPipelineExecutionMode.SingleCommand);
        using CompiledCpuPipeline<int, int> program = builder.Build(output);
        Assert.Equal(6, program.StageCount);
        Assert.Equal(2, program.DispatchStageCount);
        using var fixture = new CpuFixture(module, mode, mode == CpuExecutionMode.Cooperative ? 1 : 3);
        Assert.Equal(10, fixture.Wait(program.ExecuteAsync(7)));
    }

    /// <summary>Runs heterogeneous arity 4 inline without packing.</summary>
    /// <param name="mode">Backend.</param>
    [Theory]
    [InlineData(CpuExecutionMode.Cooperative)]
    [InlineData(CpuExecutionMode.ThreadPool)]
    public void Inline4(CpuExecutionMode mode)
    {
        var module = new CpuPipelineModule("cpu");
        using CpuPipelineBuilder<int> builder = module.CreateBuilder<int>("arity");
        Func<CpuSubPipelineBuilder<int>, CpuValue<int>> configure = child =>
        {
            CpuValue<int> v1 = child.Input;
            CpuValue<string> v2 = child.Stage("p2", child.Input, static value => "two");
            CpuValue<long> v3 = child.Stage("p3", child.Input, static value => 3L);
            CpuValue<decimal> v4 = child.Stage("p4", child.Input, static value => 4m);
            return child.Stage("join", v1, v2, v3, v4, static (a1, a2, a3, a4) =>
            {
                Assert.IsType<CpuBoundaryRunner>(CpuCommandContext.Identity);
                Assert.Equal("two", a2);
                Assert.Equal(3L, a3);
                Assert.Equal(4m, a4);
                return a1 + 4;
            });
        };
        CpuValue<int> output = builder.SubPipeline("child", builder.Input, configure, CpuSubPipelineExecutionMode.SingleCommand);
        using CompiledCpuPipeline<int, int> program = builder.Build(output);
        Assert.Equal(7, program.StageCount);
        Assert.Equal(2, program.DispatchStageCount);
        using var fixture = new CpuFixture(module, mode, mode == CpuExecutionMode.Cooperative ? 1 : 3);
        Assert.Equal(11, fixture.Wait(program.ExecuteAsync(7)));
    }

    /// <summary>Runs heterogeneous arity 5 inline without packing.</summary>
    /// <param name="mode">Backend.</param>
    [Theory]
    [InlineData(CpuExecutionMode.Cooperative)]
    [InlineData(CpuExecutionMode.ThreadPool)]
    public void Inline5(CpuExecutionMode mode)
    {
        var module = new CpuPipelineModule("cpu");
        using CpuPipelineBuilder<int> builder = module.CreateBuilder<int>("arity");
        Func<CpuSubPipelineBuilder<int>, CpuValue<int>> configure = child =>
        {
            CpuValue<int> v1 = child.Input;
            CpuValue<string> v2 = child.Stage("p2", child.Input, static value => "two");
            CpuValue<long> v3 = child.Stage("p3", child.Input, static value => 3L);
            CpuValue<decimal> v4 = child.Stage("p4", child.Input, static value => 4m);
            CpuValue<double> v5 = child.Stage("p5", child.Input, static value => 5.0);
            return child.Stage("join", v1, v2, v3, v4, v5, static (a1, a2, a3, a4, a5) =>
            {
                Assert.IsType<CpuBoundaryRunner>(CpuCommandContext.Identity);
                Assert.Equal("two", a2);
                Assert.Equal(3L, a3);
                Assert.Equal(4m, a4);
                Assert.Equal(5.0, a5);
                return a1 + 5;
            });
        };
        CpuValue<int> output = builder.SubPipeline("child", builder.Input, configure, CpuSubPipelineExecutionMode.SingleCommand);
        using CompiledCpuPipeline<int, int> program = builder.Build(output);
        Assert.Equal(8, program.StageCount);
        Assert.Equal(2, program.DispatchStageCount);
        using var fixture = new CpuFixture(module, mode, mode == CpuExecutionMode.Cooperative ? 1 : 3);
        Assert.Equal(12, fixture.Wait(program.ExecuteAsync(7)));
    }

    /// <summary>Runs heterogeneous arity 6 inline without packing.</summary>
    /// <param name="mode">Backend.</param>
    [Theory]
    [InlineData(CpuExecutionMode.Cooperative)]
    [InlineData(CpuExecutionMode.ThreadPool)]
    public void Inline6(CpuExecutionMode mode)
    {
        var module = new CpuPipelineModule("cpu");
        using CpuPipelineBuilder<int> builder = module.CreateBuilder<int>("arity");
        Func<CpuSubPipelineBuilder<int>, CpuValue<int>> configure = child =>
        {
            CpuValue<int> v1 = child.Input;
            CpuValue<string> v2 = child.Stage("p2", child.Input, static value => "two");
            CpuValue<long> v3 = child.Stage("p3", child.Input, static value => 3L);
            CpuValue<decimal> v4 = child.Stage("p4", child.Input, static value => 4m);
            CpuValue<double> v5 = child.Stage("p5", child.Input, static value => 5.0);
            CpuValue<bool> v6 = child.Stage("p6", child.Input, static value => true);
            return child.Stage("join", v1, v2, v3, v4, v5, v6, static (a1, a2, a3, a4, a5, a6) =>
            {
                Assert.IsType<CpuBoundaryRunner>(CpuCommandContext.Identity);
                Assert.Equal("two", a2);
                Assert.Equal(3L, a3);
                Assert.Equal(4m, a4);
                Assert.Equal(5.0, a5);
                Assert.True(a6);
                return a1 + 6;
            });
        };
        CpuValue<int> output = builder.SubPipeline("child", builder.Input, configure, CpuSubPipelineExecutionMode.SingleCommand);
        using CompiledCpuPipeline<int, int> program = builder.Build(output);
        Assert.Equal(9, program.StageCount);
        Assert.Equal(2, program.DispatchStageCount);
        using var fixture = new CpuFixture(module, mode, mode == CpuExecutionMode.Cooperative ? 1 : 3);
        Assert.Equal(13, fixture.Wait(program.ExecuteAsync(7)));
    }

    /// <summary>Runs heterogeneous arity 7 inline without packing.</summary>
    /// <param name="mode">Backend.</param>
    [Theory]
    [InlineData(CpuExecutionMode.Cooperative)]
    [InlineData(CpuExecutionMode.ThreadPool)]
    public void Inline7(CpuExecutionMode mode)
    {
        var module = new CpuPipelineModule("cpu");
        using CpuPipelineBuilder<int> builder = module.CreateBuilder<int>("arity");
        Func<CpuSubPipelineBuilder<int>, CpuValue<int>> configure = child =>
        {
            CpuValue<int> v1 = child.Input;
            CpuValue<string> v2 = child.Stage("p2", child.Input, static value => "two");
            CpuValue<long> v3 = child.Stage("p3", child.Input, static value => 3L);
            CpuValue<decimal> v4 = child.Stage("p4", child.Input, static value => 4m);
            CpuValue<double> v5 = child.Stage("p5", child.Input, static value => 5.0);
            CpuValue<bool> v6 = child.Stage("p6", child.Input, static value => true);
            CpuValue<char> v7 = child.Stage("p7", child.Input, static value => 'g');
            return child.Stage("join", v1, v2, v3, v4, v5, v6, v7, static (a1, a2, a3, a4, a5, a6, a7) =>
            {
                Assert.IsType<CpuBoundaryRunner>(CpuCommandContext.Identity);
                Assert.Equal("two", a2);
                Assert.Equal(3L, a3);
                Assert.Equal(4m, a4);
                Assert.Equal(5.0, a5);
                Assert.True(a6);
                Assert.Equal('g', a7);
                return a1 + 7;
            });
        };
        CpuValue<int> output = builder.SubPipeline("child", builder.Input, configure, CpuSubPipelineExecutionMode.SingleCommand);
        using CompiledCpuPipeline<int, int> program = builder.Build(output);
        Assert.Equal(10, program.StageCount);
        Assert.Equal(2, program.DispatchStageCount);
        using var fixture = new CpuFixture(module, mode, mode == CpuExecutionMode.Cooperative ? 1 : 3);
        Assert.Equal(14, fixture.Wait(program.ExecuteAsync(7)));
    }

    /// <summary>Runs heterogeneous arity 8 inline without packing.</summary>
    /// <param name="mode">Backend.</param>
    [Theory]
    [InlineData(CpuExecutionMode.Cooperative)]
    [InlineData(CpuExecutionMode.ThreadPool)]
    public void Inline8(CpuExecutionMode mode)
    {
        var module = new CpuPipelineModule("cpu");
        using CpuPipelineBuilder<int> builder = module.CreateBuilder<int>("arity");
        Func<CpuSubPipelineBuilder<int>, CpuValue<int>> configure = child =>
        {
            CpuValue<int> v1 = child.Input;
            CpuValue<string> v2 = child.Stage("p2", child.Input, static value => "two");
            CpuValue<long> v3 = child.Stage("p3", child.Input, static value => 3L);
            CpuValue<decimal> v4 = child.Stage("p4", child.Input, static value => 4m);
            CpuValue<double> v5 = child.Stage("p5", child.Input, static value => 5.0);
            CpuValue<bool> v6 = child.Stage("p6", child.Input, static value => true);
            CpuValue<char> v7 = child.Stage("p7", child.Input, static value => 'g');
            CpuValue<Guid> v8 = child.Stage("p8", child.Input, static value => Guid.Empty);
            return child.Stage("join", v1, v2, v3, v4, v5, v6, v7, v8, static (a1, a2, a3, a4, a5, a6, a7, a8) =>
            {
                Assert.IsType<CpuBoundaryRunner>(CpuCommandContext.Identity);
                Assert.Equal("two", a2);
                Assert.Equal(3L, a3);
                Assert.Equal(4m, a4);
                Assert.Equal(5.0, a5);
                Assert.True(a6);
                Assert.Equal('g', a7);
                Assert.Equal(Guid.Empty, a8);
                return a1 + 8;
            });
        };
        CpuValue<int> output = builder.SubPipeline("child", builder.Input, configure, CpuSubPipelineExecutionMode.SingleCommand);
        using CompiledCpuPipeline<int, int> program = builder.Build(output);
        Assert.Equal(11, program.StageCount);
        Assert.Equal(2, program.DispatchStageCount);
        using var fixture = new CpuFixture(module, mode, mode == CpuExecutionMode.Cooperative ? 1 : 3);
        Assert.Equal(15, fixture.Wait(program.ExecuteAsync(7)));
    }

    /// <summary>Runs heterogeneous arity 9 inline without packing.</summary>
    /// <param name="mode">Backend.</param>
    [Theory]
    [InlineData(CpuExecutionMode.Cooperative)]
    [InlineData(CpuExecutionMode.ThreadPool)]
    public void Inline9(CpuExecutionMode mode)
    {
        var module = new CpuPipelineModule("cpu");
        using CpuPipelineBuilder<int> builder = module.CreateBuilder<int>("arity");
        Func<CpuSubPipelineBuilder<int>, CpuValue<int>> configure = child =>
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
            return child.Stage("join", v1, v2, v3, v4, v5, v6, v7, v8, v9, static (a1, a2, a3, a4, a5, a6, a7, a8, a9) =>
            {
                Assert.IsType<CpuBoundaryRunner>(CpuCommandContext.Identity);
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
        };
        CpuValue<int> output = builder.SubPipeline("child", builder.Input, configure, CpuSubPipelineExecutionMode.SingleCommand);
        using CompiledCpuPipeline<int, int> program = builder.Build(output);
        Assert.Equal(12, program.StageCount);
        Assert.Equal(2, program.DispatchStageCount);
        using var fixture = new CpuFixture(module, mode, mode == CpuExecutionMode.Cooperative ? 1 : 3);
        Assert.Equal(16, fixture.Wait(program.ExecuteAsync(7)));
    }

    /// <summary>Runs heterogeneous arity 10 inline without packing.</summary>
    /// <param name="mode">Backend.</param>
    [Theory]
    [InlineData(CpuExecutionMode.Cooperative)]
    [InlineData(CpuExecutionMode.ThreadPool)]
    public void Inline10(CpuExecutionMode mode)
    {
        var module = new CpuPipelineModule("cpu");
        using CpuPipelineBuilder<int> builder = module.CreateBuilder<int>("arity");
        object marker = new();
        Func<CpuSubPipelineBuilder<int>, CpuValue<int>> configure = child =>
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
            return child.Stage("join", v1, v2, v3, v4, v5, v6, v7, v8, v9, v10, (a1, a2, a3, a4, a5, a6, a7, a8, a9, a10) =>
            {
                Assert.IsType<CpuBoundaryRunner>(CpuCommandContext.Identity);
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
        };
        CpuValue<int> output = builder.SubPipeline("child", builder.Input, configure, CpuSubPipelineExecutionMode.SingleCommand);
        using CompiledCpuPipeline<int, int> program = builder.Build(output);
        Assert.Equal(13, program.StageCount);
        Assert.Equal(2, program.DispatchStageCount);
        using var fixture = new CpuFixture(module, mode, mode == CpuExecutionMode.Cooperative ? 1 : 3);
        Assert.Equal(17, fixture.Wait(program.ExecuteAsync(7)));
    }
}
