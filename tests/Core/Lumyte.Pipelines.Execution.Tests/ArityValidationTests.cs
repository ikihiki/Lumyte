using Xunit;

namespace Lumyte.Pipelines.Execution.Tests;

/// <summary>Every new overload rejects invalid declarations before publishing a result stage.</summary>
public sealed class ArityValidationTests
{
    /// <summary>Validates Normal 3-argument sync declarations and rollback.</summary>
    [Fact]
    public void NormalSync3Validation()
    {
        var module = new CpuPipelineModule("cpu");
        using CpuPipelineBuilder<int> parent = module.CreateBuilder<int>("parent");
        using CpuPipelineBuilder<int> other = module.CreateBuilder<int>("other");
        CpuValue<bool> decision = other.Stage("decision", other.Input, static _ => true);
        CpuCondition foreignCondition = other.Branch("branch", decision).True;
        Assert.Throws<ArgumentException>(() => parent.Stage("result", parent.Input, parent.Input, default(CpuValue<int>), (a1, a2, a3) => a1));
        Assert.Throws<ArgumentException>(() => parent.Stage("result", parent.Input, parent.Input, other.Input, (a1, a2, a3) => a1));
        Assert.Throws<ArgumentException>(() => parent.Stage("result", parent.Input, parent.Input, parent.Input, (a1, a2, a3) => a1, foreignCondition));
        Assert.Throws<ArgumentNullException>(() => parent.Stage("result", parent.Input, parent.Input, parent.Input, (Func<int, int, int, int>)null!));
        CpuValue<int> output = parent.Stage("result", parent.Input, parent.Input, parent.Input, (a1, a2, a3) => a1);
        using CompiledCpuPipeline<int, int> program = parent.Build(output);
        Assert.Equal(2, program.StageCount);
        Assert.Throws<InvalidOperationException>(() => parent.Stage("closed", parent.Input, parent.Input, parent.Input, (a1, a2, a3) => a1));
        other.Dispose();
        using var fixture = new CpuFixture(module);
        Assert.Equal(7, fixture.Wait(program.ExecuteAsync(7)));
    }

    /// <summary>Validates Normal 3-argument async declarations and rollback.</summary>
    [Fact]
    public void NormalAsync3Validation()
    {
        var module = new CpuPipelineModule("cpu");
        using CpuPipelineBuilder<int> parent = module.CreateBuilder<int>("parent");
        using CpuPipelineBuilder<int> other = module.CreateBuilder<int>("other");
        CpuValue<bool> decision = other.Stage("decision", other.Input, static _ => true);
        CpuCondition foreignCondition = other.Branch("branch", decision).True;
        Assert.Throws<ArgumentException>(() => parent.StageAsync("result", parent.Input, parent.Input, default(CpuValue<int>), (a1, a2, a3, token) => ValueTask.FromResult(a1)));
        Assert.Throws<ArgumentException>(() => parent.StageAsync("result", parent.Input, parent.Input, other.Input, (a1, a2, a3, token) => ValueTask.FromResult(a1)));
        Assert.Throws<ArgumentException>(() => parent.StageAsync("result", parent.Input, parent.Input, parent.Input, (a1, a2, a3, token) => ValueTask.FromResult(a1), foreignCondition));
        Assert.Throws<ArgumentNullException>(() => parent.StageAsync("result", parent.Input, parent.Input, parent.Input, (Func<int, int, int, CancellationToken, ValueTask<int>>)null!));
        CpuValue<int> output = parent.StageAsync("result", parent.Input, parent.Input, parent.Input, (a1, a2, a3, token) => ValueTask.FromResult(a1));
        using CompiledCpuPipeline<int, int> program = parent.Build(output);
        Assert.Equal(2, program.StageCount);
        Assert.Throws<InvalidOperationException>(() => parent.StageAsync("closed", parent.Input, parent.Input, parent.Input, (a1, a2, a3, token) => ValueTask.FromResult(a1)));
        other.Dispose();
        using var fixture = new CpuFixture(module);
        Assert.Equal(7, fixture.Wait(program.ExecuteAsync(7)));
    }

    /// <summary>Validates Normal 4-argument sync declarations and rollback.</summary>
    [Fact]
    public void NormalSync4Validation()
    {
        var module = new CpuPipelineModule("cpu");
        using CpuPipelineBuilder<int> parent = module.CreateBuilder<int>("parent");
        using CpuPipelineBuilder<int> other = module.CreateBuilder<int>("other");
        CpuValue<bool> decision = other.Stage("decision", other.Input, static _ => true);
        CpuCondition foreignCondition = other.Branch("branch", decision).True;
        Assert.Throws<ArgumentException>(() => parent.Stage("result", parent.Input, parent.Input, parent.Input, default(CpuValue<int>), (a1, a2, a3, a4) => a1));
        Assert.Throws<ArgumentException>(() => parent.Stage("result", parent.Input, parent.Input, parent.Input, other.Input, (a1, a2, a3, a4) => a1));
        Assert.Throws<ArgumentException>(() => parent.Stage("result", parent.Input, parent.Input, parent.Input, parent.Input, (a1, a2, a3, a4) => a1, foreignCondition));
        Assert.Throws<ArgumentNullException>(() => parent.Stage("result", parent.Input, parent.Input, parent.Input, parent.Input, (Func<int, int, int, int, int>)null!));
        CpuValue<int> output = parent.Stage("result", parent.Input, parent.Input, parent.Input, parent.Input, (a1, a2, a3, a4) => a1);
        using CompiledCpuPipeline<int, int> program = parent.Build(output);
        Assert.Equal(2, program.StageCount);
        Assert.Throws<InvalidOperationException>(() => parent.Stage("closed", parent.Input, parent.Input, parent.Input, parent.Input, (a1, a2, a3, a4) => a1));
        other.Dispose();
        using var fixture = new CpuFixture(module);
        Assert.Equal(7, fixture.Wait(program.ExecuteAsync(7)));
    }

    /// <summary>Validates Normal 4-argument async declarations and rollback.</summary>
    [Fact]
    public void NormalAsync4Validation()
    {
        var module = new CpuPipelineModule("cpu");
        using CpuPipelineBuilder<int> parent = module.CreateBuilder<int>("parent");
        using CpuPipelineBuilder<int> other = module.CreateBuilder<int>("other");
        CpuValue<bool> decision = other.Stage("decision", other.Input, static _ => true);
        CpuCondition foreignCondition = other.Branch("branch", decision).True;
        Assert.Throws<ArgumentException>(() => parent.StageAsync("result", parent.Input, parent.Input, parent.Input, default(CpuValue<int>), (a1, a2, a3, a4, token) => ValueTask.FromResult(a1)));
        Assert.Throws<ArgumentException>(() => parent.StageAsync("result", parent.Input, parent.Input, parent.Input, other.Input, (a1, a2, a3, a4, token) => ValueTask.FromResult(a1)));
        Assert.Throws<ArgumentException>(() => parent.StageAsync("result", parent.Input, parent.Input, parent.Input, parent.Input, (a1, a2, a3, a4, token) => ValueTask.FromResult(a1), foreignCondition));
        Assert.Throws<ArgumentNullException>(() => parent.StageAsync("result", parent.Input, parent.Input, parent.Input, parent.Input, (Func<int, int, int, int, CancellationToken, ValueTask<int>>)null!));
        CpuValue<int> output = parent.StageAsync("result", parent.Input, parent.Input, parent.Input, parent.Input, (a1, a2, a3, a4, token) => ValueTask.FromResult(a1));
        using CompiledCpuPipeline<int, int> program = parent.Build(output);
        Assert.Equal(2, program.StageCount);
        Assert.Throws<InvalidOperationException>(() => parent.StageAsync("closed", parent.Input, parent.Input, parent.Input, parent.Input, (a1, a2, a3, a4, token) => ValueTask.FromResult(a1)));
        other.Dispose();
        using var fixture = new CpuFixture(module);
        Assert.Equal(7, fixture.Wait(program.ExecuteAsync(7)));
    }

    /// <summary>Validates Normal 5-argument sync declarations and rollback.</summary>
    [Fact]
    public void NormalSync5Validation()
    {
        var module = new CpuPipelineModule("cpu");
        using CpuPipelineBuilder<int> parent = module.CreateBuilder<int>("parent");
        using CpuPipelineBuilder<int> other = module.CreateBuilder<int>("other");
        CpuValue<bool> decision = other.Stage("decision", other.Input, static _ => true);
        CpuCondition foreignCondition = other.Branch("branch", decision).True;
        Assert.Throws<ArgumentException>(() => parent.Stage("result", parent.Input, parent.Input, parent.Input, parent.Input, default(CpuValue<int>), (a1, a2, a3, a4, a5) => a1));
        Assert.Throws<ArgumentException>(() => parent.Stage("result", parent.Input, parent.Input, parent.Input, parent.Input, other.Input, (a1, a2, a3, a4, a5) => a1));
        Assert.Throws<ArgumentException>(() => parent.Stage("result", parent.Input, parent.Input, parent.Input, parent.Input, parent.Input, (a1, a2, a3, a4, a5) => a1, foreignCondition));
        Assert.Throws<ArgumentNullException>(() => parent.Stage("result", parent.Input, parent.Input, parent.Input, parent.Input, parent.Input, (Func<int, int, int, int, int, int>)null!));
        CpuValue<int> output = parent.Stage("result", parent.Input, parent.Input, parent.Input, parent.Input, parent.Input, (a1, a2, a3, a4, a5) => a1);
        using CompiledCpuPipeline<int, int> program = parent.Build(output);
        Assert.Equal(2, program.StageCount);
        Assert.Throws<InvalidOperationException>(() => parent.Stage("closed", parent.Input, parent.Input, parent.Input, parent.Input, parent.Input, (a1, a2, a3, a4, a5) => a1));
        other.Dispose();
        using var fixture = new CpuFixture(module);
        Assert.Equal(7, fixture.Wait(program.ExecuteAsync(7)));
    }

    /// <summary>Validates Normal 5-argument async declarations and rollback.</summary>
    [Fact]
    public void NormalAsync5Validation()
    {
        var module = new CpuPipelineModule("cpu");
        using CpuPipelineBuilder<int> parent = module.CreateBuilder<int>("parent");
        using CpuPipelineBuilder<int> other = module.CreateBuilder<int>("other");
        CpuValue<bool> decision = other.Stage("decision", other.Input, static _ => true);
        CpuCondition foreignCondition = other.Branch("branch", decision).True;
        Assert.Throws<ArgumentException>(() => parent.StageAsync("result", parent.Input, parent.Input, parent.Input, parent.Input, default(CpuValue<int>), (a1, a2, a3, a4, a5, token) => ValueTask.FromResult(a1)));
        Assert.Throws<ArgumentException>(() => parent.StageAsync("result", parent.Input, parent.Input, parent.Input, parent.Input, other.Input, (a1, a2, a3, a4, a5, token) => ValueTask.FromResult(a1)));
        Assert.Throws<ArgumentException>(() => parent.StageAsync("result", parent.Input, parent.Input, parent.Input, parent.Input, parent.Input, (a1, a2, a3, a4, a5, token) => ValueTask.FromResult(a1), foreignCondition));
        Assert.Throws<ArgumentNullException>(() => parent.StageAsync("result", parent.Input, parent.Input, parent.Input, parent.Input, parent.Input, (Func<int, int, int, int, int, CancellationToken, ValueTask<int>>)null!));
        CpuValue<int> output = parent.StageAsync("result", parent.Input, parent.Input, parent.Input, parent.Input, parent.Input, (a1, a2, a3, a4, a5, token) => ValueTask.FromResult(a1));
        using CompiledCpuPipeline<int, int> program = parent.Build(output);
        Assert.Equal(2, program.StageCount);
        Assert.Throws<InvalidOperationException>(() => parent.StageAsync("closed", parent.Input, parent.Input, parent.Input, parent.Input, parent.Input, (a1, a2, a3, a4, a5, token) => ValueTask.FromResult(a1)));
        other.Dispose();
        using var fixture = new CpuFixture(module);
        Assert.Equal(7, fixture.Wait(program.ExecuteAsync(7)));
    }

    /// <summary>Validates Normal 6-argument sync declarations and rollback.</summary>
    [Fact]
    public void NormalSync6Validation()
    {
        var module = new CpuPipelineModule("cpu");
        using CpuPipelineBuilder<int> parent = module.CreateBuilder<int>("parent");
        using CpuPipelineBuilder<int> other = module.CreateBuilder<int>("other");
        CpuValue<bool> decision = other.Stage("decision", other.Input, static _ => true);
        CpuCondition foreignCondition = other.Branch("branch", decision).True;
        Assert.Throws<ArgumentException>(() => parent.Stage("result", parent.Input, parent.Input, parent.Input, parent.Input, parent.Input, default(CpuValue<int>), (a1, a2, a3, a4, a5, a6) => a1));
        Assert.Throws<ArgumentException>(() => parent.Stage("result", parent.Input, parent.Input, parent.Input, parent.Input, parent.Input, other.Input, (a1, a2, a3, a4, a5, a6) => a1));
        Assert.Throws<ArgumentException>(() => parent.Stage("result", parent.Input, parent.Input, parent.Input, parent.Input, parent.Input, parent.Input, (a1, a2, a3, a4, a5, a6) => a1, foreignCondition));
        Assert.Throws<ArgumentNullException>(() => parent.Stage("result", parent.Input, parent.Input, parent.Input, parent.Input, parent.Input, parent.Input, (Func<int, int, int, int, int, int, int>)null!));
        CpuValue<int> output = parent.Stage("result", parent.Input, parent.Input, parent.Input, parent.Input, parent.Input, parent.Input, (a1, a2, a3, a4, a5, a6) => a1);
        using CompiledCpuPipeline<int, int> program = parent.Build(output);
        Assert.Equal(2, program.StageCount);
        Assert.Throws<InvalidOperationException>(() => parent.Stage("closed", parent.Input, parent.Input, parent.Input, parent.Input, parent.Input, parent.Input, (a1, a2, a3, a4, a5, a6) => a1));
        other.Dispose();
        using var fixture = new CpuFixture(module);
        Assert.Equal(7, fixture.Wait(program.ExecuteAsync(7)));
    }

    /// <summary>Validates Normal 6-argument async declarations and rollback.</summary>
    [Fact]
    public void NormalAsync6Validation()
    {
        var module = new CpuPipelineModule("cpu");
        using CpuPipelineBuilder<int> parent = module.CreateBuilder<int>("parent");
        using CpuPipelineBuilder<int> other = module.CreateBuilder<int>("other");
        CpuValue<bool> decision = other.Stage("decision", other.Input, static _ => true);
        CpuCondition foreignCondition = other.Branch("branch", decision).True;
        Assert.Throws<ArgumentException>(() => parent.StageAsync("result", parent.Input, parent.Input, parent.Input, parent.Input, parent.Input, default(CpuValue<int>), (a1, a2, a3, a4, a5, a6, token) => ValueTask.FromResult(a1)));
        Assert.Throws<ArgumentException>(() => parent.StageAsync("result", parent.Input, parent.Input, parent.Input, parent.Input, parent.Input, other.Input, (a1, a2, a3, a4, a5, a6, token) => ValueTask.FromResult(a1)));
        Assert.Throws<ArgumentException>(() => parent.StageAsync("result", parent.Input, parent.Input, parent.Input, parent.Input, parent.Input, parent.Input, (a1, a2, a3, a4, a5, a6, token) => ValueTask.FromResult(a1), foreignCondition));
        Assert.Throws<ArgumentNullException>(() => parent.StageAsync("result", parent.Input, parent.Input, parent.Input, parent.Input, parent.Input, parent.Input, (Func<int, int, int, int, int, int, CancellationToken, ValueTask<int>>)null!));
        CpuValue<int> output = parent.StageAsync("result", parent.Input, parent.Input, parent.Input, parent.Input, parent.Input, parent.Input, (a1, a2, a3, a4, a5, a6, token) => ValueTask.FromResult(a1));
        using CompiledCpuPipeline<int, int> program = parent.Build(output);
        Assert.Equal(2, program.StageCount);
        Assert.Throws<InvalidOperationException>(() => parent.StageAsync("closed", parent.Input, parent.Input, parent.Input, parent.Input, parent.Input, parent.Input, (a1, a2, a3, a4, a5, a6, token) => ValueTask.FromResult(a1)));
        other.Dispose();
        using var fixture = new CpuFixture(module);
        Assert.Equal(7, fixture.Wait(program.ExecuteAsync(7)));
    }

    /// <summary>Validates Normal 7-argument sync declarations and rollback.</summary>
    [Fact]
    public void NormalSync7Validation()
    {
        var module = new CpuPipelineModule("cpu");
        using CpuPipelineBuilder<int> parent = module.CreateBuilder<int>("parent");
        using CpuPipelineBuilder<int> other = module.CreateBuilder<int>("other");
        CpuValue<bool> decision = other.Stage("decision", other.Input, static _ => true);
        CpuCondition foreignCondition = other.Branch("branch", decision).True;
        Assert.Throws<ArgumentException>(() => parent.Stage("result", parent.Input, parent.Input, parent.Input, parent.Input, parent.Input, parent.Input, default(CpuValue<int>), (a1, a2, a3, a4, a5, a6, a7) => a1));
        Assert.Throws<ArgumentException>(() => parent.Stage("result", parent.Input, parent.Input, parent.Input, parent.Input, parent.Input, parent.Input, other.Input, (a1, a2, a3, a4, a5, a6, a7) => a1));
        Assert.Throws<ArgumentException>(() => parent.Stage("result", parent.Input, parent.Input, parent.Input, parent.Input, parent.Input, parent.Input, parent.Input, (a1, a2, a3, a4, a5, a6, a7) => a1, foreignCondition));
        Assert.Throws<ArgumentNullException>(() => parent.Stage("result", parent.Input, parent.Input, parent.Input, parent.Input, parent.Input, parent.Input, parent.Input, (Func<int, int, int, int, int, int, int, int>)null!));
        CpuValue<int> output = parent.Stage("result", parent.Input, parent.Input, parent.Input, parent.Input, parent.Input, parent.Input, parent.Input, (a1, a2, a3, a4, a5, a6, a7) => a1);
        using CompiledCpuPipeline<int, int> program = parent.Build(output);
        Assert.Equal(2, program.StageCount);
        Assert.Throws<InvalidOperationException>(() => parent.Stage("closed", parent.Input, parent.Input, parent.Input, parent.Input, parent.Input, parent.Input, parent.Input, (a1, a2, a3, a4, a5, a6, a7) => a1));
        other.Dispose();
        using var fixture = new CpuFixture(module);
        Assert.Equal(7, fixture.Wait(program.ExecuteAsync(7)));
    }

    /// <summary>Validates Normal 7-argument async declarations and rollback.</summary>
    [Fact]
    public void NormalAsync7Validation()
    {
        var module = new CpuPipelineModule("cpu");
        using CpuPipelineBuilder<int> parent = module.CreateBuilder<int>("parent");
        using CpuPipelineBuilder<int> other = module.CreateBuilder<int>("other");
        CpuValue<bool> decision = other.Stage("decision", other.Input, static _ => true);
        CpuCondition foreignCondition = other.Branch("branch", decision).True;
        Assert.Throws<ArgumentException>(() => parent.StageAsync("result", parent.Input, parent.Input, parent.Input, parent.Input, parent.Input, parent.Input, default(CpuValue<int>), (a1, a2, a3, a4, a5, a6, a7, token) => ValueTask.FromResult(a1)));
        Assert.Throws<ArgumentException>(() => parent.StageAsync("result", parent.Input, parent.Input, parent.Input, parent.Input, parent.Input, parent.Input, other.Input, (a1, a2, a3, a4, a5, a6, a7, token) => ValueTask.FromResult(a1)));
        Assert.Throws<ArgumentException>(() => parent.StageAsync("result", parent.Input, parent.Input, parent.Input, parent.Input, parent.Input, parent.Input, parent.Input, (a1, a2, a3, a4, a5, a6, a7, token) => ValueTask.FromResult(a1), foreignCondition));
        Assert.Throws<ArgumentNullException>(() => parent.StageAsync("result", parent.Input, parent.Input, parent.Input, parent.Input, parent.Input, parent.Input, parent.Input, (Func<int, int, int, int, int, int, int, CancellationToken, ValueTask<int>>)null!));
        CpuValue<int> output = parent.StageAsync("result", parent.Input, parent.Input, parent.Input, parent.Input, parent.Input, parent.Input, parent.Input, (a1, a2, a3, a4, a5, a6, a7, token) => ValueTask.FromResult(a1));
        using CompiledCpuPipeline<int, int> program = parent.Build(output);
        Assert.Equal(2, program.StageCount);
        Assert.Throws<InvalidOperationException>(() => parent.StageAsync("closed", parent.Input, parent.Input, parent.Input, parent.Input, parent.Input, parent.Input, parent.Input, (a1, a2, a3, a4, a5, a6, a7, token) => ValueTask.FromResult(a1)));
        other.Dispose();
        using var fixture = new CpuFixture(module);
        Assert.Equal(7, fixture.Wait(program.ExecuteAsync(7)));
    }

    /// <summary>Validates Normal 8-argument sync declarations and rollback.</summary>
    [Fact]
    public void NormalSync8Validation()
    {
        var module = new CpuPipelineModule("cpu");
        using CpuPipelineBuilder<int> parent = module.CreateBuilder<int>("parent");
        using CpuPipelineBuilder<int> other = module.CreateBuilder<int>("other");
        CpuValue<bool> decision = other.Stage("decision", other.Input, static _ => true);
        CpuCondition foreignCondition = other.Branch("branch", decision).True;
        Assert.Throws<ArgumentException>(() => parent.Stage("result", parent.Input, parent.Input, parent.Input, parent.Input, parent.Input, parent.Input, parent.Input, default(CpuValue<int>), (a1, a2, a3, a4, a5, a6, a7, a8) => a1));
        Assert.Throws<ArgumentException>(() => parent.Stage("result", parent.Input, parent.Input, parent.Input, parent.Input, parent.Input, parent.Input, parent.Input, other.Input, (a1, a2, a3, a4, a5, a6, a7, a8) => a1));
        Assert.Throws<ArgumentException>(() => parent.Stage("result", parent.Input, parent.Input, parent.Input, parent.Input, parent.Input, parent.Input, parent.Input, parent.Input, (a1, a2, a3, a4, a5, a6, a7, a8) => a1, foreignCondition));
        Assert.Throws<ArgumentNullException>(() => parent.Stage("result", parent.Input, parent.Input, parent.Input, parent.Input, parent.Input, parent.Input, parent.Input, parent.Input, (Func<int, int, int, int, int, int, int, int, int>)null!));
        CpuValue<int> output = parent.Stage("result", parent.Input, parent.Input, parent.Input, parent.Input, parent.Input, parent.Input, parent.Input, parent.Input, (a1, a2, a3, a4, a5, a6, a7, a8) => a1);
        using CompiledCpuPipeline<int, int> program = parent.Build(output);
        Assert.Equal(2, program.StageCount);
        Assert.Throws<InvalidOperationException>(() => parent.Stage("closed", parent.Input, parent.Input, parent.Input, parent.Input, parent.Input, parent.Input, parent.Input, parent.Input, (a1, a2, a3, a4, a5, a6, a7, a8) => a1));
        other.Dispose();
        using var fixture = new CpuFixture(module);
        Assert.Equal(7, fixture.Wait(program.ExecuteAsync(7)));
    }

    /// <summary>Validates Normal 8-argument async declarations and rollback.</summary>
    [Fact]
    public void NormalAsync8Validation()
    {
        var module = new CpuPipelineModule("cpu");
        using CpuPipelineBuilder<int> parent = module.CreateBuilder<int>("parent");
        using CpuPipelineBuilder<int> other = module.CreateBuilder<int>("other");
        CpuValue<bool> decision = other.Stage("decision", other.Input, static _ => true);
        CpuCondition foreignCondition = other.Branch("branch", decision).True;
        Assert.Throws<ArgumentException>(() => parent.StageAsync("result", parent.Input, parent.Input, parent.Input, parent.Input, parent.Input, parent.Input, parent.Input, default(CpuValue<int>), (a1, a2, a3, a4, a5, a6, a7, a8, token) => ValueTask.FromResult(a1)));
        Assert.Throws<ArgumentException>(() => parent.StageAsync("result", parent.Input, parent.Input, parent.Input, parent.Input, parent.Input, parent.Input, parent.Input, other.Input, (a1, a2, a3, a4, a5, a6, a7, a8, token) => ValueTask.FromResult(a1)));
        Assert.Throws<ArgumentException>(() => parent.StageAsync("result", parent.Input, parent.Input, parent.Input, parent.Input, parent.Input, parent.Input, parent.Input, parent.Input, (a1, a2, a3, a4, a5, a6, a7, a8, token) => ValueTask.FromResult(a1), foreignCondition));
        Assert.Throws<ArgumentNullException>(() => parent.StageAsync("result", parent.Input, parent.Input, parent.Input, parent.Input, parent.Input, parent.Input, parent.Input, parent.Input, (Func<int, int, int, int, int, int, int, int, CancellationToken, ValueTask<int>>)null!));
        CpuValue<int> output = parent.StageAsync("result", parent.Input, parent.Input, parent.Input, parent.Input, parent.Input, parent.Input, parent.Input, parent.Input, (a1, a2, a3, a4, a5, a6, a7, a8, token) => ValueTask.FromResult(a1));
        using CompiledCpuPipeline<int, int> program = parent.Build(output);
        Assert.Equal(2, program.StageCount);
        Assert.Throws<InvalidOperationException>(() => parent.StageAsync("closed", parent.Input, parent.Input, parent.Input, parent.Input, parent.Input, parent.Input, parent.Input, parent.Input, (a1, a2, a3, a4, a5, a6, a7, a8, token) => ValueTask.FromResult(a1)));
        other.Dispose();
        using var fixture = new CpuFixture(module);
        Assert.Equal(7, fixture.Wait(program.ExecuteAsync(7)));
    }

    /// <summary>Validates Normal 9-argument sync declarations and rollback.</summary>
    [Fact]
    public void NormalSync9Validation()
    {
        var module = new CpuPipelineModule("cpu");
        using CpuPipelineBuilder<int> parent = module.CreateBuilder<int>("parent");
        using CpuPipelineBuilder<int> other = module.CreateBuilder<int>("other");
        CpuValue<bool> decision = other.Stage("decision", other.Input, static _ => true);
        CpuCondition foreignCondition = other.Branch("branch", decision).True;
        Assert.Throws<ArgumentException>(() => parent.Stage("result", parent.Input, parent.Input, parent.Input, parent.Input, parent.Input, parent.Input, parent.Input, parent.Input, default(CpuValue<int>), (a1, a2, a3, a4, a5, a6, a7, a8, a9) => a1));
        Assert.Throws<ArgumentException>(() => parent.Stage("result", parent.Input, parent.Input, parent.Input, parent.Input, parent.Input, parent.Input, parent.Input, parent.Input, other.Input, (a1, a2, a3, a4, a5, a6, a7, a8, a9) => a1));
        Assert.Throws<ArgumentException>(() => parent.Stage("result", parent.Input, parent.Input, parent.Input, parent.Input, parent.Input, parent.Input, parent.Input, parent.Input, parent.Input, (a1, a2, a3, a4, a5, a6, a7, a8, a9) => a1, foreignCondition));
        Assert.Throws<ArgumentNullException>(() => parent.Stage("result", parent.Input, parent.Input, parent.Input, parent.Input, parent.Input, parent.Input, parent.Input, parent.Input, parent.Input, (Func<int, int, int, int, int, int, int, int, int, int>)null!));
        CpuValue<int> output = parent.Stage("result", parent.Input, parent.Input, parent.Input, parent.Input, parent.Input, parent.Input, parent.Input, parent.Input, parent.Input, (a1, a2, a3, a4, a5, a6, a7, a8, a9) => a1);
        using CompiledCpuPipeline<int, int> program = parent.Build(output);
        Assert.Equal(2, program.StageCount);
        Assert.Throws<InvalidOperationException>(() => parent.Stage("closed", parent.Input, parent.Input, parent.Input, parent.Input, parent.Input, parent.Input, parent.Input, parent.Input, parent.Input, (a1, a2, a3, a4, a5, a6, a7, a8, a9) => a1));
        other.Dispose();
        using var fixture = new CpuFixture(module);
        Assert.Equal(7, fixture.Wait(program.ExecuteAsync(7)));
    }

    /// <summary>Validates Normal 9-argument async declarations and rollback.</summary>
    [Fact]
    public void NormalAsync9Validation()
    {
        var module = new CpuPipelineModule("cpu");
        using CpuPipelineBuilder<int> parent = module.CreateBuilder<int>("parent");
        using CpuPipelineBuilder<int> other = module.CreateBuilder<int>("other");
        CpuValue<bool> decision = other.Stage("decision", other.Input, static _ => true);
        CpuCondition foreignCondition = other.Branch("branch", decision).True;
        Assert.Throws<ArgumentException>(() => parent.StageAsync("result", parent.Input, parent.Input, parent.Input, parent.Input, parent.Input, parent.Input, parent.Input, parent.Input, default(CpuValue<int>), (a1, a2, a3, a4, a5, a6, a7, a8, a9, token) => ValueTask.FromResult(a1)));
        Assert.Throws<ArgumentException>(() => parent.StageAsync("result", parent.Input, parent.Input, parent.Input, parent.Input, parent.Input, parent.Input, parent.Input, parent.Input, other.Input, (a1, a2, a3, a4, a5, a6, a7, a8, a9, token) => ValueTask.FromResult(a1)));
        Assert.Throws<ArgumentException>(() => parent.StageAsync("result", parent.Input, parent.Input, parent.Input, parent.Input, parent.Input, parent.Input, parent.Input, parent.Input, parent.Input, (a1, a2, a3, a4, a5, a6, a7, a8, a9, token) => ValueTask.FromResult(a1), foreignCondition));
        Assert.Throws<ArgumentNullException>(() => parent.StageAsync("result", parent.Input, parent.Input, parent.Input, parent.Input, parent.Input, parent.Input, parent.Input, parent.Input, parent.Input, (Func<int, int, int, int, int, int, int, int, int, CancellationToken, ValueTask<int>>)null!));
        CpuValue<int> output = parent.StageAsync("result", parent.Input, parent.Input, parent.Input, parent.Input, parent.Input, parent.Input, parent.Input, parent.Input, parent.Input, (a1, a2, a3, a4, a5, a6, a7, a8, a9, token) => ValueTask.FromResult(a1));
        using CompiledCpuPipeline<int, int> program = parent.Build(output);
        Assert.Equal(2, program.StageCount);
        Assert.Throws<InvalidOperationException>(() => parent.StageAsync("closed", parent.Input, parent.Input, parent.Input, parent.Input, parent.Input, parent.Input, parent.Input, parent.Input, parent.Input, (a1, a2, a3, a4, a5, a6, a7, a8, a9, token) => ValueTask.FromResult(a1)));
        other.Dispose();
        using var fixture = new CpuFixture(module);
        Assert.Equal(7, fixture.Wait(program.ExecuteAsync(7)));
    }

    /// <summary>Validates Normal 10-argument sync declarations and rollback.</summary>
    [Fact]
    public void NormalSync10Validation()
    {
        var module = new CpuPipelineModule("cpu");
        using CpuPipelineBuilder<int> parent = module.CreateBuilder<int>("parent");
        using CpuPipelineBuilder<int> other = module.CreateBuilder<int>("other");
        CpuValue<bool> decision = other.Stage("decision", other.Input, static _ => true);
        CpuCondition foreignCondition = other.Branch("branch", decision).True;
        Assert.Throws<ArgumentException>(() => parent.Stage("result", parent.Input, parent.Input, parent.Input, parent.Input, parent.Input, parent.Input, parent.Input, parent.Input, parent.Input, default(CpuValue<int>), (a1, a2, a3, a4, a5, a6, a7, a8, a9, a10) => a1));
        Assert.Throws<ArgumentException>(() => parent.Stage("result", parent.Input, parent.Input, parent.Input, parent.Input, parent.Input, parent.Input, parent.Input, parent.Input, parent.Input, other.Input, (a1, a2, a3, a4, a5, a6, a7, a8, a9, a10) => a1));
        Assert.Throws<ArgumentException>(() => parent.Stage("result", parent.Input, parent.Input, parent.Input, parent.Input, parent.Input, parent.Input, parent.Input, parent.Input, parent.Input, parent.Input, (a1, a2, a3, a4, a5, a6, a7, a8, a9, a10) => a1, foreignCondition));
        Assert.Throws<ArgumentNullException>(() => parent.Stage("result", parent.Input, parent.Input, parent.Input, parent.Input, parent.Input, parent.Input, parent.Input, parent.Input, parent.Input, parent.Input, (Func<int, int, int, int, int, int, int, int, int, int, int>)null!));
        CpuValue<int> output = parent.Stage("result", parent.Input, parent.Input, parent.Input, parent.Input, parent.Input, parent.Input, parent.Input, parent.Input, parent.Input, parent.Input, (a1, a2, a3, a4, a5, a6, a7, a8, a9, a10) => a1);
        using CompiledCpuPipeline<int, int> program = parent.Build(output);
        Assert.Equal(2, program.StageCount);
        Assert.Throws<InvalidOperationException>(() => parent.Stage("closed", parent.Input, parent.Input, parent.Input, parent.Input, parent.Input, parent.Input, parent.Input, parent.Input, parent.Input, parent.Input, (a1, a2, a3, a4, a5, a6, a7, a8, a9, a10) => a1));
        other.Dispose();
        using var fixture = new CpuFixture(module);
        Assert.Equal(7, fixture.Wait(program.ExecuteAsync(7)));
    }

    /// <summary>Validates Normal 10-argument async declarations and rollback.</summary>
    [Fact]
    public void NormalAsync10Validation()
    {
        var module = new CpuPipelineModule("cpu");
        using CpuPipelineBuilder<int> parent = module.CreateBuilder<int>("parent");
        using CpuPipelineBuilder<int> other = module.CreateBuilder<int>("other");
        CpuValue<bool> decision = other.Stage("decision", other.Input, static _ => true);
        CpuCondition foreignCondition = other.Branch("branch", decision).True;
        Assert.Throws<ArgumentException>(() => parent.StageAsync("result", parent.Input, parent.Input, parent.Input, parent.Input, parent.Input, parent.Input, parent.Input, parent.Input, parent.Input, default(CpuValue<int>), (a1, a2, a3, a4, a5, a6, a7, a8, a9, a10, token) => ValueTask.FromResult(a1)));
        Assert.Throws<ArgumentException>(() => parent.StageAsync("result", parent.Input, parent.Input, parent.Input, parent.Input, parent.Input, parent.Input, parent.Input, parent.Input, parent.Input, other.Input, (a1, a2, a3, a4, a5, a6, a7, a8, a9, a10, token) => ValueTask.FromResult(a1)));
        Assert.Throws<ArgumentException>(() => parent.StageAsync("result", parent.Input, parent.Input, parent.Input, parent.Input, parent.Input, parent.Input, parent.Input, parent.Input, parent.Input, parent.Input, (a1, a2, a3, a4, a5, a6, a7, a8, a9, a10, token) => ValueTask.FromResult(a1), foreignCondition));
        Assert.Throws<ArgumentNullException>(() => parent.StageAsync("result", parent.Input, parent.Input, parent.Input, parent.Input, parent.Input, parent.Input, parent.Input, parent.Input, parent.Input, parent.Input, (Func<int, int, int, int, int, int, int, int, int, int, CancellationToken, ValueTask<int>>)null!));
        CpuValue<int> output = parent.StageAsync("result", parent.Input, parent.Input, parent.Input, parent.Input, parent.Input, parent.Input, parent.Input, parent.Input, parent.Input, parent.Input, (a1, a2, a3, a4, a5, a6, a7, a8, a9, a10, token) => ValueTask.FromResult(a1));
        using CompiledCpuPipeline<int, int> program = parent.Build(output);
        Assert.Equal(2, program.StageCount);
        Assert.Throws<InvalidOperationException>(() => parent.StageAsync("closed", parent.Input, parent.Input, parent.Input, parent.Input, parent.Input, parent.Input, parent.Input, parent.Input, parent.Input, parent.Input, (a1, a2, a3, a4, a5, a6, a7, a8, a9, a10, token) => ValueTask.FromResult(a1)));
        other.Dispose();
        using var fixture = new CpuFixture(module);
        Assert.Equal(7, fixture.Wait(program.ExecuteAsync(7)));
    }

    /// <summary>Validates Template 3-argument sync declarations and rollback.</summary>
    [Fact]
    public void TemplateSync3Validation()
    {
        var module = new CpuPipelineModule("cpu");
        using var parent = new CpuPipelineTemplateBuilder<int>("parent");
        using var other = new CpuPipelineTemplateBuilder<int>("other");
        CpuTemplateValue<bool> decision = other.Stage("decision", other.Input, static _ => true);
        CpuCondition foreignCondition = other.Branch("branch", decision).True;
        Assert.Throws<ArgumentException>(() => parent.Stage("result", parent.Input, parent.Input, default(CpuTemplateValue<int>), (a1, a2, a3) => a1));
        Assert.Throws<ArgumentException>(() => parent.Stage("result", parent.Input, parent.Input, other.Input, (a1, a2, a3) => a1));
        Assert.Throws<ArgumentException>(() => parent.Stage("result", parent.Input, parent.Input, parent.Input, (a1, a2, a3) => a1, foreignCondition));
        Assert.Throws<ArgumentNullException>(() => parent.Stage("result", parent.Input, parent.Input, parent.Input, (Func<int, int, int, int>)null!));
        CpuTemplateValue<int> output = parent.Stage("result", parent.Input, parent.Input, parent.Input, (a1, a2, a3) => a1);
        using CpuPipelineTemplate<int, int> template = parent.Build(output);
        Assert.Equal(2, template.StageCount);
        Assert.Throws<InvalidOperationException>(() => parent.Stage("closed", parent.Input, parent.Input, parent.Input, (a1, a2, a3) => a1));
    }

    /// <summary>Validates Template 3-argument async declarations and rollback.</summary>
    [Fact]
    public void TemplateAsync3Validation()
    {
        var module = new CpuPipelineModule("cpu");
        using var parent = new CpuPipelineTemplateBuilder<int>("parent");
        using var other = new CpuPipelineTemplateBuilder<int>("other");
        CpuTemplateValue<bool> decision = other.Stage("decision", other.Input, static _ => true);
        CpuCondition foreignCondition = other.Branch("branch", decision).True;
        Assert.Throws<ArgumentException>(() => parent.StageAsync("result", parent.Input, parent.Input, default(CpuTemplateValue<int>), (a1, a2, a3, token) => ValueTask.FromResult(a1)));
        Assert.Throws<ArgumentException>(() => parent.StageAsync("result", parent.Input, parent.Input, other.Input, (a1, a2, a3, token) => ValueTask.FromResult(a1)));
        Assert.Throws<ArgumentException>(() => parent.StageAsync("result", parent.Input, parent.Input, parent.Input, (a1, a2, a3, token) => ValueTask.FromResult(a1), foreignCondition));
        Assert.Throws<ArgumentNullException>(() => parent.StageAsync("result", parent.Input, parent.Input, parent.Input, (Func<int, int, int, CancellationToken, ValueTask<int>>)null!));
        CpuTemplateValue<int> output = parent.StageAsync("result", parent.Input, parent.Input, parent.Input, (a1, a2, a3, token) => ValueTask.FromResult(a1));
        using CpuPipelineTemplate<int, int> template = parent.Build(output);
        Assert.Equal(2, template.StageCount);
        Assert.Throws<InvalidOperationException>(() => parent.StageAsync("closed", parent.Input, parent.Input, parent.Input, (a1, a2, a3, token) => ValueTask.FromResult(a1)));
    }

    /// <summary>Validates Template 4-argument sync declarations and rollback.</summary>
    [Fact]
    public void TemplateSync4Validation()
    {
        var module = new CpuPipelineModule("cpu");
        using var parent = new CpuPipelineTemplateBuilder<int>("parent");
        using var other = new CpuPipelineTemplateBuilder<int>("other");
        CpuTemplateValue<bool> decision = other.Stage("decision", other.Input, static _ => true);
        CpuCondition foreignCondition = other.Branch("branch", decision).True;
        Assert.Throws<ArgumentException>(() => parent.Stage("result", parent.Input, parent.Input, parent.Input, default(CpuTemplateValue<int>), (a1, a2, a3, a4) => a1));
        Assert.Throws<ArgumentException>(() => parent.Stage("result", parent.Input, parent.Input, parent.Input, other.Input, (a1, a2, a3, a4) => a1));
        Assert.Throws<ArgumentException>(() => parent.Stage("result", parent.Input, parent.Input, parent.Input, parent.Input, (a1, a2, a3, a4) => a1, foreignCondition));
        Assert.Throws<ArgumentNullException>(() => parent.Stage("result", parent.Input, parent.Input, parent.Input, parent.Input, (Func<int, int, int, int, int>)null!));
        CpuTemplateValue<int> output = parent.Stage("result", parent.Input, parent.Input, parent.Input, parent.Input, (a1, a2, a3, a4) => a1);
        using CpuPipelineTemplate<int, int> template = parent.Build(output);
        Assert.Equal(2, template.StageCount);
        Assert.Throws<InvalidOperationException>(() => parent.Stage("closed", parent.Input, parent.Input, parent.Input, parent.Input, (a1, a2, a3, a4) => a1));
    }

    /// <summary>Validates Template 4-argument async declarations and rollback.</summary>
    [Fact]
    public void TemplateAsync4Validation()
    {
        var module = new CpuPipelineModule("cpu");
        using var parent = new CpuPipelineTemplateBuilder<int>("parent");
        using var other = new CpuPipelineTemplateBuilder<int>("other");
        CpuTemplateValue<bool> decision = other.Stage("decision", other.Input, static _ => true);
        CpuCondition foreignCondition = other.Branch("branch", decision).True;
        Assert.Throws<ArgumentException>(() => parent.StageAsync("result", parent.Input, parent.Input, parent.Input, default(CpuTemplateValue<int>), (a1, a2, a3, a4, token) => ValueTask.FromResult(a1)));
        Assert.Throws<ArgumentException>(() => parent.StageAsync("result", parent.Input, parent.Input, parent.Input, other.Input, (a1, a2, a3, a4, token) => ValueTask.FromResult(a1)));
        Assert.Throws<ArgumentException>(() => parent.StageAsync("result", parent.Input, parent.Input, parent.Input, parent.Input, (a1, a2, a3, a4, token) => ValueTask.FromResult(a1), foreignCondition));
        Assert.Throws<ArgumentNullException>(() => parent.StageAsync("result", parent.Input, parent.Input, parent.Input, parent.Input, (Func<int, int, int, int, CancellationToken, ValueTask<int>>)null!));
        CpuTemplateValue<int> output = parent.StageAsync("result", parent.Input, parent.Input, parent.Input, parent.Input, (a1, a2, a3, a4, token) => ValueTask.FromResult(a1));
        using CpuPipelineTemplate<int, int> template = parent.Build(output);
        Assert.Equal(2, template.StageCount);
        Assert.Throws<InvalidOperationException>(() => parent.StageAsync("closed", parent.Input, parent.Input, parent.Input, parent.Input, (a1, a2, a3, a4, token) => ValueTask.FromResult(a1)));
    }

    /// <summary>Validates Template 5-argument sync declarations and rollback.</summary>
    [Fact]
    public void TemplateSync5Validation()
    {
        var module = new CpuPipelineModule("cpu");
        using var parent = new CpuPipelineTemplateBuilder<int>("parent");
        using var other = new CpuPipelineTemplateBuilder<int>("other");
        CpuTemplateValue<bool> decision = other.Stage("decision", other.Input, static _ => true);
        CpuCondition foreignCondition = other.Branch("branch", decision).True;
        Assert.Throws<ArgumentException>(() => parent.Stage("result", parent.Input, parent.Input, parent.Input, parent.Input, default(CpuTemplateValue<int>), (a1, a2, a3, a4, a5) => a1));
        Assert.Throws<ArgumentException>(() => parent.Stage("result", parent.Input, parent.Input, parent.Input, parent.Input, other.Input, (a1, a2, a3, a4, a5) => a1));
        Assert.Throws<ArgumentException>(() => parent.Stage("result", parent.Input, parent.Input, parent.Input, parent.Input, parent.Input, (a1, a2, a3, a4, a5) => a1, foreignCondition));
        Assert.Throws<ArgumentNullException>(() => parent.Stage("result", parent.Input, parent.Input, parent.Input, parent.Input, parent.Input, (Func<int, int, int, int, int, int>)null!));
        CpuTemplateValue<int> output = parent.Stage("result", parent.Input, parent.Input, parent.Input, parent.Input, parent.Input, (a1, a2, a3, a4, a5) => a1);
        using CpuPipelineTemplate<int, int> template = parent.Build(output);
        Assert.Equal(2, template.StageCount);
        Assert.Throws<InvalidOperationException>(() => parent.Stage("closed", parent.Input, parent.Input, parent.Input, parent.Input, parent.Input, (a1, a2, a3, a4, a5) => a1));
    }

    /// <summary>Validates Template 5-argument async declarations and rollback.</summary>
    [Fact]
    public void TemplateAsync5Validation()
    {
        var module = new CpuPipelineModule("cpu");
        using var parent = new CpuPipelineTemplateBuilder<int>("parent");
        using var other = new CpuPipelineTemplateBuilder<int>("other");
        CpuTemplateValue<bool> decision = other.Stage("decision", other.Input, static _ => true);
        CpuCondition foreignCondition = other.Branch("branch", decision).True;
        Assert.Throws<ArgumentException>(() => parent.StageAsync("result", parent.Input, parent.Input, parent.Input, parent.Input, default(CpuTemplateValue<int>), (a1, a2, a3, a4, a5, token) => ValueTask.FromResult(a1)));
        Assert.Throws<ArgumentException>(() => parent.StageAsync("result", parent.Input, parent.Input, parent.Input, parent.Input, other.Input, (a1, a2, a3, a4, a5, token) => ValueTask.FromResult(a1)));
        Assert.Throws<ArgumentException>(() => parent.StageAsync("result", parent.Input, parent.Input, parent.Input, parent.Input, parent.Input, (a1, a2, a3, a4, a5, token) => ValueTask.FromResult(a1), foreignCondition));
        Assert.Throws<ArgumentNullException>(() => parent.StageAsync("result", parent.Input, parent.Input, parent.Input, parent.Input, parent.Input, (Func<int, int, int, int, int, CancellationToken, ValueTask<int>>)null!));
        CpuTemplateValue<int> output = parent.StageAsync("result", parent.Input, parent.Input, parent.Input, parent.Input, parent.Input, (a1, a2, a3, a4, a5, token) => ValueTask.FromResult(a1));
        using CpuPipelineTemplate<int, int> template = parent.Build(output);
        Assert.Equal(2, template.StageCount);
        Assert.Throws<InvalidOperationException>(() => parent.StageAsync("closed", parent.Input, parent.Input, parent.Input, parent.Input, parent.Input, (a1, a2, a3, a4, a5, token) => ValueTask.FromResult(a1)));
    }

    /// <summary>Validates Template 6-argument sync declarations and rollback.</summary>
    [Fact]
    public void TemplateSync6Validation()
    {
        var module = new CpuPipelineModule("cpu");
        using var parent = new CpuPipelineTemplateBuilder<int>("parent");
        using var other = new CpuPipelineTemplateBuilder<int>("other");
        CpuTemplateValue<bool> decision = other.Stage("decision", other.Input, static _ => true);
        CpuCondition foreignCondition = other.Branch("branch", decision).True;
        Assert.Throws<ArgumentException>(() => parent.Stage("result", parent.Input, parent.Input, parent.Input, parent.Input, parent.Input, default(CpuTemplateValue<int>), (a1, a2, a3, a4, a5, a6) => a1));
        Assert.Throws<ArgumentException>(() => parent.Stage("result", parent.Input, parent.Input, parent.Input, parent.Input, parent.Input, other.Input, (a1, a2, a3, a4, a5, a6) => a1));
        Assert.Throws<ArgumentException>(() => parent.Stage("result", parent.Input, parent.Input, parent.Input, parent.Input, parent.Input, parent.Input, (a1, a2, a3, a4, a5, a6) => a1, foreignCondition));
        Assert.Throws<ArgumentNullException>(() => parent.Stage("result", parent.Input, parent.Input, parent.Input, parent.Input, parent.Input, parent.Input, (Func<int, int, int, int, int, int, int>)null!));
        CpuTemplateValue<int> output = parent.Stage("result", parent.Input, parent.Input, parent.Input, parent.Input, parent.Input, parent.Input, (a1, a2, a3, a4, a5, a6) => a1);
        using CpuPipelineTemplate<int, int> template = parent.Build(output);
        Assert.Equal(2, template.StageCount);
        Assert.Throws<InvalidOperationException>(() => parent.Stage("closed", parent.Input, parent.Input, parent.Input, parent.Input, parent.Input, parent.Input, (a1, a2, a3, a4, a5, a6) => a1));
    }

    /// <summary>Validates Template 6-argument async declarations and rollback.</summary>
    [Fact]
    public void TemplateAsync6Validation()
    {
        var module = new CpuPipelineModule("cpu");
        using var parent = new CpuPipelineTemplateBuilder<int>("parent");
        using var other = new CpuPipelineTemplateBuilder<int>("other");
        CpuTemplateValue<bool> decision = other.Stage("decision", other.Input, static _ => true);
        CpuCondition foreignCondition = other.Branch("branch", decision).True;
        Assert.Throws<ArgumentException>(() => parent.StageAsync("result", parent.Input, parent.Input, parent.Input, parent.Input, parent.Input, default(CpuTemplateValue<int>), (a1, a2, a3, a4, a5, a6, token) => ValueTask.FromResult(a1)));
        Assert.Throws<ArgumentException>(() => parent.StageAsync("result", parent.Input, parent.Input, parent.Input, parent.Input, parent.Input, other.Input, (a1, a2, a3, a4, a5, a6, token) => ValueTask.FromResult(a1)));
        Assert.Throws<ArgumentException>(() => parent.StageAsync("result", parent.Input, parent.Input, parent.Input, parent.Input, parent.Input, parent.Input, (a1, a2, a3, a4, a5, a6, token) => ValueTask.FromResult(a1), foreignCondition));
        Assert.Throws<ArgumentNullException>(() => parent.StageAsync("result", parent.Input, parent.Input, parent.Input, parent.Input, parent.Input, parent.Input, (Func<int, int, int, int, int, int, CancellationToken, ValueTask<int>>)null!));
        CpuTemplateValue<int> output = parent.StageAsync("result", parent.Input, parent.Input, parent.Input, parent.Input, parent.Input, parent.Input, (a1, a2, a3, a4, a5, a6, token) => ValueTask.FromResult(a1));
        using CpuPipelineTemplate<int, int> template = parent.Build(output);
        Assert.Equal(2, template.StageCount);
        Assert.Throws<InvalidOperationException>(() => parent.StageAsync("closed", parent.Input, parent.Input, parent.Input, parent.Input, parent.Input, parent.Input, (a1, a2, a3, a4, a5, a6, token) => ValueTask.FromResult(a1)));
    }

    /// <summary>Validates Template 7-argument sync declarations and rollback.</summary>
    [Fact]
    public void TemplateSync7Validation()
    {
        var module = new CpuPipelineModule("cpu");
        using var parent = new CpuPipelineTemplateBuilder<int>("parent");
        using var other = new CpuPipelineTemplateBuilder<int>("other");
        CpuTemplateValue<bool> decision = other.Stage("decision", other.Input, static _ => true);
        CpuCondition foreignCondition = other.Branch("branch", decision).True;
        Assert.Throws<ArgumentException>(() => parent.Stage("result", parent.Input, parent.Input, parent.Input, parent.Input, parent.Input, parent.Input, default(CpuTemplateValue<int>), (a1, a2, a3, a4, a5, a6, a7) => a1));
        Assert.Throws<ArgumentException>(() => parent.Stage("result", parent.Input, parent.Input, parent.Input, parent.Input, parent.Input, parent.Input, other.Input, (a1, a2, a3, a4, a5, a6, a7) => a1));
        Assert.Throws<ArgumentException>(() => parent.Stage("result", parent.Input, parent.Input, parent.Input, parent.Input, parent.Input, parent.Input, parent.Input, (a1, a2, a3, a4, a5, a6, a7) => a1, foreignCondition));
        Assert.Throws<ArgumentNullException>(() => parent.Stage("result", parent.Input, parent.Input, parent.Input, parent.Input, parent.Input, parent.Input, parent.Input, (Func<int, int, int, int, int, int, int, int>)null!));
        CpuTemplateValue<int> output = parent.Stage("result", parent.Input, parent.Input, parent.Input, parent.Input, parent.Input, parent.Input, parent.Input, (a1, a2, a3, a4, a5, a6, a7) => a1);
        using CpuPipelineTemplate<int, int> template = parent.Build(output);
        Assert.Equal(2, template.StageCount);
        Assert.Throws<InvalidOperationException>(() => parent.Stage("closed", parent.Input, parent.Input, parent.Input, parent.Input, parent.Input, parent.Input, parent.Input, (a1, a2, a3, a4, a5, a6, a7) => a1));
    }

    /// <summary>Validates Template 7-argument async declarations and rollback.</summary>
    [Fact]
    public void TemplateAsync7Validation()
    {
        var module = new CpuPipelineModule("cpu");
        using var parent = new CpuPipelineTemplateBuilder<int>("parent");
        using var other = new CpuPipelineTemplateBuilder<int>("other");
        CpuTemplateValue<bool> decision = other.Stage("decision", other.Input, static _ => true);
        CpuCondition foreignCondition = other.Branch("branch", decision).True;
        Assert.Throws<ArgumentException>(() => parent.StageAsync("result", parent.Input, parent.Input, parent.Input, parent.Input, parent.Input, parent.Input, default(CpuTemplateValue<int>), (a1, a2, a3, a4, a5, a6, a7, token) => ValueTask.FromResult(a1)));
        Assert.Throws<ArgumentException>(() => parent.StageAsync("result", parent.Input, parent.Input, parent.Input, parent.Input, parent.Input, parent.Input, other.Input, (a1, a2, a3, a4, a5, a6, a7, token) => ValueTask.FromResult(a1)));
        Assert.Throws<ArgumentException>(() => parent.StageAsync("result", parent.Input, parent.Input, parent.Input, parent.Input, parent.Input, parent.Input, parent.Input, (a1, a2, a3, a4, a5, a6, a7, token) => ValueTask.FromResult(a1), foreignCondition));
        Assert.Throws<ArgumentNullException>(() => parent.StageAsync("result", parent.Input, parent.Input, parent.Input, parent.Input, parent.Input, parent.Input, parent.Input, (Func<int, int, int, int, int, int, int, CancellationToken, ValueTask<int>>)null!));
        CpuTemplateValue<int> output = parent.StageAsync("result", parent.Input, parent.Input, parent.Input, parent.Input, parent.Input, parent.Input, parent.Input, (a1, a2, a3, a4, a5, a6, a7, token) => ValueTask.FromResult(a1));
        using CpuPipelineTemplate<int, int> template = parent.Build(output);
        Assert.Equal(2, template.StageCount);
        Assert.Throws<InvalidOperationException>(() => parent.StageAsync("closed", parent.Input, parent.Input, parent.Input, parent.Input, parent.Input, parent.Input, parent.Input, (a1, a2, a3, a4, a5, a6, a7, token) => ValueTask.FromResult(a1)));
    }

    /// <summary>Validates Template 8-argument sync declarations and rollback.</summary>
    [Fact]
    public void TemplateSync8Validation()
    {
        var module = new CpuPipelineModule("cpu");
        using var parent = new CpuPipelineTemplateBuilder<int>("parent");
        using var other = new CpuPipelineTemplateBuilder<int>("other");
        CpuTemplateValue<bool> decision = other.Stage("decision", other.Input, static _ => true);
        CpuCondition foreignCondition = other.Branch("branch", decision).True;
        Assert.Throws<ArgumentException>(() => parent.Stage("result", parent.Input, parent.Input, parent.Input, parent.Input, parent.Input, parent.Input, parent.Input, default(CpuTemplateValue<int>), (a1, a2, a3, a4, a5, a6, a7, a8) => a1));
        Assert.Throws<ArgumentException>(() => parent.Stage("result", parent.Input, parent.Input, parent.Input, parent.Input, parent.Input, parent.Input, parent.Input, other.Input, (a1, a2, a3, a4, a5, a6, a7, a8) => a1));
        Assert.Throws<ArgumentException>(() => parent.Stage("result", parent.Input, parent.Input, parent.Input, parent.Input, parent.Input, parent.Input, parent.Input, parent.Input, (a1, a2, a3, a4, a5, a6, a7, a8) => a1, foreignCondition));
        Assert.Throws<ArgumentNullException>(() => parent.Stage("result", parent.Input, parent.Input, parent.Input, parent.Input, parent.Input, parent.Input, parent.Input, parent.Input, (Func<int, int, int, int, int, int, int, int, int>)null!));
        CpuTemplateValue<int> output = parent.Stage("result", parent.Input, parent.Input, parent.Input, parent.Input, parent.Input, parent.Input, parent.Input, parent.Input, (a1, a2, a3, a4, a5, a6, a7, a8) => a1);
        using CpuPipelineTemplate<int, int> template = parent.Build(output);
        Assert.Equal(2, template.StageCount);
        Assert.Throws<InvalidOperationException>(() => parent.Stage("closed", parent.Input, parent.Input, parent.Input, parent.Input, parent.Input, parent.Input, parent.Input, parent.Input, (a1, a2, a3, a4, a5, a6, a7, a8) => a1));
    }

    /// <summary>Validates Template 8-argument async declarations and rollback.</summary>
    [Fact]
    public void TemplateAsync8Validation()
    {
        var module = new CpuPipelineModule("cpu");
        using var parent = new CpuPipelineTemplateBuilder<int>("parent");
        using var other = new CpuPipelineTemplateBuilder<int>("other");
        CpuTemplateValue<bool> decision = other.Stage("decision", other.Input, static _ => true);
        CpuCondition foreignCondition = other.Branch("branch", decision).True;
        Assert.Throws<ArgumentException>(() => parent.StageAsync("result", parent.Input, parent.Input, parent.Input, parent.Input, parent.Input, parent.Input, parent.Input, default(CpuTemplateValue<int>), (a1, a2, a3, a4, a5, a6, a7, a8, token) => ValueTask.FromResult(a1)));
        Assert.Throws<ArgumentException>(() => parent.StageAsync("result", parent.Input, parent.Input, parent.Input, parent.Input, parent.Input, parent.Input, parent.Input, other.Input, (a1, a2, a3, a4, a5, a6, a7, a8, token) => ValueTask.FromResult(a1)));
        Assert.Throws<ArgumentException>(() => parent.StageAsync("result", parent.Input, parent.Input, parent.Input, parent.Input, parent.Input, parent.Input, parent.Input, parent.Input, (a1, a2, a3, a4, a5, a6, a7, a8, token) => ValueTask.FromResult(a1), foreignCondition));
        Assert.Throws<ArgumentNullException>(() => parent.StageAsync("result", parent.Input, parent.Input, parent.Input, parent.Input, parent.Input, parent.Input, parent.Input, parent.Input, (Func<int, int, int, int, int, int, int, int, CancellationToken, ValueTask<int>>)null!));
        CpuTemplateValue<int> output = parent.StageAsync("result", parent.Input, parent.Input, parent.Input, parent.Input, parent.Input, parent.Input, parent.Input, parent.Input, (a1, a2, a3, a4, a5, a6, a7, a8, token) => ValueTask.FromResult(a1));
        using CpuPipelineTemplate<int, int> template = parent.Build(output);
        Assert.Equal(2, template.StageCount);
        Assert.Throws<InvalidOperationException>(() => parent.StageAsync("closed", parent.Input, parent.Input, parent.Input, parent.Input, parent.Input, parent.Input, parent.Input, parent.Input, (a1, a2, a3, a4, a5, a6, a7, a8, token) => ValueTask.FromResult(a1)));
    }

    /// <summary>Validates Template 9-argument sync declarations and rollback.</summary>
    [Fact]
    public void TemplateSync9Validation()
    {
        var module = new CpuPipelineModule("cpu");
        using var parent = new CpuPipelineTemplateBuilder<int>("parent");
        using var other = new CpuPipelineTemplateBuilder<int>("other");
        CpuTemplateValue<bool> decision = other.Stage("decision", other.Input, static _ => true);
        CpuCondition foreignCondition = other.Branch("branch", decision).True;
        Assert.Throws<ArgumentException>(() => parent.Stage("result", parent.Input, parent.Input, parent.Input, parent.Input, parent.Input, parent.Input, parent.Input, parent.Input, default(CpuTemplateValue<int>), (a1, a2, a3, a4, a5, a6, a7, a8, a9) => a1));
        Assert.Throws<ArgumentException>(() => parent.Stage("result", parent.Input, parent.Input, parent.Input, parent.Input, parent.Input, parent.Input, parent.Input, parent.Input, other.Input, (a1, a2, a3, a4, a5, a6, a7, a8, a9) => a1));
        Assert.Throws<ArgumentException>(() => parent.Stage("result", parent.Input, parent.Input, parent.Input, parent.Input, parent.Input, parent.Input, parent.Input, parent.Input, parent.Input, (a1, a2, a3, a4, a5, a6, a7, a8, a9) => a1, foreignCondition));
        Assert.Throws<ArgumentNullException>(() => parent.Stage("result", parent.Input, parent.Input, parent.Input, parent.Input, parent.Input, parent.Input, parent.Input, parent.Input, parent.Input, (Func<int, int, int, int, int, int, int, int, int, int>)null!));
        CpuTemplateValue<int> output = parent.Stage("result", parent.Input, parent.Input, parent.Input, parent.Input, parent.Input, parent.Input, parent.Input, parent.Input, parent.Input, (a1, a2, a3, a4, a5, a6, a7, a8, a9) => a1);
        using CpuPipelineTemplate<int, int> template = parent.Build(output);
        Assert.Equal(2, template.StageCount);
        Assert.Throws<InvalidOperationException>(() => parent.Stage("closed", parent.Input, parent.Input, parent.Input, parent.Input, parent.Input, parent.Input, parent.Input, parent.Input, parent.Input, (a1, a2, a3, a4, a5, a6, a7, a8, a9) => a1));
    }

    /// <summary>Validates Template 9-argument async declarations and rollback.</summary>
    [Fact]
    public void TemplateAsync9Validation()
    {
        var module = new CpuPipelineModule("cpu");
        using var parent = new CpuPipelineTemplateBuilder<int>("parent");
        using var other = new CpuPipelineTemplateBuilder<int>("other");
        CpuTemplateValue<bool> decision = other.Stage("decision", other.Input, static _ => true);
        CpuCondition foreignCondition = other.Branch("branch", decision).True;
        Assert.Throws<ArgumentException>(() => parent.StageAsync("result", parent.Input, parent.Input, parent.Input, parent.Input, parent.Input, parent.Input, parent.Input, parent.Input, default(CpuTemplateValue<int>), (a1, a2, a3, a4, a5, a6, a7, a8, a9, token) => ValueTask.FromResult(a1)));
        Assert.Throws<ArgumentException>(() => parent.StageAsync("result", parent.Input, parent.Input, parent.Input, parent.Input, parent.Input, parent.Input, parent.Input, parent.Input, other.Input, (a1, a2, a3, a4, a5, a6, a7, a8, a9, token) => ValueTask.FromResult(a1)));
        Assert.Throws<ArgumentException>(() => parent.StageAsync("result", parent.Input, parent.Input, parent.Input, parent.Input, parent.Input, parent.Input, parent.Input, parent.Input, parent.Input, (a1, a2, a3, a4, a5, a6, a7, a8, a9, token) => ValueTask.FromResult(a1), foreignCondition));
        Assert.Throws<ArgumentNullException>(() => parent.StageAsync("result", parent.Input, parent.Input, parent.Input, parent.Input, parent.Input, parent.Input, parent.Input, parent.Input, parent.Input, (Func<int, int, int, int, int, int, int, int, int, CancellationToken, ValueTask<int>>)null!));
        CpuTemplateValue<int> output = parent.StageAsync("result", parent.Input, parent.Input, parent.Input, parent.Input, parent.Input, parent.Input, parent.Input, parent.Input, parent.Input, (a1, a2, a3, a4, a5, a6, a7, a8, a9, token) => ValueTask.FromResult(a1));
        using CpuPipelineTemplate<int, int> template = parent.Build(output);
        Assert.Equal(2, template.StageCount);
        Assert.Throws<InvalidOperationException>(() => parent.StageAsync("closed", parent.Input, parent.Input, parent.Input, parent.Input, parent.Input, parent.Input, parent.Input, parent.Input, parent.Input, (a1, a2, a3, a4, a5, a6, a7, a8, a9, token) => ValueTask.FromResult(a1)));
    }

    /// <summary>Validates Template 10-argument sync declarations and rollback.</summary>
    [Fact]
    public void TemplateSync10Validation()
    {
        var module = new CpuPipelineModule("cpu");
        using var parent = new CpuPipelineTemplateBuilder<int>("parent");
        using var other = new CpuPipelineTemplateBuilder<int>("other");
        CpuTemplateValue<bool> decision = other.Stage("decision", other.Input, static _ => true);
        CpuCondition foreignCondition = other.Branch("branch", decision).True;
        Assert.Throws<ArgumentException>(() => parent.Stage("result", parent.Input, parent.Input, parent.Input, parent.Input, parent.Input, parent.Input, parent.Input, parent.Input, parent.Input, default(CpuTemplateValue<int>), (a1, a2, a3, a4, a5, a6, a7, a8, a9, a10) => a1));
        Assert.Throws<ArgumentException>(() => parent.Stage("result", parent.Input, parent.Input, parent.Input, parent.Input, parent.Input, parent.Input, parent.Input, parent.Input, parent.Input, other.Input, (a1, a2, a3, a4, a5, a6, a7, a8, a9, a10) => a1));
        Assert.Throws<ArgumentException>(() => parent.Stage("result", parent.Input, parent.Input, parent.Input, parent.Input, parent.Input, parent.Input, parent.Input, parent.Input, parent.Input, parent.Input, (a1, a2, a3, a4, a5, a6, a7, a8, a9, a10) => a1, foreignCondition));
        Assert.Throws<ArgumentNullException>(() => parent.Stage("result", parent.Input, parent.Input, parent.Input, parent.Input, parent.Input, parent.Input, parent.Input, parent.Input, parent.Input, parent.Input, (Func<int, int, int, int, int, int, int, int, int, int, int>)null!));
        CpuTemplateValue<int> output = parent.Stage("result", parent.Input, parent.Input, parent.Input, parent.Input, parent.Input, parent.Input, parent.Input, parent.Input, parent.Input, parent.Input, (a1, a2, a3, a4, a5, a6, a7, a8, a9, a10) => a1);
        using CpuPipelineTemplate<int, int> template = parent.Build(output);
        Assert.Equal(2, template.StageCount);
        Assert.Throws<InvalidOperationException>(() => parent.Stage("closed", parent.Input, parent.Input, parent.Input, parent.Input, parent.Input, parent.Input, parent.Input, parent.Input, parent.Input, parent.Input, (a1, a2, a3, a4, a5, a6, a7, a8, a9, a10) => a1));
    }

    /// <summary>Validates Template 10-argument async declarations and rollback.</summary>
    [Fact]
    public void TemplateAsync10Validation()
    {
        var module = new CpuPipelineModule("cpu");
        using var parent = new CpuPipelineTemplateBuilder<int>("parent");
        using var other = new CpuPipelineTemplateBuilder<int>("other");
        CpuTemplateValue<bool> decision = other.Stage("decision", other.Input, static _ => true);
        CpuCondition foreignCondition = other.Branch("branch", decision).True;
        Assert.Throws<ArgumentException>(() => parent.StageAsync("result", parent.Input, parent.Input, parent.Input, parent.Input, parent.Input, parent.Input, parent.Input, parent.Input, parent.Input, default(CpuTemplateValue<int>), (a1, a2, a3, a4, a5, a6, a7, a8, a9, a10, token) => ValueTask.FromResult(a1)));
        Assert.Throws<ArgumentException>(() => parent.StageAsync("result", parent.Input, parent.Input, parent.Input, parent.Input, parent.Input, parent.Input, parent.Input, parent.Input, parent.Input, other.Input, (a1, a2, a3, a4, a5, a6, a7, a8, a9, a10, token) => ValueTask.FromResult(a1)));
        Assert.Throws<ArgumentException>(() => parent.StageAsync("result", parent.Input, parent.Input, parent.Input, parent.Input, parent.Input, parent.Input, parent.Input, parent.Input, parent.Input, parent.Input, (a1, a2, a3, a4, a5, a6, a7, a8, a9, a10, token) => ValueTask.FromResult(a1), foreignCondition));
        Assert.Throws<ArgumentNullException>(() => parent.StageAsync("result", parent.Input, parent.Input, parent.Input, parent.Input, parent.Input, parent.Input, parent.Input, parent.Input, parent.Input, parent.Input, (Func<int, int, int, int, int, int, int, int, int, int, CancellationToken, ValueTask<int>>)null!));
        CpuTemplateValue<int> output = parent.StageAsync("result", parent.Input, parent.Input, parent.Input, parent.Input, parent.Input, parent.Input, parent.Input, parent.Input, parent.Input, parent.Input, (a1, a2, a3, a4, a5, a6, a7, a8, a9, a10, token) => ValueTask.FromResult(a1));
        using CpuPipelineTemplate<int, int> template = parent.Build(output);
        Assert.Equal(2, template.StageCount);
        Assert.Throws<InvalidOperationException>(() => parent.StageAsync("closed", parent.Input, parent.Input, parent.Input, parent.Input, parent.Input, parent.Input, parent.Input, parent.Input, parent.Input, parent.Input, (a1, a2, a3, a4, a5, a6, a7, a8, a9, a10, token) => ValueTask.FromResult(a1)));
    }

    /// <summary>Validates Child 3-argument sync declarations and rollback.</summary>
    [Fact]
    public void ChildSync3Validation()
    {
        var module = new CpuPipelineModule("cpu");
        using CpuPipelineBuilder<int> parent = module.CreateBuilder<int>("parent");
        using CpuPipelineBuilder<int> other = module.CreateBuilder<int>("other");
        CpuValue<bool> decision = other.Stage("decision", other.Input, static _ => true);
        CpuCondition foreignCondition = other.Branch("branch", decision).True;
        CpuValue<int> result = parent.SubPipeline("child", parent.Input, child =>
        {
            Assert.Throws<ArgumentException>(() => child.Stage("result", child.Input, child.Input, default(CpuValue<int>), (a1, a2, a3) => a1));
            Assert.Throws<ArgumentException>(() => child.Stage("result", child.Input, child.Input, parent.Input, (a1, a2, a3) => a1));
            Assert.Throws<ArgumentException>(() => child.Stage("result", child.Input, child.Input, child.Input, (a1, a2, a3) => a1, foreignCondition));
            Assert.Throws<ArgumentNullException>(() => child.Stage("result", child.Input, child.Input, child.Input, (Func<int, int, int, int>)null!));
            CpuValue<int> output = child.Stage("result", child.Input, child.Input, child.Input, (a1, a2, a3) => a1);
            Assert.Throws<InvalidOperationException>(() => parent.Stage("reentrant", parent.Input, parent.Input, parent.Input, (a1, a2, a3) => a1));
            return output;
        });
        using CompiledCpuPipeline<int, int> program = parent.Build(result);
        Assert.Equal(4, program.StageCount);
        Assert.Throws<InvalidOperationException>(() => parent.Stage("closed", parent.Input, parent.Input, parent.Input, (a1, a2, a3) => a1));
        other.Dispose();
        using var fixture = new CpuFixture(module);
        Assert.Equal(7, fixture.Wait(program.ExecuteAsync(7)));
    }

    /// <summary>Validates Child 3-argument async declarations and rollback.</summary>
    [Fact]
    public void ChildAsync3Validation()
    {
        var module = new CpuPipelineModule("cpu");
        using CpuPipelineBuilder<int> parent = module.CreateBuilder<int>("parent");
        using CpuPipelineBuilder<int> other = module.CreateBuilder<int>("other");
        CpuValue<bool> decision = other.Stage("decision", other.Input, static _ => true);
        CpuCondition foreignCondition = other.Branch("branch", decision).True;
        CpuValue<int> result = parent.SubPipeline("child", parent.Input, child =>
        {
            Assert.Throws<ArgumentException>(() => child.StageAsync("result", child.Input, child.Input, default(CpuValue<int>), (a1, a2, a3, token) => ValueTask.FromResult(a1)));
            Assert.Throws<ArgumentException>(() => child.StageAsync("result", child.Input, child.Input, parent.Input, (a1, a2, a3, token) => ValueTask.FromResult(a1)));
            Assert.Throws<ArgumentException>(() => child.StageAsync("result", child.Input, child.Input, child.Input, (a1, a2, a3, token) => ValueTask.FromResult(a1), foreignCondition));
            Assert.Throws<ArgumentNullException>(() => child.StageAsync("result", child.Input, child.Input, child.Input, (Func<int, int, int, CancellationToken, ValueTask<int>>)null!));
            CpuValue<int> output = child.StageAsync("result", child.Input, child.Input, child.Input, (a1, a2, a3, token) => ValueTask.FromResult(a1));
            Assert.Throws<InvalidOperationException>(() => parent.Stage("reentrant", parent.Input, parent.Input, parent.Input, (a1, a2, a3) => a1));
            return output;
        });
        using CompiledCpuPipeline<int, int> program = parent.Build(result);
        Assert.Equal(4, program.StageCount);
        Assert.Throws<InvalidOperationException>(() => parent.StageAsync("closed", parent.Input, parent.Input, parent.Input, (a1, a2, a3, token) => ValueTask.FromResult(a1)));
        other.Dispose();
        using var fixture = new CpuFixture(module);
        Assert.Equal(7, fixture.Wait(program.ExecuteAsync(7)));
    }

    /// <summary>Validates Child 4-argument sync declarations and rollback.</summary>
    [Fact]
    public void ChildSync4Validation()
    {
        var module = new CpuPipelineModule("cpu");
        using CpuPipelineBuilder<int> parent = module.CreateBuilder<int>("parent");
        using CpuPipelineBuilder<int> other = module.CreateBuilder<int>("other");
        CpuValue<bool> decision = other.Stage("decision", other.Input, static _ => true);
        CpuCondition foreignCondition = other.Branch("branch", decision).True;
        CpuValue<int> result = parent.SubPipeline("child", parent.Input, child =>
        {
            Assert.Throws<ArgumentException>(() => child.Stage("result", child.Input, child.Input, child.Input, default(CpuValue<int>), (a1, a2, a3, a4) => a1));
            Assert.Throws<ArgumentException>(() => child.Stage("result", child.Input, child.Input, child.Input, parent.Input, (a1, a2, a3, a4) => a1));
            Assert.Throws<ArgumentException>(() => child.Stage("result", child.Input, child.Input, child.Input, child.Input, (a1, a2, a3, a4) => a1, foreignCondition));
            Assert.Throws<ArgumentNullException>(() => child.Stage("result", child.Input, child.Input, child.Input, child.Input, (Func<int, int, int, int, int>)null!));
            CpuValue<int> output = child.Stage("result", child.Input, child.Input, child.Input, child.Input, (a1, a2, a3, a4) => a1);
            Assert.Throws<InvalidOperationException>(() => parent.Stage("reentrant", parent.Input, parent.Input, parent.Input, parent.Input, (a1, a2, a3, a4) => a1));
            return output;
        });
        using CompiledCpuPipeline<int, int> program = parent.Build(result);
        Assert.Equal(4, program.StageCount);
        Assert.Throws<InvalidOperationException>(() => parent.Stage("closed", parent.Input, parent.Input, parent.Input, parent.Input, (a1, a2, a3, a4) => a1));
        other.Dispose();
        using var fixture = new CpuFixture(module);
        Assert.Equal(7, fixture.Wait(program.ExecuteAsync(7)));
    }

    /// <summary>Validates Child 4-argument async declarations and rollback.</summary>
    [Fact]
    public void ChildAsync4Validation()
    {
        var module = new CpuPipelineModule("cpu");
        using CpuPipelineBuilder<int> parent = module.CreateBuilder<int>("parent");
        using CpuPipelineBuilder<int> other = module.CreateBuilder<int>("other");
        CpuValue<bool> decision = other.Stage("decision", other.Input, static _ => true);
        CpuCondition foreignCondition = other.Branch("branch", decision).True;
        CpuValue<int> result = parent.SubPipeline("child", parent.Input, child =>
        {
            Assert.Throws<ArgumentException>(() => child.StageAsync("result", child.Input, child.Input, child.Input, default(CpuValue<int>), (a1, a2, a3, a4, token) => ValueTask.FromResult(a1)));
            Assert.Throws<ArgumentException>(() => child.StageAsync("result", child.Input, child.Input, child.Input, parent.Input, (a1, a2, a3, a4, token) => ValueTask.FromResult(a1)));
            Assert.Throws<ArgumentException>(() => child.StageAsync("result", child.Input, child.Input, child.Input, child.Input, (a1, a2, a3, a4, token) => ValueTask.FromResult(a1), foreignCondition));
            Assert.Throws<ArgumentNullException>(() => child.StageAsync("result", child.Input, child.Input, child.Input, child.Input, (Func<int, int, int, int, CancellationToken, ValueTask<int>>)null!));
            CpuValue<int> output = child.StageAsync("result", child.Input, child.Input, child.Input, child.Input, (a1, a2, a3, a4, token) => ValueTask.FromResult(a1));
            Assert.Throws<InvalidOperationException>(() => parent.Stage("reentrant", parent.Input, parent.Input, parent.Input, parent.Input, (a1, a2, a3, a4) => a1));
            return output;
        });
        using CompiledCpuPipeline<int, int> program = parent.Build(result);
        Assert.Equal(4, program.StageCount);
        Assert.Throws<InvalidOperationException>(() => parent.StageAsync("closed", parent.Input, parent.Input, parent.Input, parent.Input, (a1, a2, a3, a4, token) => ValueTask.FromResult(a1)));
        other.Dispose();
        using var fixture = new CpuFixture(module);
        Assert.Equal(7, fixture.Wait(program.ExecuteAsync(7)));
    }

    /// <summary>Validates Child 5-argument sync declarations and rollback.</summary>
    [Fact]
    public void ChildSync5Validation()
    {
        var module = new CpuPipelineModule("cpu");
        using CpuPipelineBuilder<int> parent = module.CreateBuilder<int>("parent");
        using CpuPipelineBuilder<int> other = module.CreateBuilder<int>("other");
        CpuValue<bool> decision = other.Stage("decision", other.Input, static _ => true);
        CpuCondition foreignCondition = other.Branch("branch", decision).True;
        CpuValue<int> result = parent.SubPipeline("child", parent.Input, child =>
        {
            Assert.Throws<ArgumentException>(() => child.Stage("result", child.Input, child.Input, child.Input, child.Input, default(CpuValue<int>), (a1, a2, a3, a4, a5) => a1));
            Assert.Throws<ArgumentException>(() => child.Stage("result", child.Input, child.Input, child.Input, child.Input, parent.Input, (a1, a2, a3, a4, a5) => a1));
            Assert.Throws<ArgumentException>(() => child.Stage("result", child.Input, child.Input, child.Input, child.Input, child.Input, (a1, a2, a3, a4, a5) => a1, foreignCondition));
            Assert.Throws<ArgumentNullException>(() => child.Stage("result", child.Input, child.Input, child.Input, child.Input, child.Input, (Func<int, int, int, int, int, int>)null!));
            CpuValue<int> output = child.Stage("result", child.Input, child.Input, child.Input, child.Input, child.Input, (a1, a2, a3, a4, a5) => a1);
            Assert.Throws<InvalidOperationException>(() => parent.Stage("reentrant", parent.Input, parent.Input, parent.Input, parent.Input, parent.Input, (a1, a2, a3, a4, a5) => a1));
            return output;
        });
        using CompiledCpuPipeline<int, int> program = parent.Build(result);
        Assert.Equal(4, program.StageCount);
        Assert.Throws<InvalidOperationException>(() => parent.Stage("closed", parent.Input, parent.Input, parent.Input, parent.Input, parent.Input, (a1, a2, a3, a4, a5) => a1));
        other.Dispose();
        using var fixture = new CpuFixture(module);
        Assert.Equal(7, fixture.Wait(program.ExecuteAsync(7)));
    }

    /// <summary>Validates Child 5-argument async declarations and rollback.</summary>
    [Fact]
    public void ChildAsync5Validation()
    {
        var module = new CpuPipelineModule("cpu");
        using CpuPipelineBuilder<int> parent = module.CreateBuilder<int>("parent");
        using CpuPipelineBuilder<int> other = module.CreateBuilder<int>("other");
        CpuValue<bool> decision = other.Stage("decision", other.Input, static _ => true);
        CpuCondition foreignCondition = other.Branch("branch", decision).True;
        CpuValue<int> result = parent.SubPipeline("child", parent.Input, child =>
        {
            Assert.Throws<ArgumentException>(() => child.StageAsync("result", child.Input, child.Input, child.Input, child.Input, default(CpuValue<int>), (a1, a2, a3, a4, a5, token) => ValueTask.FromResult(a1)));
            Assert.Throws<ArgumentException>(() => child.StageAsync("result", child.Input, child.Input, child.Input, child.Input, parent.Input, (a1, a2, a3, a4, a5, token) => ValueTask.FromResult(a1)));
            Assert.Throws<ArgumentException>(() => child.StageAsync("result", child.Input, child.Input, child.Input, child.Input, child.Input, (a1, a2, a3, a4, a5, token) => ValueTask.FromResult(a1), foreignCondition));
            Assert.Throws<ArgumentNullException>(() => child.StageAsync("result", child.Input, child.Input, child.Input, child.Input, child.Input, (Func<int, int, int, int, int, CancellationToken, ValueTask<int>>)null!));
            CpuValue<int> output = child.StageAsync("result", child.Input, child.Input, child.Input, child.Input, child.Input, (a1, a2, a3, a4, a5, token) => ValueTask.FromResult(a1));
            Assert.Throws<InvalidOperationException>(() => parent.Stage("reentrant", parent.Input, parent.Input, parent.Input, parent.Input, parent.Input, (a1, a2, a3, a4, a5) => a1));
            return output;
        });
        using CompiledCpuPipeline<int, int> program = parent.Build(result);
        Assert.Equal(4, program.StageCount);
        Assert.Throws<InvalidOperationException>(() => parent.StageAsync("closed", parent.Input, parent.Input, parent.Input, parent.Input, parent.Input, (a1, a2, a3, a4, a5, token) => ValueTask.FromResult(a1)));
        other.Dispose();
        using var fixture = new CpuFixture(module);
        Assert.Equal(7, fixture.Wait(program.ExecuteAsync(7)));
    }

    /// <summary>Validates Child 6-argument sync declarations and rollback.</summary>
    [Fact]
    public void ChildSync6Validation()
    {
        var module = new CpuPipelineModule("cpu");
        using CpuPipelineBuilder<int> parent = module.CreateBuilder<int>("parent");
        using CpuPipelineBuilder<int> other = module.CreateBuilder<int>("other");
        CpuValue<bool> decision = other.Stage("decision", other.Input, static _ => true);
        CpuCondition foreignCondition = other.Branch("branch", decision).True;
        CpuValue<int> result = parent.SubPipeline("child", parent.Input, child =>
        {
            Assert.Throws<ArgumentException>(() => child.Stage("result", child.Input, child.Input, child.Input, child.Input, child.Input, default(CpuValue<int>), (a1, a2, a3, a4, a5, a6) => a1));
            Assert.Throws<ArgumentException>(() => child.Stage("result", child.Input, child.Input, child.Input, child.Input, child.Input, parent.Input, (a1, a2, a3, a4, a5, a6) => a1));
            Assert.Throws<ArgumentException>(() => child.Stage("result", child.Input, child.Input, child.Input, child.Input, child.Input, child.Input, (a1, a2, a3, a4, a5, a6) => a1, foreignCondition));
            Assert.Throws<ArgumentNullException>(() => child.Stage("result", child.Input, child.Input, child.Input, child.Input, child.Input, child.Input, (Func<int, int, int, int, int, int, int>)null!));
            CpuValue<int> output = child.Stage("result", child.Input, child.Input, child.Input, child.Input, child.Input, child.Input, (a1, a2, a3, a4, a5, a6) => a1);
            Assert.Throws<InvalidOperationException>(() => parent.Stage("reentrant", parent.Input, parent.Input, parent.Input, parent.Input, parent.Input, parent.Input, (a1, a2, a3, a4, a5, a6) => a1));
            return output;
        });
        using CompiledCpuPipeline<int, int> program = parent.Build(result);
        Assert.Equal(4, program.StageCount);
        Assert.Throws<InvalidOperationException>(() => parent.Stage("closed", parent.Input, parent.Input, parent.Input, parent.Input, parent.Input, parent.Input, (a1, a2, a3, a4, a5, a6) => a1));
        other.Dispose();
        using var fixture = new CpuFixture(module);
        Assert.Equal(7, fixture.Wait(program.ExecuteAsync(7)));
    }

    /// <summary>Validates Child 6-argument async declarations and rollback.</summary>
    [Fact]
    public void ChildAsync6Validation()
    {
        var module = new CpuPipelineModule("cpu");
        using CpuPipelineBuilder<int> parent = module.CreateBuilder<int>("parent");
        using CpuPipelineBuilder<int> other = module.CreateBuilder<int>("other");
        CpuValue<bool> decision = other.Stage("decision", other.Input, static _ => true);
        CpuCondition foreignCondition = other.Branch("branch", decision).True;
        CpuValue<int> result = parent.SubPipeline("child", parent.Input, child =>
        {
            Assert.Throws<ArgumentException>(() => child.StageAsync("result", child.Input, child.Input, child.Input, child.Input, child.Input, default(CpuValue<int>), (a1, a2, a3, a4, a5, a6, token) => ValueTask.FromResult(a1)));
            Assert.Throws<ArgumentException>(() => child.StageAsync("result", child.Input, child.Input, child.Input, child.Input, child.Input, parent.Input, (a1, a2, a3, a4, a5, a6, token) => ValueTask.FromResult(a1)));
            Assert.Throws<ArgumentException>(() => child.StageAsync("result", child.Input, child.Input, child.Input, child.Input, child.Input, child.Input, (a1, a2, a3, a4, a5, a6, token) => ValueTask.FromResult(a1), foreignCondition));
            Assert.Throws<ArgumentNullException>(() => child.StageAsync("result", child.Input, child.Input, child.Input, child.Input, child.Input, child.Input, (Func<int, int, int, int, int, int, CancellationToken, ValueTask<int>>)null!));
            CpuValue<int> output = child.StageAsync("result", child.Input, child.Input, child.Input, child.Input, child.Input, child.Input, (a1, a2, a3, a4, a5, a6, token) => ValueTask.FromResult(a1));
            Assert.Throws<InvalidOperationException>(() => parent.Stage("reentrant", parent.Input, parent.Input, parent.Input, parent.Input, parent.Input, parent.Input, (a1, a2, a3, a4, a5, a6) => a1));
            return output;
        });
        using CompiledCpuPipeline<int, int> program = parent.Build(result);
        Assert.Equal(4, program.StageCount);
        Assert.Throws<InvalidOperationException>(() => parent.StageAsync("closed", parent.Input, parent.Input, parent.Input, parent.Input, parent.Input, parent.Input, (a1, a2, a3, a4, a5, a6, token) => ValueTask.FromResult(a1)));
        other.Dispose();
        using var fixture = new CpuFixture(module);
        Assert.Equal(7, fixture.Wait(program.ExecuteAsync(7)));
    }

    /// <summary>Validates Child 7-argument sync declarations and rollback.</summary>
    [Fact]
    public void ChildSync7Validation()
    {
        var module = new CpuPipelineModule("cpu");
        using CpuPipelineBuilder<int> parent = module.CreateBuilder<int>("parent");
        using CpuPipelineBuilder<int> other = module.CreateBuilder<int>("other");
        CpuValue<bool> decision = other.Stage("decision", other.Input, static _ => true);
        CpuCondition foreignCondition = other.Branch("branch", decision).True;
        CpuValue<int> result = parent.SubPipeline("child", parent.Input, child =>
        {
            Assert.Throws<ArgumentException>(() => child.Stage("result", child.Input, child.Input, child.Input, child.Input, child.Input, child.Input, default(CpuValue<int>), (a1, a2, a3, a4, a5, a6, a7) => a1));
            Assert.Throws<ArgumentException>(() => child.Stage("result", child.Input, child.Input, child.Input, child.Input, child.Input, child.Input, parent.Input, (a1, a2, a3, a4, a5, a6, a7) => a1));
            Assert.Throws<ArgumentException>(() => child.Stage("result", child.Input, child.Input, child.Input, child.Input, child.Input, child.Input, child.Input, (a1, a2, a3, a4, a5, a6, a7) => a1, foreignCondition));
            Assert.Throws<ArgumentNullException>(() => child.Stage("result", child.Input, child.Input, child.Input, child.Input, child.Input, child.Input, child.Input, (Func<int, int, int, int, int, int, int, int>)null!));
            CpuValue<int> output = child.Stage("result", child.Input, child.Input, child.Input, child.Input, child.Input, child.Input, child.Input, (a1, a2, a3, a4, a5, a6, a7) => a1);
            Assert.Throws<InvalidOperationException>(() => parent.Stage("reentrant", parent.Input, parent.Input, parent.Input, parent.Input, parent.Input, parent.Input, parent.Input, (a1, a2, a3, a4, a5, a6, a7) => a1));
            return output;
        });
        using CompiledCpuPipeline<int, int> program = parent.Build(result);
        Assert.Equal(4, program.StageCount);
        Assert.Throws<InvalidOperationException>(() => parent.Stage("closed", parent.Input, parent.Input, parent.Input, parent.Input, parent.Input, parent.Input, parent.Input, (a1, a2, a3, a4, a5, a6, a7) => a1));
        other.Dispose();
        using var fixture = new CpuFixture(module);
        Assert.Equal(7, fixture.Wait(program.ExecuteAsync(7)));
    }

    /// <summary>Validates Child 7-argument async declarations and rollback.</summary>
    [Fact]
    public void ChildAsync7Validation()
    {
        var module = new CpuPipelineModule("cpu");
        using CpuPipelineBuilder<int> parent = module.CreateBuilder<int>("parent");
        using CpuPipelineBuilder<int> other = module.CreateBuilder<int>("other");
        CpuValue<bool> decision = other.Stage("decision", other.Input, static _ => true);
        CpuCondition foreignCondition = other.Branch("branch", decision).True;
        CpuValue<int> result = parent.SubPipeline("child", parent.Input, child =>
        {
            Assert.Throws<ArgumentException>(() => child.StageAsync("result", child.Input, child.Input, child.Input, child.Input, child.Input, child.Input, default(CpuValue<int>), (a1, a2, a3, a4, a5, a6, a7, token) => ValueTask.FromResult(a1)));
            Assert.Throws<ArgumentException>(() => child.StageAsync("result", child.Input, child.Input, child.Input, child.Input, child.Input, child.Input, parent.Input, (a1, a2, a3, a4, a5, a6, a7, token) => ValueTask.FromResult(a1)));
            Assert.Throws<ArgumentException>(() => child.StageAsync("result", child.Input, child.Input, child.Input, child.Input, child.Input, child.Input, child.Input, (a1, a2, a3, a4, a5, a6, a7, token) => ValueTask.FromResult(a1), foreignCondition));
            Assert.Throws<ArgumentNullException>(() => child.StageAsync("result", child.Input, child.Input, child.Input, child.Input, child.Input, child.Input, child.Input, (Func<int, int, int, int, int, int, int, CancellationToken, ValueTask<int>>)null!));
            CpuValue<int> output = child.StageAsync("result", child.Input, child.Input, child.Input, child.Input, child.Input, child.Input, child.Input, (a1, a2, a3, a4, a5, a6, a7, token) => ValueTask.FromResult(a1));
            Assert.Throws<InvalidOperationException>(() => parent.Stage("reentrant", parent.Input, parent.Input, parent.Input, parent.Input, parent.Input, parent.Input, parent.Input, (a1, a2, a3, a4, a5, a6, a7) => a1));
            return output;
        });
        using CompiledCpuPipeline<int, int> program = parent.Build(result);
        Assert.Equal(4, program.StageCount);
        Assert.Throws<InvalidOperationException>(() => parent.StageAsync("closed", parent.Input, parent.Input, parent.Input, parent.Input, parent.Input, parent.Input, parent.Input, (a1, a2, a3, a4, a5, a6, a7, token) => ValueTask.FromResult(a1)));
        other.Dispose();
        using var fixture = new CpuFixture(module);
        Assert.Equal(7, fixture.Wait(program.ExecuteAsync(7)));
    }

    /// <summary>Validates Child 8-argument sync declarations and rollback.</summary>
    [Fact]
    public void ChildSync8Validation()
    {
        var module = new CpuPipelineModule("cpu");
        using CpuPipelineBuilder<int> parent = module.CreateBuilder<int>("parent");
        using CpuPipelineBuilder<int> other = module.CreateBuilder<int>("other");
        CpuValue<bool> decision = other.Stage("decision", other.Input, static _ => true);
        CpuCondition foreignCondition = other.Branch("branch", decision).True;
        CpuValue<int> result = parent.SubPipeline("child", parent.Input, child =>
        {
            Assert.Throws<ArgumentException>(() => child.Stage("result", child.Input, child.Input, child.Input, child.Input, child.Input, child.Input, child.Input, default(CpuValue<int>), (a1, a2, a3, a4, a5, a6, a7, a8) => a1));
            Assert.Throws<ArgumentException>(() => child.Stage("result", child.Input, child.Input, child.Input, child.Input, child.Input, child.Input, child.Input, parent.Input, (a1, a2, a3, a4, a5, a6, a7, a8) => a1));
            Assert.Throws<ArgumentException>(() => child.Stage("result", child.Input, child.Input, child.Input, child.Input, child.Input, child.Input, child.Input, child.Input, (a1, a2, a3, a4, a5, a6, a7, a8) => a1, foreignCondition));
            Assert.Throws<ArgumentNullException>(() => child.Stage("result", child.Input, child.Input, child.Input, child.Input, child.Input, child.Input, child.Input, child.Input, (Func<int, int, int, int, int, int, int, int, int>)null!));
            CpuValue<int> output = child.Stage("result", child.Input, child.Input, child.Input, child.Input, child.Input, child.Input, child.Input, child.Input, (a1, a2, a3, a4, a5, a6, a7, a8) => a1);
            Assert.Throws<InvalidOperationException>(() => parent.Stage("reentrant", parent.Input, parent.Input, parent.Input, parent.Input, parent.Input, parent.Input, parent.Input, parent.Input, (a1, a2, a3, a4, a5, a6, a7, a8) => a1));
            return output;
        });
        using CompiledCpuPipeline<int, int> program = parent.Build(result);
        Assert.Equal(4, program.StageCount);
        Assert.Throws<InvalidOperationException>(() => parent.Stage("closed", parent.Input, parent.Input, parent.Input, parent.Input, parent.Input, parent.Input, parent.Input, parent.Input, (a1, a2, a3, a4, a5, a6, a7, a8) => a1));
        other.Dispose();
        using var fixture = new CpuFixture(module);
        Assert.Equal(7, fixture.Wait(program.ExecuteAsync(7)));
    }

    /// <summary>Validates Child 8-argument async declarations and rollback.</summary>
    [Fact]
    public void ChildAsync8Validation()
    {
        var module = new CpuPipelineModule("cpu");
        using CpuPipelineBuilder<int> parent = module.CreateBuilder<int>("parent");
        using CpuPipelineBuilder<int> other = module.CreateBuilder<int>("other");
        CpuValue<bool> decision = other.Stage("decision", other.Input, static _ => true);
        CpuCondition foreignCondition = other.Branch("branch", decision).True;
        CpuValue<int> result = parent.SubPipeline("child", parent.Input, child =>
        {
            Assert.Throws<ArgumentException>(() => child.StageAsync("result", child.Input, child.Input, child.Input, child.Input, child.Input, child.Input, child.Input, default(CpuValue<int>), (a1, a2, a3, a4, a5, a6, a7, a8, token) => ValueTask.FromResult(a1)));
            Assert.Throws<ArgumentException>(() => child.StageAsync("result", child.Input, child.Input, child.Input, child.Input, child.Input, child.Input, child.Input, parent.Input, (a1, a2, a3, a4, a5, a6, a7, a8, token) => ValueTask.FromResult(a1)));
            Assert.Throws<ArgumentException>(() => child.StageAsync("result", child.Input, child.Input, child.Input, child.Input, child.Input, child.Input, child.Input, child.Input, (a1, a2, a3, a4, a5, a6, a7, a8, token) => ValueTask.FromResult(a1), foreignCondition));
            Assert.Throws<ArgumentNullException>(() => child.StageAsync("result", child.Input, child.Input, child.Input, child.Input, child.Input, child.Input, child.Input, child.Input, (Func<int, int, int, int, int, int, int, int, CancellationToken, ValueTask<int>>)null!));
            CpuValue<int> output = child.StageAsync("result", child.Input, child.Input, child.Input, child.Input, child.Input, child.Input, child.Input, child.Input, (a1, a2, a3, a4, a5, a6, a7, a8, token) => ValueTask.FromResult(a1));
            Assert.Throws<InvalidOperationException>(() => parent.Stage("reentrant", parent.Input, parent.Input, parent.Input, parent.Input, parent.Input, parent.Input, parent.Input, parent.Input, (a1, a2, a3, a4, a5, a6, a7, a8) => a1));
            return output;
        });
        using CompiledCpuPipeline<int, int> program = parent.Build(result);
        Assert.Equal(4, program.StageCount);
        Assert.Throws<InvalidOperationException>(() => parent.StageAsync("closed", parent.Input, parent.Input, parent.Input, parent.Input, parent.Input, parent.Input, parent.Input, parent.Input, (a1, a2, a3, a4, a5, a6, a7, a8, token) => ValueTask.FromResult(a1)));
        other.Dispose();
        using var fixture = new CpuFixture(module);
        Assert.Equal(7, fixture.Wait(program.ExecuteAsync(7)));
    }

    /// <summary>Validates Child 9-argument sync declarations and rollback.</summary>
    [Fact]
    public void ChildSync9Validation()
    {
        var module = new CpuPipelineModule("cpu");
        using CpuPipelineBuilder<int> parent = module.CreateBuilder<int>("parent");
        using CpuPipelineBuilder<int> other = module.CreateBuilder<int>("other");
        CpuValue<bool> decision = other.Stage("decision", other.Input, static _ => true);
        CpuCondition foreignCondition = other.Branch("branch", decision).True;
        CpuValue<int> result = parent.SubPipeline("child", parent.Input, child =>
        {
            Assert.Throws<ArgumentException>(() => child.Stage("result", child.Input, child.Input, child.Input, child.Input, child.Input, child.Input, child.Input, child.Input, default(CpuValue<int>), (a1, a2, a3, a4, a5, a6, a7, a8, a9) => a1));
            Assert.Throws<ArgumentException>(() => child.Stage("result", child.Input, child.Input, child.Input, child.Input, child.Input, child.Input, child.Input, child.Input, parent.Input, (a1, a2, a3, a4, a5, a6, a7, a8, a9) => a1));
            Assert.Throws<ArgumentException>(() => child.Stage("result", child.Input, child.Input, child.Input, child.Input, child.Input, child.Input, child.Input, child.Input, child.Input, (a1, a2, a3, a4, a5, a6, a7, a8, a9) => a1, foreignCondition));
            Assert.Throws<ArgumentNullException>(() => child.Stage("result", child.Input, child.Input, child.Input, child.Input, child.Input, child.Input, child.Input, child.Input, child.Input, (Func<int, int, int, int, int, int, int, int, int, int>)null!));
            CpuValue<int> output = child.Stage("result", child.Input, child.Input, child.Input, child.Input, child.Input, child.Input, child.Input, child.Input, child.Input, (a1, a2, a3, a4, a5, a6, a7, a8, a9) => a1);
            Assert.Throws<InvalidOperationException>(() => parent.Stage("reentrant", parent.Input, parent.Input, parent.Input, parent.Input, parent.Input, parent.Input, parent.Input, parent.Input, parent.Input, (a1, a2, a3, a4, a5, a6, a7, a8, a9) => a1));
            return output;
        });
        using CompiledCpuPipeline<int, int> program = parent.Build(result);
        Assert.Equal(4, program.StageCount);
        Assert.Throws<InvalidOperationException>(() => parent.Stage("closed", parent.Input, parent.Input, parent.Input, parent.Input, parent.Input, parent.Input, parent.Input, parent.Input, parent.Input, (a1, a2, a3, a4, a5, a6, a7, a8, a9) => a1));
        other.Dispose();
        using var fixture = new CpuFixture(module);
        Assert.Equal(7, fixture.Wait(program.ExecuteAsync(7)));
    }

    /// <summary>Validates Child 9-argument async declarations and rollback.</summary>
    [Fact]
    public void ChildAsync9Validation()
    {
        var module = new CpuPipelineModule("cpu");
        using CpuPipelineBuilder<int> parent = module.CreateBuilder<int>("parent");
        using CpuPipelineBuilder<int> other = module.CreateBuilder<int>("other");
        CpuValue<bool> decision = other.Stage("decision", other.Input, static _ => true);
        CpuCondition foreignCondition = other.Branch("branch", decision).True;
        CpuValue<int> result = parent.SubPipeline("child", parent.Input, child =>
        {
            Assert.Throws<ArgumentException>(() => child.StageAsync("result", child.Input, child.Input, child.Input, child.Input, child.Input, child.Input, child.Input, child.Input, default(CpuValue<int>), (a1, a2, a3, a4, a5, a6, a7, a8, a9, token) => ValueTask.FromResult(a1)));
            Assert.Throws<ArgumentException>(() => child.StageAsync("result", child.Input, child.Input, child.Input, child.Input, child.Input, child.Input, child.Input, child.Input, parent.Input, (a1, a2, a3, a4, a5, a6, a7, a8, a9, token) => ValueTask.FromResult(a1)));
            Assert.Throws<ArgumentException>(() => child.StageAsync("result", child.Input, child.Input, child.Input, child.Input, child.Input, child.Input, child.Input, child.Input, child.Input, (a1, a2, a3, a4, a5, a6, a7, a8, a9, token) => ValueTask.FromResult(a1), foreignCondition));
            Assert.Throws<ArgumentNullException>(() => child.StageAsync("result", child.Input, child.Input, child.Input, child.Input, child.Input, child.Input, child.Input, child.Input, child.Input, (Func<int, int, int, int, int, int, int, int, int, CancellationToken, ValueTask<int>>)null!));
            CpuValue<int> output = child.StageAsync("result", child.Input, child.Input, child.Input, child.Input, child.Input, child.Input, child.Input, child.Input, child.Input, (a1, a2, a3, a4, a5, a6, a7, a8, a9, token) => ValueTask.FromResult(a1));
            Assert.Throws<InvalidOperationException>(() => parent.Stage("reentrant", parent.Input, parent.Input, parent.Input, parent.Input, parent.Input, parent.Input, parent.Input, parent.Input, parent.Input, (a1, a2, a3, a4, a5, a6, a7, a8, a9) => a1));
            return output;
        });
        using CompiledCpuPipeline<int, int> program = parent.Build(result);
        Assert.Equal(4, program.StageCount);
        Assert.Throws<InvalidOperationException>(() => parent.StageAsync("closed", parent.Input, parent.Input, parent.Input, parent.Input, parent.Input, parent.Input, parent.Input, parent.Input, parent.Input, (a1, a2, a3, a4, a5, a6, a7, a8, a9, token) => ValueTask.FromResult(a1)));
        other.Dispose();
        using var fixture = new CpuFixture(module);
        Assert.Equal(7, fixture.Wait(program.ExecuteAsync(7)));
    }

    /// <summary>Validates Child 10-argument sync declarations and rollback.</summary>
    [Fact]
    public void ChildSync10Validation()
    {
        var module = new CpuPipelineModule("cpu");
        using CpuPipelineBuilder<int> parent = module.CreateBuilder<int>("parent");
        using CpuPipelineBuilder<int> other = module.CreateBuilder<int>("other");
        CpuValue<bool> decision = other.Stage("decision", other.Input, static _ => true);
        CpuCondition foreignCondition = other.Branch("branch", decision).True;
        CpuValue<int> result = parent.SubPipeline("child", parent.Input, child =>
        {
            Assert.Throws<ArgumentException>(() => child.Stage("result", child.Input, child.Input, child.Input, child.Input, child.Input, child.Input, child.Input, child.Input, child.Input, default(CpuValue<int>), (a1, a2, a3, a4, a5, a6, a7, a8, a9, a10) => a1));
            Assert.Throws<ArgumentException>(() => child.Stage("result", child.Input, child.Input, child.Input, child.Input, child.Input, child.Input, child.Input, child.Input, child.Input, parent.Input, (a1, a2, a3, a4, a5, a6, a7, a8, a9, a10) => a1));
            Assert.Throws<ArgumentException>(() => child.Stage("result", child.Input, child.Input, child.Input, child.Input, child.Input, child.Input, child.Input, child.Input, child.Input, child.Input, (a1, a2, a3, a4, a5, a6, a7, a8, a9, a10) => a1, foreignCondition));
            Assert.Throws<ArgumentNullException>(() => child.Stage("result", child.Input, child.Input, child.Input, child.Input, child.Input, child.Input, child.Input, child.Input, child.Input, child.Input, (Func<int, int, int, int, int, int, int, int, int, int, int>)null!));
            CpuValue<int> output = child.Stage("result", child.Input, child.Input, child.Input, child.Input, child.Input, child.Input, child.Input, child.Input, child.Input, child.Input, (a1, a2, a3, a4, a5, a6, a7, a8, a9, a10) => a1);
            Assert.Throws<InvalidOperationException>(() => parent.Stage("reentrant", parent.Input, parent.Input, parent.Input, parent.Input, parent.Input, parent.Input, parent.Input, parent.Input, parent.Input, parent.Input, (a1, a2, a3, a4, a5, a6, a7, a8, a9, a10) => a1));
            return output;
        });
        using CompiledCpuPipeline<int, int> program = parent.Build(result);
        Assert.Equal(4, program.StageCount);
        Assert.Throws<InvalidOperationException>(() => parent.Stage("closed", parent.Input, parent.Input, parent.Input, parent.Input, parent.Input, parent.Input, parent.Input, parent.Input, parent.Input, parent.Input, (a1, a2, a3, a4, a5, a6, a7, a8, a9, a10) => a1));
        other.Dispose();
        using var fixture = new CpuFixture(module);
        Assert.Equal(7, fixture.Wait(program.ExecuteAsync(7)));
    }

    /// <summary>Validates Child 10-argument async declarations and rollback.</summary>
    [Fact]
    public void ChildAsync10Validation()
    {
        var module = new CpuPipelineModule("cpu");
        using CpuPipelineBuilder<int> parent = module.CreateBuilder<int>("parent");
        using CpuPipelineBuilder<int> other = module.CreateBuilder<int>("other");
        CpuValue<bool> decision = other.Stage("decision", other.Input, static _ => true);
        CpuCondition foreignCondition = other.Branch("branch", decision).True;
        CpuValue<int> result = parent.SubPipeline("child", parent.Input, child =>
        {
            Assert.Throws<ArgumentException>(() => child.StageAsync("result", child.Input, child.Input, child.Input, child.Input, child.Input, child.Input, child.Input, child.Input, child.Input, default(CpuValue<int>), (a1, a2, a3, a4, a5, a6, a7, a8, a9, a10, token) => ValueTask.FromResult(a1)));
            Assert.Throws<ArgumentException>(() => child.StageAsync("result", child.Input, child.Input, child.Input, child.Input, child.Input, child.Input, child.Input, child.Input, child.Input, parent.Input, (a1, a2, a3, a4, a5, a6, a7, a8, a9, a10, token) => ValueTask.FromResult(a1)));
            Assert.Throws<ArgumentException>(() => child.StageAsync("result", child.Input, child.Input, child.Input, child.Input, child.Input, child.Input, child.Input, child.Input, child.Input, child.Input, (a1, a2, a3, a4, a5, a6, a7, a8, a9, a10, token) => ValueTask.FromResult(a1), foreignCondition));
            Assert.Throws<ArgumentNullException>(() => child.StageAsync("result", child.Input, child.Input, child.Input, child.Input, child.Input, child.Input, child.Input, child.Input, child.Input, child.Input, (Func<int, int, int, int, int, int, int, int, int, int, CancellationToken, ValueTask<int>>)null!));
            CpuValue<int> output = child.StageAsync("result", child.Input, child.Input, child.Input, child.Input, child.Input, child.Input, child.Input, child.Input, child.Input, child.Input, (a1, a2, a3, a4, a5, a6, a7, a8, a9, a10, token) => ValueTask.FromResult(a1));
            Assert.Throws<InvalidOperationException>(() => parent.Stage("reentrant", parent.Input, parent.Input, parent.Input, parent.Input, parent.Input, parent.Input, parent.Input, parent.Input, parent.Input, parent.Input, (a1, a2, a3, a4, a5, a6, a7, a8, a9, a10) => a1));
            return output;
        });
        using CompiledCpuPipeline<int, int> program = parent.Build(result);
        Assert.Equal(4, program.StageCount);
        Assert.Throws<InvalidOperationException>(() => parent.StageAsync("closed", parent.Input, parent.Input, parent.Input, parent.Input, parent.Input, parent.Input, parent.Input, parent.Input, parent.Input, parent.Input, (a1, a2, a3, a4, a5, a6, a7, a8, a9, a10, token) => ValueTask.FromResult(a1)));
        other.Dispose();
        using var fixture = new CpuFixture(module);
        Assert.Equal(7, fixture.Wait(program.ExecuteAsync(7)));
    }
}
