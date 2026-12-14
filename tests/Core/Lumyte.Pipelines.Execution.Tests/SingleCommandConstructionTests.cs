using Xunit;

namespace Lumyte.Pipelines.Execution.Tests;

/// <summary>SingleCommand rejects asynchronous capability, not merely pending tasks, before publication.</summary>
public sealed class SingleCommandConstructionTests
{
    /// <summary>Rejects a completed asynchronous operation of arity 1, including inactive branches and nested PerStage scopes.</summary>
    [Fact]
    public void RejectsAsync1BeforePublication()
    {
        var module = new CpuPipelineModule("cpu");
        using CpuPipelineBuilder<int> builder = module.CreateBuilder<int>("program");
        Func<CpuSubPipelineBuilder<int>, CpuValue<int>> configure = child =>
        {
            CpuValue<bool> decision = child.Stage("false", child.Input, static _ => false);
            CpuBranch branch = child.Branch("branch", decision);
            return child.StageAsync("async", child.Input, static (a1, token) => ValueTask.FromResult(a1), branch.True);
        };
        Assert.Throws<InvalidOperationException>(() => builder.SubPipeline("child", builder.Input, configure, CpuSubPipelineExecutionMode.SingleCommand));
        Func<CpuSubPipelineBuilder<int>, CpuValue<int>> nested = parent => parent.SubPipeline("nested", parent.Input, configure);
        Assert.Throws<InvalidOperationException>(() => builder.SubPipeline("child", builder.Input, nested, CpuSubPipelineExecutionMode.SingleCommand));
        CpuValue<int> output = builder.SubPipeline("child", builder.Input, static child => child.Input, CpuSubPipelineExecutionMode.SingleCommand);
        using CompiledCpuPipeline<int, int> program = builder.Build(output);
        Assert.Equal(3, program.StageCount);
        Assert.Equal(2, program.DispatchStageCount);
        Assert.Single(program.SubPipelines);
        using var fixture = new CpuFixture(module);
        Assert.Equal(7, fixture.Wait(program.ExecuteAsync(7)));
    }

    /// <summary>Rejects asynchronous arity 1 through two immutable template import levels.</summary>
    [Fact]
    public void RejectsImportedAsync1()
    {
        using var source = new CpuPipelineTemplateBuilder<int>("async");
        CpuTemplateValue<int> asyncOutput = source.StageAsync("async", source.Input, static (a1, token) => ValueTask.FromResult(a1));
        using CpuPipelineTemplate<int, int> asyncTemplate = source.Build(asyncOutput);
        using var outer = new CpuPipelineTemplateBuilder<int>("outer");
        CpuTemplateValue<int> invoked = outer.Invoke("invoke", asyncTemplate, outer.Input);
        using CpuPipelineTemplate<int, int> template = outer.Build(invoked);
        using var target = new CpuPipelineTemplateBuilder<int>("target");
        Func<CpuSubPipelineBuilder<int>, CpuValue<int>> configure = child => child.Invoke("import", template, child.Input);
        Assert.Throws<InvalidOperationException>(() => target.SubPipeline("child", target.Input, configure, CpuSubPipelineExecutionMode.SingleCommand));
        CpuTemplateValue<int> output = target.SubPipeline("child", target.Input, static child => child.Input, CpuSubPipelineExecutionMode.SingleCommand);
        using CpuPipelineTemplate<int, int> result = target.Build(output);
        Assert.Equal(3, result.StageCount);
        Assert.Equal(2, result.DispatchStageCount);
    }

    /// <summary>Rejects a completed asynchronous operation of arity 2, including inactive branches and nested PerStage scopes.</summary>
    [Fact]
    public void RejectsAsync2BeforePublication()
    {
        var module = new CpuPipelineModule("cpu");
        using CpuPipelineBuilder<int> builder = module.CreateBuilder<int>("program");
        Func<CpuSubPipelineBuilder<int>, CpuValue<int>> configure = child =>
        {
            CpuValue<bool> decision = child.Stage("false", child.Input, static _ => false);
            CpuBranch branch = child.Branch("branch", decision);
            return child.StageAsync("async", child.Input, child.Input, static (a1, a2, token) => ValueTask.FromResult(a1), branch.True);
        };
        Assert.Throws<InvalidOperationException>(() => builder.SubPipeline("child", builder.Input, configure, CpuSubPipelineExecutionMode.SingleCommand));
        Func<CpuSubPipelineBuilder<int>, CpuValue<int>> nested = parent => parent.SubPipeline("nested", parent.Input, configure);
        Assert.Throws<InvalidOperationException>(() => builder.SubPipeline("child", builder.Input, nested, CpuSubPipelineExecutionMode.SingleCommand));
        CpuValue<int> output = builder.SubPipeline("child", builder.Input, static child => child.Input, CpuSubPipelineExecutionMode.SingleCommand);
        using CompiledCpuPipeline<int, int> program = builder.Build(output);
        Assert.Equal(3, program.StageCount);
        Assert.Equal(2, program.DispatchStageCount);
        Assert.Single(program.SubPipelines);
        using var fixture = new CpuFixture(module);
        Assert.Equal(7, fixture.Wait(program.ExecuteAsync(7)));
    }

    /// <summary>Rejects asynchronous arity 2 through two immutable template import levels.</summary>
    [Fact]
    public void RejectsImportedAsync2()
    {
        using var source = new CpuPipelineTemplateBuilder<int>("async");
        CpuTemplateValue<int> asyncOutput = source.StageAsync("async", source.Input, source.Input, static (a1, a2, token) => ValueTask.FromResult(a1));
        using CpuPipelineTemplate<int, int> asyncTemplate = source.Build(asyncOutput);
        using var outer = new CpuPipelineTemplateBuilder<int>("outer");
        CpuTemplateValue<int> invoked = outer.Invoke("invoke", asyncTemplate, outer.Input);
        using CpuPipelineTemplate<int, int> template = outer.Build(invoked);
        using var target = new CpuPipelineTemplateBuilder<int>("target");
        Func<CpuSubPipelineBuilder<int>, CpuValue<int>> configure = child => child.Invoke("import", template, child.Input);
        Assert.Throws<InvalidOperationException>(() => target.SubPipeline("child", target.Input, configure, CpuSubPipelineExecutionMode.SingleCommand));
        CpuTemplateValue<int> output = target.SubPipeline("child", target.Input, static child => child.Input, CpuSubPipelineExecutionMode.SingleCommand);
        using CpuPipelineTemplate<int, int> result = target.Build(output);
        Assert.Equal(3, result.StageCount);
        Assert.Equal(2, result.DispatchStageCount);
    }

    /// <summary>Rejects a completed asynchronous operation of arity 3, including inactive branches and nested PerStage scopes.</summary>
    [Fact]
    public void RejectsAsync3BeforePublication()
    {
        var module = new CpuPipelineModule("cpu");
        using CpuPipelineBuilder<int> builder = module.CreateBuilder<int>("program");
        Func<CpuSubPipelineBuilder<int>, CpuValue<int>> configure = child =>
        {
            CpuValue<bool> decision = child.Stage("false", child.Input, static _ => false);
            CpuBranch branch = child.Branch("branch", decision);
            return child.StageAsync("async", child.Input, child.Input, child.Input, static (a1, a2, a3, token) => ValueTask.FromResult(a1), branch.True);
        };
        Assert.Throws<InvalidOperationException>(() => builder.SubPipeline("child", builder.Input, configure, CpuSubPipelineExecutionMode.SingleCommand));
        Func<CpuSubPipelineBuilder<int>, CpuValue<int>> nested = parent => parent.SubPipeline("nested", parent.Input, configure);
        Assert.Throws<InvalidOperationException>(() => builder.SubPipeline("child", builder.Input, nested, CpuSubPipelineExecutionMode.SingleCommand));
        CpuValue<int> output = builder.SubPipeline("child", builder.Input, static child => child.Input, CpuSubPipelineExecutionMode.SingleCommand);
        using CompiledCpuPipeline<int, int> program = builder.Build(output);
        Assert.Equal(3, program.StageCount);
        Assert.Equal(2, program.DispatchStageCount);
        Assert.Single(program.SubPipelines);
        using var fixture = new CpuFixture(module);
        Assert.Equal(7, fixture.Wait(program.ExecuteAsync(7)));
    }

    /// <summary>Rejects asynchronous arity 3 through two immutable template import levels.</summary>
    [Fact]
    public void RejectsImportedAsync3()
    {
        using var source = new CpuPipelineTemplateBuilder<int>("async");
        CpuTemplateValue<int> asyncOutput = source.StageAsync("async", source.Input, source.Input, source.Input, static (a1, a2, a3, token) => ValueTask.FromResult(a1));
        using CpuPipelineTemplate<int, int> asyncTemplate = source.Build(asyncOutput);
        using var outer = new CpuPipelineTemplateBuilder<int>("outer");
        CpuTemplateValue<int> invoked = outer.Invoke("invoke", asyncTemplate, outer.Input);
        using CpuPipelineTemplate<int, int> template = outer.Build(invoked);
        using var target = new CpuPipelineTemplateBuilder<int>("target");
        Func<CpuSubPipelineBuilder<int>, CpuValue<int>> configure = child => child.Invoke("import", template, child.Input);
        Assert.Throws<InvalidOperationException>(() => target.SubPipeline("child", target.Input, configure, CpuSubPipelineExecutionMode.SingleCommand));
        CpuTemplateValue<int> output = target.SubPipeline("child", target.Input, static child => child.Input, CpuSubPipelineExecutionMode.SingleCommand);
        using CpuPipelineTemplate<int, int> result = target.Build(output);
        Assert.Equal(3, result.StageCount);
        Assert.Equal(2, result.DispatchStageCount);
    }

    /// <summary>Rejects a completed asynchronous operation of arity 4, including inactive branches and nested PerStage scopes.</summary>
    [Fact]
    public void RejectsAsync4BeforePublication()
    {
        var module = new CpuPipelineModule("cpu");
        using CpuPipelineBuilder<int> builder = module.CreateBuilder<int>("program");
        Func<CpuSubPipelineBuilder<int>, CpuValue<int>> configure = child =>
        {
            CpuValue<bool> decision = child.Stage("false", child.Input, static _ => false);
            CpuBranch branch = child.Branch("branch", decision);
            return child.StageAsync("async", child.Input, child.Input, child.Input, child.Input, static (a1, a2, a3, a4, token) => ValueTask.FromResult(a1), branch.True);
        };
        Assert.Throws<InvalidOperationException>(() => builder.SubPipeline("child", builder.Input, configure, CpuSubPipelineExecutionMode.SingleCommand));
        Func<CpuSubPipelineBuilder<int>, CpuValue<int>> nested = parent => parent.SubPipeline("nested", parent.Input, configure);
        Assert.Throws<InvalidOperationException>(() => builder.SubPipeline("child", builder.Input, nested, CpuSubPipelineExecutionMode.SingleCommand));
        CpuValue<int> output = builder.SubPipeline("child", builder.Input, static child => child.Input, CpuSubPipelineExecutionMode.SingleCommand);
        using CompiledCpuPipeline<int, int> program = builder.Build(output);
        Assert.Equal(3, program.StageCount);
        Assert.Equal(2, program.DispatchStageCount);
        Assert.Single(program.SubPipelines);
        using var fixture = new CpuFixture(module);
        Assert.Equal(7, fixture.Wait(program.ExecuteAsync(7)));
    }

    /// <summary>Rejects asynchronous arity 4 through two immutable template import levels.</summary>
    [Fact]
    public void RejectsImportedAsync4()
    {
        using var source = new CpuPipelineTemplateBuilder<int>("async");
        CpuTemplateValue<int> asyncOutput = source.StageAsync("async", source.Input, source.Input, source.Input, source.Input, static (a1, a2, a3, a4, token) => ValueTask.FromResult(a1));
        using CpuPipelineTemplate<int, int> asyncTemplate = source.Build(asyncOutput);
        using var outer = new CpuPipelineTemplateBuilder<int>("outer");
        CpuTemplateValue<int> invoked = outer.Invoke("invoke", asyncTemplate, outer.Input);
        using CpuPipelineTemplate<int, int> template = outer.Build(invoked);
        using var target = new CpuPipelineTemplateBuilder<int>("target");
        Func<CpuSubPipelineBuilder<int>, CpuValue<int>> configure = child => child.Invoke("import", template, child.Input);
        Assert.Throws<InvalidOperationException>(() => target.SubPipeline("child", target.Input, configure, CpuSubPipelineExecutionMode.SingleCommand));
        CpuTemplateValue<int> output = target.SubPipeline("child", target.Input, static child => child.Input, CpuSubPipelineExecutionMode.SingleCommand);
        using CpuPipelineTemplate<int, int> result = target.Build(output);
        Assert.Equal(3, result.StageCount);
        Assert.Equal(2, result.DispatchStageCount);
    }

    /// <summary>Rejects a completed asynchronous operation of arity 5, including inactive branches and nested PerStage scopes.</summary>
    [Fact]
    public void RejectsAsync5BeforePublication()
    {
        var module = new CpuPipelineModule("cpu");
        using CpuPipelineBuilder<int> builder = module.CreateBuilder<int>("program");
        Func<CpuSubPipelineBuilder<int>, CpuValue<int>> configure = child =>
        {
            CpuValue<bool> decision = child.Stage("false", child.Input, static _ => false);
            CpuBranch branch = child.Branch("branch", decision);
            return child.StageAsync("async", child.Input, child.Input, child.Input, child.Input, child.Input, static (a1, a2, a3, a4, a5, token) => ValueTask.FromResult(a1), branch.True);
        };
        Assert.Throws<InvalidOperationException>(() => builder.SubPipeline("child", builder.Input, configure, CpuSubPipelineExecutionMode.SingleCommand));
        Func<CpuSubPipelineBuilder<int>, CpuValue<int>> nested = parent => parent.SubPipeline("nested", parent.Input, configure);
        Assert.Throws<InvalidOperationException>(() => builder.SubPipeline("child", builder.Input, nested, CpuSubPipelineExecutionMode.SingleCommand));
        CpuValue<int> output = builder.SubPipeline("child", builder.Input, static child => child.Input, CpuSubPipelineExecutionMode.SingleCommand);
        using CompiledCpuPipeline<int, int> program = builder.Build(output);
        Assert.Equal(3, program.StageCount);
        Assert.Equal(2, program.DispatchStageCount);
        Assert.Single(program.SubPipelines);
        using var fixture = new CpuFixture(module);
        Assert.Equal(7, fixture.Wait(program.ExecuteAsync(7)));
    }

    /// <summary>Rejects asynchronous arity 5 through two immutable template import levels.</summary>
    [Fact]
    public void RejectsImportedAsync5()
    {
        using var source = new CpuPipelineTemplateBuilder<int>("async");
        CpuTemplateValue<int> asyncOutput = source.StageAsync("async", source.Input, source.Input, source.Input, source.Input, source.Input, static (a1, a2, a3, a4, a5, token) => ValueTask.FromResult(a1));
        using CpuPipelineTemplate<int, int> asyncTemplate = source.Build(asyncOutput);
        using var outer = new CpuPipelineTemplateBuilder<int>("outer");
        CpuTemplateValue<int> invoked = outer.Invoke("invoke", asyncTemplate, outer.Input);
        using CpuPipelineTemplate<int, int> template = outer.Build(invoked);
        using var target = new CpuPipelineTemplateBuilder<int>("target");
        Func<CpuSubPipelineBuilder<int>, CpuValue<int>> configure = child => child.Invoke("import", template, child.Input);
        Assert.Throws<InvalidOperationException>(() => target.SubPipeline("child", target.Input, configure, CpuSubPipelineExecutionMode.SingleCommand));
        CpuTemplateValue<int> output = target.SubPipeline("child", target.Input, static child => child.Input, CpuSubPipelineExecutionMode.SingleCommand);
        using CpuPipelineTemplate<int, int> result = target.Build(output);
        Assert.Equal(3, result.StageCount);
        Assert.Equal(2, result.DispatchStageCount);
    }

    /// <summary>Rejects a completed asynchronous operation of arity 6, including inactive branches and nested PerStage scopes.</summary>
    [Fact]
    public void RejectsAsync6BeforePublication()
    {
        var module = new CpuPipelineModule("cpu");
        using CpuPipelineBuilder<int> builder = module.CreateBuilder<int>("program");
        Func<CpuSubPipelineBuilder<int>, CpuValue<int>> configure = child =>
        {
            CpuValue<bool> decision = child.Stage("false", child.Input, static _ => false);
            CpuBranch branch = child.Branch("branch", decision);
            return child.StageAsync("async", child.Input, child.Input, child.Input, child.Input, child.Input, child.Input, static (a1, a2, a3, a4, a5, a6, token) => ValueTask.FromResult(a1), branch.True);
        };
        Assert.Throws<InvalidOperationException>(() => builder.SubPipeline("child", builder.Input, configure, CpuSubPipelineExecutionMode.SingleCommand));
        Func<CpuSubPipelineBuilder<int>, CpuValue<int>> nested = parent => parent.SubPipeline("nested", parent.Input, configure);
        Assert.Throws<InvalidOperationException>(() => builder.SubPipeline("child", builder.Input, nested, CpuSubPipelineExecutionMode.SingleCommand));
        CpuValue<int> output = builder.SubPipeline("child", builder.Input, static child => child.Input, CpuSubPipelineExecutionMode.SingleCommand);
        using CompiledCpuPipeline<int, int> program = builder.Build(output);
        Assert.Equal(3, program.StageCount);
        Assert.Equal(2, program.DispatchStageCount);
        Assert.Single(program.SubPipelines);
        using var fixture = new CpuFixture(module);
        Assert.Equal(7, fixture.Wait(program.ExecuteAsync(7)));
    }

    /// <summary>Rejects asynchronous arity 6 through two immutable template import levels.</summary>
    [Fact]
    public void RejectsImportedAsync6()
    {
        using var source = new CpuPipelineTemplateBuilder<int>("async");
        CpuTemplateValue<int> asyncOutput = source.StageAsync("async", source.Input, source.Input, source.Input, source.Input, source.Input, source.Input, static (a1, a2, a3, a4, a5, a6, token) => ValueTask.FromResult(a1));
        using CpuPipelineTemplate<int, int> asyncTemplate = source.Build(asyncOutput);
        using var outer = new CpuPipelineTemplateBuilder<int>("outer");
        CpuTemplateValue<int> invoked = outer.Invoke("invoke", asyncTemplate, outer.Input);
        using CpuPipelineTemplate<int, int> template = outer.Build(invoked);
        using var target = new CpuPipelineTemplateBuilder<int>("target");
        Func<CpuSubPipelineBuilder<int>, CpuValue<int>> configure = child => child.Invoke("import", template, child.Input);
        Assert.Throws<InvalidOperationException>(() => target.SubPipeline("child", target.Input, configure, CpuSubPipelineExecutionMode.SingleCommand));
        CpuTemplateValue<int> output = target.SubPipeline("child", target.Input, static child => child.Input, CpuSubPipelineExecutionMode.SingleCommand);
        using CpuPipelineTemplate<int, int> result = target.Build(output);
        Assert.Equal(3, result.StageCount);
        Assert.Equal(2, result.DispatchStageCount);
    }

    /// <summary>Rejects a completed asynchronous operation of arity 7, including inactive branches and nested PerStage scopes.</summary>
    [Fact]
    public void RejectsAsync7BeforePublication()
    {
        var module = new CpuPipelineModule("cpu");
        using CpuPipelineBuilder<int> builder = module.CreateBuilder<int>("program");
        Func<CpuSubPipelineBuilder<int>, CpuValue<int>> configure = child =>
        {
            CpuValue<bool> decision = child.Stage("false", child.Input, static _ => false);
            CpuBranch branch = child.Branch("branch", decision);
            return child.StageAsync("async", child.Input, child.Input, child.Input, child.Input, child.Input, child.Input, child.Input, static (a1, a2, a3, a4, a5, a6, a7, token) => ValueTask.FromResult(a1), branch.True);
        };
        Assert.Throws<InvalidOperationException>(() => builder.SubPipeline("child", builder.Input, configure, CpuSubPipelineExecutionMode.SingleCommand));
        Func<CpuSubPipelineBuilder<int>, CpuValue<int>> nested = parent => parent.SubPipeline("nested", parent.Input, configure);
        Assert.Throws<InvalidOperationException>(() => builder.SubPipeline("child", builder.Input, nested, CpuSubPipelineExecutionMode.SingleCommand));
        CpuValue<int> output = builder.SubPipeline("child", builder.Input, static child => child.Input, CpuSubPipelineExecutionMode.SingleCommand);
        using CompiledCpuPipeline<int, int> program = builder.Build(output);
        Assert.Equal(3, program.StageCount);
        Assert.Equal(2, program.DispatchStageCount);
        Assert.Single(program.SubPipelines);
        using var fixture = new CpuFixture(module);
        Assert.Equal(7, fixture.Wait(program.ExecuteAsync(7)));
    }

    /// <summary>Rejects asynchronous arity 7 through two immutable template import levels.</summary>
    [Fact]
    public void RejectsImportedAsync7()
    {
        using var source = new CpuPipelineTemplateBuilder<int>("async");
        CpuTemplateValue<int> asyncOutput = source.StageAsync("async", source.Input, source.Input, source.Input, source.Input, source.Input, source.Input, source.Input, static (a1, a2, a3, a4, a5, a6, a7, token) => ValueTask.FromResult(a1));
        using CpuPipelineTemplate<int, int> asyncTemplate = source.Build(asyncOutput);
        using var outer = new CpuPipelineTemplateBuilder<int>("outer");
        CpuTemplateValue<int> invoked = outer.Invoke("invoke", asyncTemplate, outer.Input);
        using CpuPipelineTemplate<int, int> template = outer.Build(invoked);
        using var target = new CpuPipelineTemplateBuilder<int>("target");
        Func<CpuSubPipelineBuilder<int>, CpuValue<int>> configure = child => child.Invoke("import", template, child.Input);
        Assert.Throws<InvalidOperationException>(() => target.SubPipeline("child", target.Input, configure, CpuSubPipelineExecutionMode.SingleCommand));
        CpuTemplateValue<int> output = target.SubPipeline("child", target.Input, static child => child.Input, CpuSubPipelineExecutionMode.SingleCommand);
        using CpuPipelineTemplate<int, int> result = target.Build(output);
        Assert.Equal(3, result.StageCount);
        Assert.Equal(2, result.DispatchStageCount);
    }

    /// <summary>Rejects a completed asynchronous operation of arity 8, including inactive branches and nested PerStage scopes.</summary>
    [Fact]
    public void RejectsAsync8BeforePublication()
    {
        var module = new CpuPipelineModule("cpu");
        using CpuPipelineBuilder<int> builder = module.CreateBuilder<int>("program");
        Func<CpuSubPipelineBuilder<int>, CpuValue<int>> configure = child =>
        {
            CpuValue<bool> decision = child.Stage("false", child.Input, static _ => false);
            CpuBranch branch = child.Branch("branch", decision);
            return child.StageAsync("async", child.Input, child.Input, child.Input, child.Input, child.Input, child.Input, child.Input, child.Input, static (a1, a2, a3, a4, a5, a6, a7, a8, token) => ValueTask.FromResult(a1), branch.True);
        };
        Assert.Throws<InvalidOperationException>(() => builder.SubPipeline("child", builder.Input, configure, CpuSubPipelineExecutionMode.SingleCommand));
        Func<CpuSubPipelineBuilder<int>, CpuValue<int>> nested = parent => parent.SubPipeline("nested", parent.Input, configure);
        Assert.Throws<InvalidOperationException>(() => builder.SubPipeline("child", builder.Input, nested, CpuSubPipelineExecutionMode.SingleCommand));
        CpuValue<int> output = builder.SubPipeline("child", builder.Input, static child => child.Input, CpuSubPipelineExecutionMode.SingleCommand);
        using CompiledCpuPipeline<int, int> program = builder.Build(output);
        Assert.Equal(3, program.StageCount);
        Assert.Equal(2, program.DispatchStageCount);
        Assert.Single(program.SubPipelines);
        using var fixture = new CpuFixture(module);
        Assert.Equal(7, fixture.Wait(program.ExecuteAsync(7)));
    }

    /// <summary>Rejects asynchronous arity 8 through two immutable template import levels.</summary>
    [Fact]
    public void RejectsImportedAsync8()
    {
        using var source = new CpuPipelineTemplateBuilder<int>("async");
        CpuTemplateValue<int> asyncOutput = source.StageAsync("async", source.Input, source.Input, source.Input, source.Input, source.Input, source.Input, source.Input, source.Input, static (a1, a2, a3, a4, a5, a6, a7, a8, token) => ValueTask.FromResult(a1));
        using CpuPipelineTemplate<int, int> asyncTemplate = source.Build(asyncOutput);
        using var outer = new CpuPipelineTemplateBuilder<int>("outer");
        CpuTemplateValue<int> invoked = outer.Invoke("invoke", asyncTemplate, outer.Input);
        using CpuPipelineTemplate<int, int> template = outer.Build(invoked);
        using var target = new CpuPipelineTemplateBuilder<int>("target");
        Func<CpuSubPipelineBuilder<int>, CpuValue<int>> configure = child => child.Invoke("import", template, child.Input);
        Assert.Throws<InvalidOperationException>(() => target.SubPipeline("child", target.Input, configure, CpuSubPipelineExecutionMode.SingleCommand));
        CpuTemplateValue<int> output = target.SubPipeline("child", target.Input, static child => child.Input, CpuSubPipelineExecutionMode.SingleCommand);
        using CpuPipelineTemplate<int, int> result = target.Build(output);
        Assert.Equal(3, result.StageCount);
        Assert.Equal(2, result.DispatchStageCount);
    }

    /// <summary>Rejects a completed asynchronous operation of arity 9, including inactive branches and nested PerStage scopes.</summary>
    [Fact]
    public void RejectsAsync9BeforePublication()
    {
        var module = new CpuPipelineModule("cpu");
        using CpuPipelineBuilder<int> builder = module.CreateBuilder<int>("program");
        Func<CpuSubPipelineBuilder<int>, CpuValue<int>> configure = child =>
        {
            CpuValue<bool> decision = child.Stage("false", child.Input, static _ => false);
            CpuBranch branch = child.Branch("branch", decision);
            return child.StageAsync("async", child.Input, child.Input, child.Input, child.Input, child.Input, child.Input, child.Input, child.Input, child.Input, static (a1, a2, a3, a4, a5, a6, a7, a8, a9, token) => ValueTask.FromResult(a1), branch.True);
        };
        Assert.Throws<InvalidOperationException>(() => builder.SubPipeline("child", builder.Input, configure, CpuSubPipelineExecutionMode.SingleCommand));
        Func<CpuSubPipelineBuilder<int>, CpuValue<int>> nested = parent => parent.SubPipeline("nested", parent.Input, configure);
        Assert.Throws<InvalidOperationException>(() => builder.SubPipeline("child", builder.Input, nested, CpuSubPipelineExecutionMode.SingleCommand));
        CpuValue<int> output = builder.SubPipeline("child", builder.Input, static child => child.Input, CpuSubPipelineExecutionMode.SingleCommand);
        using CompiledCpuPipeline<int, int> program = builder.Build(output);
        Assert.Equal(3, program.StageCount);
        Assert.Equal(2, program.DispatchStageCount);
        Assert.Single(program.SubPipelines);
        using var fixture = new CpuFixture(module);
        Assert.Equal(7, fixture.Wait(program.ExecuteAsync(7)));
    }

    /// <summary>Rejects asynchronous arity 9 through two immutable template import levels.</summary>
    [Fact]
    public void RejectsImportedAsync9()
    {
        using var source = new CpuPipelineTemplateBuilder<int>("async");
        CpuTemplateValue<int> asyncOutput = source.StageAsync("async", source.Input, source.Input, source.Input, source.Input, source.Input, source.Input, source.Input, source.Input, source.Input, static (a1, a2, a3, a4, a5, a6, a7, a8, a9, token) => ValueTask.FromResult(a1));
        using CpuPipelineTemplate<int, int> asyncTemplate = source.Build(asyncOutput);
        using var outer = new CpuPipelineTemplateBuilder<int>("outer");
        CpuTemplateValue<int> invoked = outer.Invoke("invoke", asyncTemplate, outer.Input);
        using CpuPipelineTemplate<int, int> template = outer.Build(invoked);
        using var target = new CpuPipelineTemplateBuilder<int>("target");
        Func<CpuSubPipelineBuilder<int>, CpuValue<int>> configure = child => child.Invoke("import", template, child.Input);
        Assert.Throws<InvalidOperationException>(() => target.SubPipeline("child", target.Input, configure, CpuSubPipelineExecutionMode.SingleCommand));
        CpuTemplateValue<int> output = target.SubPipeline("child", target.Input, static child => child.Input, CpuSubPipelineExecutionMode.SingleCommand);
        using CpuPipelineTemplate<int, int> result = target.Build(output);
        Assert.Equal(3, result.StageCount);
        Assert.Equal(2, result.DispatchStageCount);
    }

    /// <summary>Rejects a completed asynchronous operation of arity 10, including inactive branches and nested PerStage scopes.</summary>
    [Fact]
    public void RejectsAsync10BeforePublication()
    {
        var module = new CpuPipelineModule("cpu");
        using CpuPipelineBuilder<int> builder = module.CreateBuilder<int>("program");
        Func<CpuSubPipelineBuilder<int>, CpuValue<int>> configure = child =>
        {
            CpuValue<bool> decision = child.Stage("false", child.Input, static _ => false);
            CpuBranch branch = child.Branch("branch", decision);
            return child.StageAsync("async", child.Input, child.Input, child.Input, child.Input, child.Input, child.Input, child.Input, child.Input, child.Input, child.Input, static (a1, a2, a3, a4, a5, a6, a7, a8, a9, a10, token) => ValueTask.FromResult(a1), branch.True);
        };
        Assert.Throws<InvalidOperationException>(() => builder.SubPipeline("child", builder.Input, configure, CpuSubPipelineExecutionMode.SingleCommand));
        Func<CpuSubPipelineBuilder<int>, CpuValue<int>> nested = parent => parent.SubPipeline("nested", parent.Input, configure);
        Assert.Throws<InvalidOperationException>(() => builder.SubPipeline("child", builder.Input, nested, CpuSubPipelineExecutionMode.SingleCommand));
        CpuValue<int> output = builder.SubPipeline("child", builder.Input, static child => child.Input, CpuSubPipelineExecutionMode.SingleCommand);
        using CompiledCpuPipeline<int, int> program = builder.Build(output);
        Assert.Equal(3, program.StageCount);
        Assert.Equal(2, program.DispatchStageCount);
        Assert.Single(program.SubPipelines);
        using var fixture = new CpuFixture(module);
        Assert.Equal(7, fixture.Wait(program.ExecuteAsync(7)));
    }

    /// <summary>Rejects asynchronous arity 10 through two immutable template import levels.</summary>
    [Fact]
    public void RejectsImportedAsync10()
    {
        using var source = new CpuPipelineTemplateBuilder<int>("async");
        CpuTemplateValue<int> asyncOutput = source.StageAsync("async", source.Input, source.Input, source.Input, source.Input, source.Input, source.Input, source.Input, source.Input, source.Input, source.Input, static (a1, a2, a3, a4, a5, a6, a7, a8, a9, a10, token) => ValueTask.FromResult(a1));
        using CpuPipelineTemplate<int, int> asyncTemplate = source.Build(asyncOutput);
        using var outer = new CpuPipelineTemplateBuilder<int>("outer");
        CpuTemplateValue<int> invoked = outer.Invoke("invoke", asyncTemplate, outer.Input);
        using CpuPipelineTemplate<int, int> template = outer.Build(invoked);
        using var target = new CpuPipelineTemplateBuilder<int>("target");
        Func<CpuSubPipelineBuilder<int>, CpuValue<int>> configure = child => child.Invoke("import", template, child.Input);
        Assert.Throws<InvalidOperationException>(() => target.SubPipeline("child", target.Input, configure, CpuSubPipelineExecutionMode.SingleCommand));
        CpuTemplateValue<int> output = target.SubPipeline("child", target.Input, static child => child.Input, CpuSubPipelineExecutionMode.SingleCommand);
        using CpuPipelineTemplate<int, int> result = target.Build(output);
        Assert.Equal(3, result.StageCount);
        Assert.Equal(2, result.DispatchStageCount);
    }

    /// <summary>Invalid calls do not reserve names, stages or groups, and escaped children remain closed.</summary>
    [Fact]
    public void InvalidArgumentsLeaveParentUsable()
    {
        var module = new CpuPipelineModule("cpu");
        using CpuPipelineBuilder<bool> builder = module.CreateBuilder<bool>("program");
        using CpuPipelineBuilder<bool> foreign = module.CreateBuilder<bool>("foreign");
        CpuCondition condition = foreign.Branch("branch", foreign.Input).True;
        Assert.Throws<ArgumentOutOfRangeException>(() => builder.SubPipeline("child", builder.Input, static child => child.Input, (CpuSubPipelineExecutionMode)2));
        Assert.Throws<ArgumentException>(() => builder.SubPipeline("child", default(CpuValue<bool>), static child => child.Input, CpuSubPipelineExecutionMode.SingleCommand));
        Assert.Throws<ArgumentException>(() => builder.SubPipeline("child", foreign.Input, static child => child.Input, CpuSubPipelineExecutionMode.SingleCommand));
        Assert.Throws<ArgumentException>(() => builder.SubPipeline("child", builder.Input, static child => child.Input, CpuSubPipelineExecutionMode.SingleCommand, condition));
        Assert.Throws<ArgumentNullException>(() => builder.SubPipeline<bool, bool>("child", builder.Input, null!, CpuSubPipelineExecutionMode.SingleCommand));
        CpuSubPipelineBuilder<bool>? escaped = null;
        Func<CpuSubPipelineBuilder<bool>, CpuValue<bool>> configure = child =>
        {
            escaped = child;
            return child.Input;
        };
        CpuValue<bool> output = builder.SubPipeline("child", builder.Input, configure, CpuSubPipelineExecutionMode.SingleCommand);
        Assert.NotNull(escaped);
        Assert.Throws<InvalidOperationException>(() => escaped.Stage("late", escaped.Input, static value => value));
        Assert.Throws<ArgumentException>(() => builder.SubPipeline("child", builder.Input, configure, CpuSubPipelineExecutionMode.SingleCommand));
        using CompiledCpuPipeline<bool, bool> program = builder.Build(output);
        Assert.Single(program.SubPipelines);
        Assert.Throws<InvalidOperationException>(() => builder.SubPipeline("late", builder.Input, configure, CpuSubPipelineExecutionMode.SingleCommand));
    }

    /// <summary>Logical capacity remains charged even when physical dispatch collapses to one command.</summary>
    /// <param name="limit">Capacity reduced by one, or zero for the exact successful bound.</param>
    [Theory]
    [InlineData(0)]
    [InlineData(1)]
    [InlineData(2)]
    [InlineData(3)]
    public void LogicalAndPhysicalBudgets(int limit)
    {
        var module = new CpuPipelineModule("cpu");
        var budget = new PipelineBudget { MaxStages = limit == 1 ? 3 : 4, MaxEdges = limit == 2 ? 3 : 4, MaxControls = limit == 3 ? 0 : 1 };
        using CpuPipelineBuilder<int> builder = module.CreateBuilder<int>("budget", budget);
        Func<CpuSubPipelineBuilder<int>, CpuValue<int>> configure = child => child.Stage("add", child.Input, static value => value + 1);
        CpuValue<int> output = builder.Input;
        if (limit == 0)
        {
            output = builder.SubPipeline("child", builder.Input, configure, CpuSubPipelineExecutionMode.SingleCommand);
        }
        else
        {
            Assert.Throws<InvalidOperationException>(() => builder.SubPipeline("child", builder.Input, configure, CpuSubPipelineExecutionMode.SingleCommand));
        }

        using CompiledCpuPipeline<int, int> program = builder.Build(output);
        Assert.Equal(limit == 0 ? 4 : 1, program.StageCount);
        Assert.Equal(limit == 0 ? 2 : 1, program.DispatchStageCount);
        Assert.Equal(limit == 0 ? 1 : 0, program.SubPipelines.Count);
        using var fixture = new CpuFixture(module);
        Assert.Equal(limit == 0 ? 8 : 7, fixture.Wait(program.ExecuteAsync(7)));
    }

    /// <summary>Nested configuration has a finite preflight guard and unwinds without closing the parent.</summary>
    [Fact]
    public void NestingGuardRollsBack()
    {
        var module = new CpuPipelineModule("cpu");
        using CpuPipelineBuilder<int> builder = module.CreateBuilder<int>("depth");
        CpuValue<int> Configure(CpuSubPipelineBuilder<int> child) => child.SubPipeline("nested", child.Input, Configure);
        Assert.Throws<InvalidOperationException>(() => builder.SubPipeline("child", builder.Input, Configure, CpuSubPipelineExecutionMode.SingleCommand));
        CpuValue<int> output = builder.SubPipeline("child", builder.Input, static child => child.Input, CpuSubPipelineExecutionMode.SingleCommand);
        using CompiledCpuPipeline<int, int> program = builder.Build(output);
        Assert.Equal(3, program.StageCount);
        Assert.Equal(2, program.DispatchStageCount);
    }
}
