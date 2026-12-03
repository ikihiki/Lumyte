using Xunit;

namespace Lumyte.Pipelines.Execution.Tests;

/// <summary>Direct arities charge exactly one result node and their unique dependency and join capacities.</summary>
public sealed class ArityBudgetTests
{
    /// <summary>Checks exact 3-argument sync capacity and transactional failure.</summary>
    /// <param name="limit">Zero means exact success; other values reduce one capacity by one.</param>
    [Theory]
    [InlineData(0)]
    [InlineData(1)]
    [InlineData(2)]
    [InlineData(3)]
    public void Sync3Budget(int limit)
    {
        var budget = new PipelineBudget { MaxStages = 5 - (limit == 1 ? 1 : 0), MaxEdges = 6 - (limit == 2 ? 1 : 0), MaxControls = limit == 3 ? 0 : 1 };
        var module = new CpuPipelineModule("cpu");
        using CpuPipelineBuilder<int> builder = module.CreateBuilder<int>("bounded", budget);
        CpuValue<int> v1 = builder.Stage("p1", builder.Input, static value => value);
        CpuValue<int> v2 = builder.Stage("p2", builder.Input, static value => value);
        CpuValue<int> v3 = builder.Stage("p3", builder.Input, static value => value);
        CpuValue<int> output;
        if (limit == 0)
        {
            output = builder.Stage("result", v1, v2, v3, static (a1, a2, a3) => a1);
        }
        else
        {
            Assert.Throws<InvalidOperationException>(() => builder.Stage("result", v1, v2, v3, static (a1, a2, a3) => a1));
            output = v1;
        }

        using CompiledCpuPipeline<int, int> program = builder.Build(output);
        Assert.Equal(limit == 0 ? 5 : 4, program.StageCount);
        using var fixture = new CpuFixture(module);
        Assert.Equal(7, fixture.Wait(program.ExecuteAsync(7)));
    }

    /// <summary>Checks exact 3-argument async capacity and transactional failure.</summary>
    /// <param name="limit">Zero means exact success; other values reduce one capacity by one.</param>
    [Theory]
    [InlineData(0)]
    [InlineData(1)]
    [InlineData(2)]
    [InlineData(3)]
    public void Async3Budget(int limit)
    {
        var budget = new PipelineBudget { MaxStages = 5 - (limit == 1 ? 1 : 0), MaxEdges = 6 - (limit == 2 ? 1 : 0), MaxControls = limit == 3 ? 0 : 1 };
        var module = new CpuPipelineModule("cpu");
        using CpuPipelineBuilder<int> builder = module.CreateBuilder<int>("bounded", budget);
        CpuValue<int> v1 = builder.Stage("p1", builder.Input, static value => value);
        CpuValue<int> v2 = builder.Stage("p2", builder.Input, static value => value);
        CpuValue<int> v3 = builder.Stage("p3", builder.Input, static value => value);
        CpuValue<int> output;
        if (limit == 0)
        {
            output = builder.StageAsync("result", v1, v2, v3, static (a1, a2, a3, token) => ValueTask.FromResult(a1));
        }
        else
        {
            Assert.Throws<InvalidOperationException>(() => builder.StageAsync("result", v1, v2, v3, static (a1, a2, a3, token) => ValueTask.FromResult(a1)));
            output = v1;
        }

        using CompiledCpuPipeline<int, int> program = builder.Build(output);
        Assert.Equal(limit == 0 ? 5 : 4, program.StageCount);
        using var fixture = new CpuFixture(module);
        Assert.Equal(7, fixture.Wait(program.ExecuteAsync(7)));
    }

    /// <summary>Checks exact 4-argument sync capacity and transactional failure.</summary>
    /// <param name="limit">Zero means exact success; other values reduce one capacity by one.</param>
    [Theory]
    [InlineData(0)]
    [InlineData(1)]
    [InlineData(2)]
    [InlineData(3)]
    public void Sync4Budget(int limit)
    {
        var budget = new PipelineBudget { MaxStages = 6 - (limit == 1 ? 1 : 0), MaxEdges = 8 - (limit == 2 ? 1 : 0), MaxControls = limit == 3 ? 0 : 1 };
        var module = new CpuPipelineModule("cpu");
        using CpuPipelineBuilder<int> builder = module.CreateBuilder<int>("bounded", budget);
        CpuValue<int> v1 = builder.Stage("p1", builder.Input, static value => value);
        CpuValue<int> v2 = builder.Stage("p2", builder.Input, static value => value);
        CpuValue<int> v3 = builder.Stage("p3", builder.Input, static value => value);
        CpuValue<int> v4 = builder.Stage("p4", builder.Input, static value => value);
        CpuValue<int> output;
        if (limit == 0)
        {
            output = builder.Stage("result", v1, v2, v3, v4, static (a1, a2, a3, a4) => a1);
        }
        else
        {
            Assert.Throws<InvalidOperationException>(() => builder.Stage("result", v1, v2, v3, v4, static (a1, a2, a3, a4) => a1));
            output = v1;
        }

        using CompiledCpuPipeline<int, int> program = builder.Build(output);
        Assert.Equal(limit == 0 ? 6 : 5, program.StageCount);
        using var fixture = new CpuFixture(module);
        Assert.Equal(7, fixture.Wait(program.ExecuteAsync(7)));
    }

    /// <summary>Checks exact 4-argument async capacity and transactional failure.</summary>
    /// <param name="limit">Zero means exact success; other values reduce one capacity by one.</param>
    [Theory]
    [InlineData(0)]
    [InlineData(1)]
    [InlineData(2)]
    [InlineData(3)]
    public void Async4Budget(int limit)
    {
        var budget = new PipelineBudget { MaxStages = 6 - (limit == 1 ? 1 : 0), MaxEdges = 8 - (limit == 2 ? 1 : 0), MaxControls = limit == 3 ? 0 : 1 };
        var module = new CpuPipelineModule("cpu");
        using CpuPipelineBuilder<int> builder = module.CreateBuilder<int>("bounded", budget);
        CpuValue<int> v1 = builder.Stage("p1", builder.Input, static value => value);
        CpuValue<int> v2 = builder.Stage("p2", builder.Input, static value => value);
        CpuValue<int> v3 = builder.Stage("p3", builder.Input, static value => value);
        CpuValue<int> v4 = builder.Stage("p4", builder.Input, static value => value);
        CpuValue<int> output;
        if (limit == 0)
        {
            output = builder.StageAsync("result", v1, v2, v3, v4, static (a1, a2, a3, a4, token) => ValueTask.FromResult(a1));
        }
        else
        {
            Assert.Throws<InvalidOperationException>(() => builder.StageAsync("result", v1, v2, v3, v4, static (a1, a2, a3, a4, token) => ValueTask.FromResult(a1)));
            output = v1;
        }

        using CompiledCpuPipeline<int, int> program = builder.Build(output);
        Assert.Equal(limit == 0 ? 6 : 5, program.StageCount);
        using var fixture = new CpuFixture(module);
        Assert.Equal(7, fixture.Wait(program.ExecuteAsync(7)));
    }

    /// <summary>Checks exact 5-argument sync capacity and transactional failure.</summary>
    /// <param name="limit">Zero means exact success; other values reduce one capacity by one.</param>
    [Theory]
    [InlineData(0)]
    [InlineData(1)]
    [InlineData(2)]
    [InlineData(3)]
    public void Sync5Budget(int limit)
    {
        var budget = new PipelineBudget { MaxStages = 7 - (limit == 1 ? 1 : 0), MaxEdges = 10 - (limit == 2 ? 1 : 0), MaxControls = limit == 3 ? 0 : 1 };
        var module = new CpuPipelineModule("cpu");
        using CpuPipelineBuilder<int> builder = module.CreateBuilder<int>("bounded", budget);
        CpuValue<int> v1 = builder.Stage("p1", builder.Input, static value => value);
        CpuValue<int> v2 = builder.Stage("p2", builder.Input, static value => value);
        CpuValue<int> v3 = builder.Stage("p3", builder.Input, static value => value);
        CpuValue<int> v4 = builder.Stage("p4", builder.Input, static value => value);
        CpuValue<int> v5 = builder.Stage("p5", builder.Input, static value => value);
        CpuValue<int> output;
        if (limit == 0)
        {
            output = builder.Stage("result", v1, v2, v3, v4, v5, static (a1, a2, a3, a4, a5) => a1);
        }
        else
        {
            Assert.Throws<InvalidOperationException>(() => builder.Stage("result", v1, v2, v3, v4, v5, static (a1, a2, a3, a4, a5) => a1));
            output = v1;
        }

        using CompiledCpuPipeline<int, int> program = builder.Build(output);
        Assert.Equal(limit == 0 ? 7 : 6, program.StageCount);
        using var fixture = new CpuFixture(module);
        Assert.Equal(7, fixture.Wait(program.ExecuteAsync(7)));
    }

    /// <summary>Checks exact 5-argument async capacity and transactional failure.</summary>
    /// <param name="limit">Zero means exact success; other values reduce one capacity by one.</param>
    [Theory]
    [InlineData(0)]
    [InlineData(1)]
    [InlineData(2)]
    [InlineData(3)]
    public void Async5Budget(int limit)
    {
        var budget = new PipelineBudget { MaxStages = 7 - (limit == 1 ? 1 : 0), MaxEdges = 10 - (limit == 2 ? 1 : 0), MaxControls = limit == 3 ? 0 : 1 };
        var module = new CpuPipelineModule("cpu");
        using CpuPipelineBuilder<int> builder = module.CreateBuilder<int>("bounded", budget);
        CpuValue<int> v1 = builder.Stage("p1", builder.Input, static value => value);
        CpuValue<int> v2 = builder.Stage("p2", builder.Input, static value => value);
        CpuValue<int> v3 = builder.Stage("p3", builder.Input, static value => value);
        CpuValue<int> v4 = builder.Stage("p4", builder.Input, static value => value);
        CpuValue<int> v5 = builder.Stage("p5", builder.Input, static value => value);
        CpuValue<int> output;
        if (limit == 0)
        {
            output = builder.StageAsync("result", v1, v2, v3, v4, v5, static (a1, a2, a3, a4, a5, token) => ValueTask.FromResult(a1));
        }
        else
        {
            Assert.Throws<InvalidOperationException>(() => builder.StageAsync("result", v1, v2, v3, v4, v5, static (a1, a2, a3, a4, a5, token) => ValueTask.FromResult(a1)));
            output = v1;
        }

        using CompiledCpuPipeline<int, int> program = builder.Build(output);
        Assert.Equal(limit == 0 ? 7 : 6, program.StageCount);
        using var fixture = new CpuFixture(module);
        Assert.Equal(7, fixture.Wait(program.ExecuteAsync(7)));
    }

    /// <summary>Checks exact 6-argument sync capacity and transactional failure.</summary>
    /// <param name="limit">Zero means exact success; other values reduce one capacity by one.</param>
    [Theory]
    [InlineData(0)]
    [InlineData(1)]
    [InlineData(2)]
    [InlineData(3)]
    public void Sync6Budget(int limit)
    {
        var budget = new PipelineBudget { MaxStages = 8 - (limit == 1 ? 1 : 0), MaxEdges = 12 - (limit == 2 ? 1 : 0), MaxControls = limit == 3 ? 0 : 1 };
        var module = new CpuPipelineModule("cpu");
        using CpuPipelineBuilder<int> builder = module.CreateBuilder<int>("bounded", budget);
        CpuValue<int> v1 = builder.Stage("p1", builder.Input, static value => value);
        CpuValue<int> v2 = builder.Stage("p2", builder.Input, static value => value);
        CpuValue<int> v3 = builder.Stage("p3", builder.Input, static value => value);
        CpuValue<int> v4 = builder.Stage("p4", builder.Input, static value => value);
        CpuValue<int> v5 = builder.Stage("p5", builder.Input, static value => value);
        CpuValue<int> v6 = builder.Stage("p6", builder.Input, static value => value);
        CpuValue<int> output;
        if (limit == 0)
        {
            output = builder.Stage("result", v1, v2, v3, v4, v5, v6, static (a1, a2, a3, a4, a5, a6) => a1);
        }
        else
        {
            Assert.Throws<InvalidOperationException>(() => builder.Stage("result", v1, v2, v3, v4, v5, v6, static (a1, a2, a3, a4, a5, a6) => a1));
            output = v1;
        }

        using CompiledCpuPipeline<int, int> program = builder.Build(output);
        Assert.Equal(limit == 0 ? 8 : 7, program.StageCount);
        using var fixture = new CpuFixture(module);
        Assert.Equal(7, fixture.Wait(program.ExecuteAsync(7)));
    }

    /// <summary>Checks exact 6-argument async capacity and transactional failure.</summary>
    /// <param name="limit">Zero means exact success; other values reduce one capacity by one.</param>
    [Theory]
    [InlineData(0)]
    [InlineData(1)]
    [InlineData(2)]
    [InlineData(3)]
    public void Async6Budget(int limit)
    {
        var budget = new PipelineBudget { MaxStages = 8 - (limit == 1 ? 1 : 0), MaxEdges = 12 - (limit == 2 ? 1 : 0), MaxControls = limit == 3 ? 0 : 1 };
        var module = new CpuPipelineModule("cpu");
        using CpuPipelineBuilder<int> builder = module.CreateBuilder<int>("bounded", budget);
        CpuValue<int> v1 = builder.Stage("p1", builder.Input, static value => value);
        CpuValue<int> v2 = builder.Stage("p2", builder.Input, static value => value);
        CpuValue<int> v3 = builder.Stage("p3", builder.Input, static value => value);
        CpuValue<int> v4 = builder.Stage("p4", builder.Input, static value => value);
        CpuValue<int> v5 = builder.Stage("p5", builder.Input, static value => value);
        CpuValue<int> v6 = builder.Stage("p6", builder.Input, static value => value);
        CpuValue<int> output;
        if (limit == 0)
        {
            output = builder.StageAsync("result", v1, v2, v3, v4, v5, v6, static (a1, a2, a3, a4, a5, a6, token) => ValueTask.FromResult(a1));
        }
        else
        {
            Assert.Throws<InvalidOperationException>(() => builder.StageAsync("result", v1, v2, v3, v4, v5, v6, static (a1, a2, a3, a4, a5, a6, token) => ValueTask.FromResult(a1)));
            output = v1;
        }

        using CompiledCpuPipeline<int, int> program = builder.Build(output);
        Assert.Equal(limit == 0 ? 8 : 7, program.StageCount);
        using var fixture = new CpuFixture(module);
        Assert.Equal(7, fixture.Wait(program.ExecuteAsync(7)));
    }

    /// <summary>Checks exact 7-argument sync capacity and transactional failure.</summary>
    /// <param name="limit">Zero means exact success; other values reduce one capacity by one.</param>
    [Theory]
    [InlineData(0)]
    [InlineData(1)]
    [InlineData(2)]
    [InlineData(3)]
    public void Sync7Budget(int limit)
    {
        var budget = new PipelineBudget { MaxStages = 9 - (limit == 1 ? 1 : 0), MaxEdges = 14 - (limit == 2 ? 1 : 0), MaxControls = limit == 3 ? 0 : 1 };
        var module = new CpuPipelineModule("cpu");
        using CpuPipelineBuilder<int> builder = module.CreateBuilder<int>("bounded", budget);
        CpuValue<int> v1 = builder.Stage("p1", builder.Input, static value => value);
        CpuValue<int> v2 = builder.Stage("p2", builder.Input, static value => value);
        CpuValue<int> v3 = builder.Stage("p3", builder.Input, static value => value);
        CpuValue<int> v4 = builder.Stage("p4", builder.Input, static value => value);
        CpuValue<int> v5 = builder.Stage("p5", builder.Input, static value => value);
        CpuValue<int> v6 = builder.Stage("p6", builder.Input, static value => value);
        CpuValue<int> v7 = builder.Stage("p7", builder.Input, static value => value);
        CpuValue<int> output;
        if (limit == 0)
        {
            output = builder.Stage("result", v1, v2, v3, v4, v5, v6, v7, static (a1, a2, a3, a4, a5, a6, a7) => a1);
        }
        else
        {
            Assert.Throws<InvalidOperationException>(() => builder.Stage("result", v1, v2, v3, v4, v5, v6, v7, static (a1, a2, a3, a4, a5, a6, a7) => a1));
            output = v1;
        }

        using CompiledCpuPipeline<int, int> program = builder.Build(output);
        Assert.Equal(limit == 0 ? 9 : 8, program.StageCount);
        using var fixture = new CpuFixture(module);
        Assert.Equal(7, fixture.Wait(program.ExecuteAsync(7)));
    }

    /// <summary>Checks exact 7-argument async capacity and transactional failure.</summary>
    /// <param name="limit">Zero means exact success; other values reduce one capacity by one.</param>
    [Theory]
    [InlineData(0)]
    [InlineData(1)]
    [InlineData(2)]
    [InlineData(3)]
    public void Async7Budget(int limit)
    {
        var budget = new PipelineBudget { MaxStages = 9 - (limit == 1 ? 1 : 0), MaxEdges = 14 - (limit == 2 ? 1 : 0), MaxControls = limit == 3 ? 0 : 1 };
        var module = new CpuPipelineModule("cpu");
        using CpuPipelineBuilder<int> builder = module.CreateBuilder<int>("bounded", budget);
        CpuValue<int> v1 = builder.Stage("p1", builder.Input, static value => value);
        CpuValue<int> v2 = builder.Stage("p2", builder.Input, static value => value);
        CpuValue<int> v3 = builder.Stage("p3", builder.Input, static value => value);
        CpuValue<int> v4 = builder.Stage("p4", builder.Input, static value => value);
        CpuValue<int> v5 = builder.Stage("p5", builder.Input, static value => value);
        CpuValue<int> v6 = builder.Stage("p6", builder.Input, static value => value);
        CpuValue<int> v7 = builder.Stage("p7", builder.Input, static value => value);
        CpuValue<int> output;
        if (limit == 0)
        {
            output = builder.StageAsync("result", v1, v2, v3, v4, v5, v6, v7, static (a1, a2, a3, a4, a5, a6, a7, token) => ValueTask.FromResult(a1));
        }
        else
        {
            Assert.Throws<InvalidOperationException>(() => builder.StageAsync("result", v1, v2, v3, v4, v5, v6, v7, static (a1, a2, a3, a4, a5, a6, a7, token) => ValueTask.FromResult(a1)));
            output = v1;
        }

        using CompiledCpuPipeline<int, int> program = builder.Build(output);
        Assert.Equal(limit == 0 ? 9 : 8, program.StageCount);
        using var fixture = new CpuFixture(module);
        Assert.Equal(7, fixture.Wait(program.ExecuteAsync(7)));
    }

    /// <summary>Checks exact 8-argument sync capacity and transactional failure.</summary>
    /// <param name="limit">Zero means exact success; other values reduce one capacity by one.</param>
    [Theory]
    [InlineData(0)]
    [InlineData(1)]
    [InlineData(2)]
    [InlineData(3)]
    public void Sync8Budget(int limit)
    {
        var budget = new PipelineBudget { MaxStages = 10 - (limit == 1 ? 1 : 0), MaxEdges = 16 - (limit == 2 ? 1 : 0), MaxControls = limit == 3 ? 0 : 1 };
        var module = new CpuPipelineModule("cpu");
        using CpuPipelineBuilder<int> builder = module.CreateBuilder<int>("bounded", budget);
        CpuValue<int> v1 = builder.Stage("p1", builder.Input, static value => value);
        CpuValue<int> v2 = builder.Stage("p2", builder.Input, static value => value);
        CpuValue<int> v3 = builder.Stage("p3", builder.Input, static value => value);
        CpuValue<int> v4 = builder.Stage("p4", builder.Input, static value => value);
        CpuValue<int> v5 = builder.Stage("p5", builder.Input, static value => value);
        CpuValue<int> v6 = builder.Stage("p6", builder.Input, static value => value);
        CpuValue<int> v7 = builder.Stage("p7", builder.Input, static value => value);
        CpuValue<int> v8 = builder.Stage("p8", builder.Input, static value => value);
        CpuValue<int> output;
        if (limit == 0)
        {
            output = builder.Stage("result", v1, v2, v3, v4, v5, v6, v7, v8, static (a1, a2, a3, a4, a5, a6, a7, a8) => a1);
        }
        else
        {
            Assert.Throws<InvalidOperationException>(() => builder.Stage("result", v1, v2, v3, v4, v5, v6, v7, v8, static (a1, a2, a3, a4, a5, a6, a7, a8) => a1));
            output = v1;
        }

        using CompiledCpuPipeline<int, int> program = builder.Build(output);
        Assert.Equal(limit == 0 ? 10 : 9, program.StageCount);
        using var fixture = new CpuFixture(module);
        Assert.Equal(7, fixture.Wait(program.ExecuteAsync(7)));
    }

    /// <summary>Checks exact 8-argument async capacity and transactional failure.</summary>
    /// <param name="limit">Zero means exact success; other values reduce one capacity by one.</param>
    [Theory]
    [InlineData(0)]
    [InlineData(1)]
    [InlineData(2)]
    [InlineData(3)]
    public void Async8Budget(int limit)
    {
        var budget = new PipelineBudget { MaxStages = 10 - (limit == 1 ? 1 : 0), MaxEdges = 16 - (limit == 2 ? 1 : 0), MaxControls = limit == 3 ? 0 : 1 };
        var module = new CpuPipelineModule("cpu");
        using CpuPipelineBuilder<int> builder = module.CreateBuilder<int>("bounded", budget);
        CpuValue<int> v1 = builder.Stage("p1", builder.Input, static value => value);
        CpuValue<int> v2 = builder.Stage("p2", builder.Input, static value => value);
        CpuValue<int> v3 = builder.Stage("p3", builder.Input, static value => value);
        CpuValue<int> v4 = builder.Stage("p4", builder.Input, static value => value);
        CpuValue<int> v5 = builder.Stage("p5", builder.Input, static value => value);
        CpuValue<int> v6 = builder.Stage("p6", builder.Input, static value => value);
        CpuValue<int> v7 = builder.Stage("p7", builder.Input, static value => value);
        CpuValue<int> v8 = builder.Stage("p8", builder.Input, static value => value);
        CpuValue<int> output;
        if (limit == 0)
        {
            output = builder.StageAsync("result", v1, v2, v3, v4, v5, v6, v7, v8, static (a1, a2, a3, a4, a5, a6, a7, a8, token) => ValueTask.FromResult(a1));
        }
        else
        {
            Assert.Throws<InvalidOperationException>(() => builder.StageAsync("result", v1, v2, v3, v4, v5, v6, v7, v8, static (a1, a2, a3, a4, a5, a6, a7, a8, token) => ValueTask.FromResult(a1)));
            output = v1;
        }

        using CompiledCpuPipeline<int, int> program = builder.Build(output);
        Assert.Equal(limit == 0 ? 10 : 9, program.StageCount);
        using var fixture = new CpuFixture(module);
        Assert.Equal(7, fixture.Wait(program.ExecuteAsync(7)));
    }

    /// <summary>Checks exact 9-argument sync capacity and transactional failure.</summary>
    /// <param name="limit">Zero means exact success; other values reduce one capacity by one.</param>
    [Theory]
    [InlineData(0)]
    [InlineData(1)]
    [InlineData(2)]
    [InlineData(3)]
    public void Sync9Budget(int limit)
    {
        var budget = new PipelineBudget { MaxStages = 11 - (limit == 1 ? 1 : 0), MaxEdges = 18 - (limit == 2 ? 1 : 0), MaxControls = limit == 3 ? 0 : 1 };
        var module = new CpuPipelineModule("cpu");
        using CpuPipelineBuilder<int> builder = module.CreateBuilder<int>("bounded", budget);
        CpuValue<int> v1 = builder.Stage("p1", builder.Input, static value => value);
        CpuValue<int> v2 = builder.Stage("p2", builder.Input, static value => value);
        CpuValue<int> v3 = builder.Stage("p3", builder.Input, static value => value);
        CpuValue<int> v4 = builder.Stage("p4", builder.Input, static value => value);
        CpuValue<int> v5 = builder.Stage("p5", builder.Input, static value => value);
        CpuValue<int> v6 = builder.Stage("p6", builder.Input, static value => value);
        CpuValue<int> v7 = builder.Stage("p7", builder.Input, static value => value);
        CpuValue<int> v8 = builder.Stage("p8", builder.Input, static value => value);
        CpuValue<int> v9 = builder.Stage("p9", builder.Input, static value => value);
        CpuValue<int> output;
        if (limit == 0)
        {
            output = builder.Stage("result", v1, v2, v3, v4, v5, v6, v7, v8, v9, static (a1, a2, a3, a4, a5, a6, a7, a8, a9) => a1);
        }
        else
        {
            Assert.Throws<InvalidOperationException>(() => builder.Stage("result", v1, v2, v3, v4, v5, v6, v7, v8, v9, static (a1, a2, a3, a4, a5, a6, a7, a8, a9) => a1));
            output = v1;
        }

        using CompiledCpuPipeline<int, int> program = builder.Build(output);
        Assert.Equal(limit == 0 ? 11 : 10, program.StageCount);
        using var fixture = new CpuFixture(module);
        Assert.Equal(7, fixture.Wait(program.ExecuteAsync(7)));
    }

    /// <summary>Checks exact 9-argument async capacity and transactional failure.</summary>
    /// <param name="limit">Zero means exact success; other values reduce one capacity by one.</param>
    [Theory]
    [InlineData(0)]
    [InlineData(1)]
    [InlineData(2)]
    [InlineData(3)]
    public void Async9Budget(int limit)
    {
        var budget = new PipelineBudget { MaxStages = 11 - (limit == 1 ? 1 : 0), MaxEdges = 18 - (limit == 2 ? 1 : 0), MaxControls = limit == 3 ? 0 : 1 };
        var module = new CpuPipelineModule("cpu");
        using CpuPipelineBuilder<int> builder = module.CreateBuilder<int>("bounded", budget);
        CpuValue<int> v1 = builder.Stage("p1", builder.Input, static value => value);
        CpuValue<int> v2 = builder.Stage("p2", builder.Input, static value => value);
        CpuValue<int> v3 = builder.Stage("p3", builder.Input, static value => value);
        CpuValue<int> v4 = builder.Stage("p4", builder.Input, static value => value);
        CpuValue<int> v5 = builder.Stage("p5", builder.Input, static value => value);
        CpuValue<int> v6 = builder.Stage("p6", builder.Input, static value => value);
        CpuValue<int> v7 = builder.Stage("p7", builder.Input, static value => value);
        CpuValue<int> v8 = builder.Stage("p8", builder.Input, static value => value);
        CpuValue<int> v9 = builder.Stage("p9", builder.Input, static value => value);
        CpuValue<int> output;
        if (limit == 0)
        {
            output = builder.StageAsync("result", v1, v2, v3, v4, v5, v6, v7, v8, v9, static (a1, a2, a3, a4, a5, a6, a7, a8, a9, token) => ValueTask.FromResult(a1));
        }
        else
        {
            Assert.Throws<InvalidOperationException>(() => builder.StageAsync("result", v1, v2, v3, v4, v5, v6, v7, v8, v9, static (a1, a2, a3, a4, a5, a6, a7, a8, a9, token) => ValueTask.FromResult(a1)));
            output = v1;
        }

        using CompiledCpuPipeline<int, int> program = builder.Build(output);
        Assert.Equal(limit == 0 ? 11 : 10, program.StageCount);
        using var fixture = new CpuFixture(module);
        Assert.Equal(7, fixture.Wait(program.ExecuteAsync(7)));
    }

    /// <summary>Checks exact 10-argument sync capacity and transactional failure.</summary>
    /// <param name="limit">Zero means exact success; other values reduce one capacity by one.</param>
    [Theory]
    [InlineData(0)]
    [InlineData(1)]
    [InlineData(2)]
    [InlineData(3)]
    public void Sync10Budget(int limit)
    {
        var budget = new PipelineBudget { MaxStages = 12 - (limit == 1 ? 1 : 0), MaxEdges = 20 - (limit == 2 ? 1 : 0), MaxControls = limit == 3 ? 0 : 1 };
        var module = new CpuPipelineModule("cpu");
        using CpuPipelineBuilder<int> builder = module.CreateBuilder<int>("bounded", budget);
        CpuValue<int> v1 = builder.Stage("p1", builder.Input, static value => value);
        CpuValue<int> v2 = builder.Stage("p2", builder.Input, static value => value);
        CpuValue<int> v3 = builder.Stage("p3", builder.Input, static value => value);
        CpuValue<int> v4 = builder.Stage("p4", builder.Input, static value => value);
        CpuValue<int> v5 = builder.Stage("p5", builder.Input, static value => value);
        CpuValue<int> v6 = builder.Stage("p6", builder.Input, static value => value);
        CpuValue<int> v7 = builder.Stage("p7", builder.Input, static value => value);
        CpuValue<int> v8 = builder.Stage("p8", builder.Input, static value => value);
        CpuValue<int> v9 = builder.Stage("p9", builder.Input, static value => value);
        CpuValue<int> v10 = builder.Stage("p10", builder.Input, static value => value);
        CpuValue<int> output;
        if (limit == 0)
        {
            output = builder.Stage("result", v1, v2, v3, v4, v5, v6, v7, v8, v9, v10, static (a1, a2, a3, a4, a5, a6, a7, a8, a9, a10) => a1);
        }
        else
        {
            Assert.Throws<InvalidOperationException>(() => builder.Stage("result", v1, v2, v3, v4, v5, v6, v7, v8, v9, v10, static (a1, a2, a3, a4, a5, a6, a7, a8, a9, a10) => a1));
            output = v1;
        }

        using CompiledCpuPipeline<int, int> program = builder.Build(output);
        Assert.Equal(limit == 0 ? 12 : 11, program.StageCount);
        using var fixture = new CpuFixture(module);
        Assert.Equal(7, fixture.Wait(program.ExecuteAsync(7)));
    }

    /// <summary>Checks exact 10-argument async capacity and transactional failure.</summary>
    /// <param name="limit">Zero means exact success; other values reduce one capacity by one.</param>
    [Theory]
    [InlineData(0)]
    [InlineData(1)]
    [InlineData(2)]
    [InlineData(3)]
    public void Async10Budget(int limit)
    {
        var budget = new PipelineBudget { MaxStages = 12 - (limit == 1 ? 1 : 0), MaxEdges = 20 - (limit == 2 ? 1 : 0), MaxControls = limit == 3 ? 0 : 1 };
        var module = new CpuPipelineModule("cpu");
        using CpuPipelineBuilder<int> builder = module.CreateBuilder<int>("bounded", budget);
        CpuValue<int> v1 = builder.Stage("p1", builder.Input, static value => value);
        CpuValue<int> v2 = builder.Stage("p2", builder.Input, static value => value);
        CpuValue<int> v3 = builder.Stage("p3", builder.Input, static value => value);
        CpuValue<int> v4 = builder.Stage("p4", builder.Input, static value => value);
        CpuValue<int> v5 = builder.Stage("p5", builder.Input, static value => value);
        CpuValue<int> v6 = builder.Stage("p6", builder.Input, static value => value);
        CpuValue<int> v7 = builder.Stage("p7", builder.Input, static value => value);
        CpuValue<int> v8 = builder.Stage("p8", builder.Input, static value => value);
        CpuValue<int> v9 = builder.Stage("p9", builder.Input, static value => value);
        CpuValue<int> v10 = builder.Stage("p10", builder.Input, static value => value);
        CpuValue<int> output;
        if (limit == 0)
        {
            output = builder.StageAsync("result", v1, v2, v3, v4, v5, v6, v7, v8, v9, v10, static (a1, a2, a3, a4, a5, a6, a7, a8, a9, a10, token) => ValueTask.FromResult(a1));
        }
        else
        {
            Assert.Throws<InvalidOperationException>(() => builder.StageAsync("result", v1, v2, v3, v4, v5, v6, v7, v8, v9, v10, static (a1, a2, a3, a4, a5, a6, a7, a8, a9, a10, token) => ValueTask.FromResult(a1)));
            output = v1;
        }

        using CompiledCpuPipeline<int, int> program = builder.Build(output);
        Assert.Equal(limit == 0 ? 12 : 11, program.StageCount);
        using var fixture = new CpuFixture(module);
        Assert.Equal(7, fixture.Wait(program.ExecuteAsync(7)));
    }
}
