using Lumyte.Execution;
using Xunit;

namespace Lumyte.Pipelines.Execution.Tests;

/// <summary>Every Template overload is statically compiled and executed with heterogeneous arguments on both one-worker backends.</summary>
public sealed class ArityTemplateTests
{
    /// <summary>Executes the 3-argument sync overload without packing or runtime dispatch.</summary>
    /// <param name="mode">One-worker backend.</param>
    [Theory]
    [InlineData(CpuExecutionMode.Cooperative)]
    [InlineData(CpuExecutionMode.ThreadPool)]
    public void Sync3(CpuExecutionMode mode)
    {
        var module = new CpuPipelineModule("cpu");
        using var builder = new CpuPipelineTemplateBuilder<int>("template");
        CpuTemplateValue<int> v1 = builder.Input;
        CpuTemplateValue<string> v2 = builder.Stage("p2", builder.Input, static value => "two");
        CpuTemplateValue<long> v3 = builder.Stage("p3", builder.Input, static value => 3L);
        CpuTemplateValue<int> selected = builder.Stage("join", v1, v2, v3, static (a1, a2, a3) =>
        {
            Assert.Equal("two", a2);
            Assert.Equal(3L, a3);
            return a1 + 3;
        });
        using CpuPipelineTemplate<int, int> template = builder.Build(selected);
        Assert.Equal(4, template.StageCount);
        using CpuTemplateBinding<int, int> binding = module.RegisterTemplate("binding", template, new CpuTemplateOptions { MaxInstances = 2 });
        using var fixture = new CpuFixture(module, mode);
        using CompiledCpuPipeline<int, int> first = binding.CreateInstance();
        using CompiledCpuPipeline<int, int> second = binding.CreateInstance();
        Assert.Equal(10, fixture.Wait(first.ExecuteAsync(7)));
        Assert.Equal(12, fixture.Wait(second.ExecuteAsync(9)));
    }

    /// <summary>Executes the 3-argument async overload without packing or runtime dispatch.</summary>
    /// <param name="mode">One-worker backend.</param>
    [Theory]
    [InlineData(CpuExecutionMode.Cooperative)]
    [InlineData(CpuExecutionMode.ThreadPool)]
    public void Async3(CpuExecutionMode mode)
    {
        var module = new CpuPipelineModule("cpu");
        using var builder = new CpuPipelineTemplateBuilder<int>("template");
        CpuTemplateValue<int> v1 = builder.Input;
        CpuTemplateValue<string> v2 = builder.Stage("p2", builder.Input, static value => "two");
        CpuTemplateValue<long> v3 = builder.Stage("p3", builder.Input, static value => 3L);
        CpuTemplateValue<int> selected = builder.StageAsync("join", v1, v2, v3, static (a1, a2, a3, token) =>
        {
            Assert.Equal("two", a2);
            Assert.Equal(3L, a3);
            return ValueTask.FromResult(a1 + 3);
        });
        using CpuPipelineTemplate<int, int> template = builder.Build(selected);
        Assert.Equal(4, template.StageCount);
        using CpuTemplateBinding<int, int> binding = module.RegisterTemplate("binding", template, new CpuTemplateOptions { MaxInstances = 2 });
        using var fixture = new CpuFixture(module, mode);
        using CompiledCpuPipeline<int, int> first = binding.CreateInstance();
        using CompiledCpuPipeline<int, int> second = binding.CreateInstance();
        Assert.Equal(10, fixture.Wait(first.ExecuteAsync(7)));
        Assert.Equal(12, fixture.Wait(second.ExecuteAsync(9)));
    }

    /// <summary>Executes the 4-argument sync overload without packing or runtime dispatch.</summary>
    /// <param name="mode">One-worker backend.</param>
    [Theory]
    [InlineData(CpuExecutionMode.Cooperative)]
    [InlineData(CpuExecutionMode.ThreadPool)]
    public void Sync4(CpuExecutionMode mode)
    {
        var module = new CpuPipelineModule("cpu");
        using var builder = new CpuPipelineTemplateBuilder<int>("template");
        CpuTemplateValue<int> v1 = builder.Input;
        CpuTemplateValue<string> v2 = builder.Stage("p2", builder.Input, static value => "two");
        CpuTemplateValue<long> v3 = builder.Stage("p3", builder.Input, static value => 3L);
        CpuTemplateValue<decimal> v4 = builder.Stage("p4", builder.Input, static value => 4m);
        CpuTemplateValue<int> selected = builder.Stage("join", v1, v2, v3, v4, static (a1, a2, a3, a4) =>
        {
            Assert.Equal("two", a2);
            Assert.Equal(3L, a3);
            Assert.Equal(4m, a4);
            return a1 + 4;
        });
        using CpuPipelineTemplate<int, int> template = builder.Build(selected);
        Assert.Equal(5, template.StageCount);
        using CpuTemplateBinding<int, int> binding = module.RegisterTemplate("binding", template, new CpuTemplateOptions { MaxInstances = 2 });
        using var fixture = new CpuFixture(module, mode);
        using CompiledCpuPipeline<int, int> first = binding.CreateInstance();
        using CompiledCpuPipeline<int, int> second = binding.CreateInstance();
        Assert.Equal(11, fixture.Wait(first.ExecuteAsync(7)));
        Assert.Equal(13, fixture.Wait(second.ExecuteAsync(9)));
    }

    /// <summary>Executes the 4-argument async overload without packing or runtime dispatch.</summary>
    /// <param name="mode">One-worker backend.</param>
    [Theory]
    [InlineData(CpuExecutionMode.Cooperative)]
    [InlineData(CpuExecutionMode.ThreadPool)]
    public void Async4(CpuExecutionMode mode)
    {
        var module = new CpuPipelineModule("cpu");
        using var builder = new CpuPipelineTemplateBuilder<int>("template");
        CpuTemplateValue<int> v1 = builder.Input;
        CpuTemplateValue<string> v2 = builder.Stage("p2", builder.Input, static value => "two");
        CpuTemplateValue<long> v3 = builder.Stage("p3", builder.Input, static value => 3L);
        CpuTemplateValue<decimal> v4 = builder.Stage("p4", builder.Input, static value => 4m);
        CpuTemplateValue<int> selected = builder.StageAsync("join", v1, v2, v3, v4, static (a1, a2, a3, a4, token) =>
        {
            Assert.Equal("two", a2);
            Assert.Equal(3L, a3);
            Assert.Equal(4m, a4);
            return ValueTask.FromResult(a1 + 4);
        });
        using CpuPipelineTemplate<int, int> template = builder.Build(selected);
        Assert.Equal(5, template.StageCount);
        using CpuTemplateBinding<int, int> binding = module.RegisterTemplate("binding", template, new CpuTemplateOptions { MaxInstances = 2 });
        using var fixture = new CpuFixture(module, mode);
        using CompiledCpuPipeline<int, int> first = binding.CreateInstance();
        using CompiledCpuPipeline<int, int> second = binding.CreateInstance();
        Assert.Equal(11, fixture.Wait(first.ExecuteAsync(7)));
        Assert.Equal(13, fixture.Wait(second.ExecuteAsync(9)));
    }

    /// <summary>Executes the 5-argument sync overload without packing or runtime dispatch.</summary>
    /// <param name="mode">One-worker backend.</param>
    [Theory]
    [InlineData(CpuExecutionMode.Cooperative)]
    [InlineData(CpuExecutionMode.ThreadPool)]
    public void Sync5(CpuExecutionMode mode)
    {
        var module = new CpuPipelineModule("cpu");
        using var builder = new CpuPipelineTemplateBuilder<int>("template");
        CpuTemplateValue<int> v1 = builder.Input;
        CpuTemplateValue<string> v2 = builder.Stage("p2", builder.Input, static value => "two");
        CpuTemplateValue<long> v3 = builder.Stage("p3", builder.Input, static value => 3L);
        CpuTemplateValue<decimal> v4 = builder.Stage("p4", builder.Input, static value => 4m);
        CpuTemplateValue<double> v5 = builder.Stage("p5", builder.Input, static value => 5.0);
        CpuTemplateValue<int> selected = builder.Stage("join", v1, v2, v3, v4, v5, static (a1, a2, a3, a4, a5) =>
        {
            Assert.Equal("two", a2);
            Assert.Equal(3L, a3);
            Assert.Equal(4m, a4);
            Assert.Equal(5.0, a5);
            return a1 + 5;
        });
        using CpuPipelineTemplate<int, int> template = builder.Build(selected);
        Assert.Equal(6, template.StageCount);
        using CpuTemplateBinding<int, int> binding = module.RegisterTemplate("binding", template, new CpuTemplateOptions { MaxInstances = 2 });
        using var fixture = new CpuFixture(module, mode);
        using CompiledCpuPipeline<int, int> first = binding.CreateInstance();
        using CompiledCpuPipeline<int, int> second = binding.CreateInstance();
        Assert.Equal(12, fixture.Wait(first.ExecuteAsync(7)));
        Assert.Equal(14, fixture.Wait(second.ExecuteAsync(9)));
    }

    /// <summary>Executes the 5-argument async overload without packing or runtime dispatch.</summary>
    /// <param name="mode">One-worker backend.</param>
    [Theory]
    [InlineData(CpuExecutionMode.Cooperative)]
    [InlineData(CpuExecutionMode.ThreadPool)]
    public void Async5(CpuExecutionMode mode)
    {
        var module = new CpuPipelineModule("cpu");
        using var builder = new CpuPipelineTemplateBuilder<int>("template");
        CpuTemplateValue<int> v1 = builder.Input;
        CpuTemplateValue<string> v2 = builder.Stage("p2", builder.Input, static value => "two");
        CpuTemplateValue<long> v3 = builder.Stage("p3", builder.Input, static value => 3L);
        CpuTemplateValue<decimal> v4 = builder.Stage("p4", builder.Input, static value => 4m);
        CpuTemplateValue<double> v5 = builder.Stage("p5", builder.Input, static value => 5.0);
        CpuTemplateValue<int> selected = builder.StageAsync("join", v1, v2, v3, v4, v5, static (a1, a2, a3, a4, a5, token) =>
        {
            Assert.Equal("two", a2);
            Assert.Equal(3L, a3);
            Assert.Equal(4m, a4);
            Assert.Equal(5.0, a5);
            return ValueTask.FromResult(a1 + 5);
        });
        using CpuPipelineTemplate<int, int> template = builder.Build(selected);
        Assert.Equal(6, template.StageCount);
        using CpuTemplateBinding<int, int> binding = module.RegisterTemplate("binding", template, new CpuTemplateOptions { MaxInstances = 2 });
        using var fixture = new CpuFixture(module, mode);
        using CompiledCpuPipeline<int, int> first = binding.CreateInstance();
        using CompiledCpuPipeline<int, int> second = binding.CreateInstance();
        Assert.Equal(12, fixture.Wait(first.ExecuteAsync(7)));
        Assert.Equal(14, fixture.Wait(second.ExecuteAsync(9)));
    }

    /// <summary>Executes the 6-argument sync overload without packing or runtime dispatch.</summary>
    /// <param name="mode">One-worker backend.</param>
    [Theory]
    [InlineData(CpuExecutionMode.Cooperative)]
    [InlineData(CpuExecutionMode.ThreadPool)]
    public void Sync6(CpuExecutionMode mode)
    {
        var module = new CpuPipelineModule("cpu");
        using var builder = new CpuPipelineTemplateBuilder<int>("template");
        CpuTemplateValue<int> v1 = builder.Input;
        CpuTemplateValue<string> v2 = builder.Stage("p2", builder.Input, static value => "two");
        CpuTemplateValue<long> v3 = builder.Stage("p3", builder.Input, static value => 3L);
        CpuTemplateValue<decimal> v4 = builder.Stage("p4", builder.Input, static value => 4m);
        CpuTemplateValue<double> v5 = builder.Stage("p5", builder.Input, static value => 5.0);
        CpuTemplateValue<bool> v6 = builder.Stage("p6", builder.Input, static value => true);
        CpuTemplateValue<int> selected = builder.Stage("join", v1, v2, v3, v4, v5, v6, static (a1, a2, a3, a4, a5, a6) =>
        {
            Assert.Equal("two", a2);
            Assert.Equal(3L, a3);
            Assert.Equal(4m, a4);
            Assert.Equal(5.0, a5);
            Assert.True(a6);
            return a1 + 6;
        });
        using CpuPipelineTemplate<int, int> template = builder.Build(selected);
        Assert.Equal(7, template.StageCount);
        using CpuTemplateBinding<int, int> binding = module.RegisterTemplate("binding", template, new CpuTemplateOptions { MaxInstances = 2 });
        using var fixture = new CpuFixture(module, mode);
        using CompiledCpuPipeline<int, int> first = binding.CreateInstance();
        using CompiledCpuPipeline<int, int> second = binding.CreateInstance();
        Assert.Equal(13, fixture.Wait(first.ExecuteAsync(7)));
        Assert.Equal(15, fixture.Wait(second.ExecuteAsync(9)));
    }

    /// <summary>Executes the 6-argument async overload without packing or runtime dispatch.</summary>
    /// <param name="mode">One-worker backend.</param>
    [Theory]
    [InlineData(CpuExecutionMode.Cooperative)]
    [InlineData(CpuExecutionMode.ThreadPool)]
    public void Async6(CpuExecutionMode mode)
    {
        var module = new CpuPipelineModule("cpu");
        using var builder = new CpuPipelineTemplateBuilder<int>("template");
        CpuTemplateValue<int> v1 = builder.Input;
        CpuTemplateValue<string> v2 = builder.Stage("p2", builder.Input, static value => "two");
        CpuTemplateValue<long> v3 = builder.Stage("p3", builder.Input, static value => 3L);
        CpuTemplateValue<decimal> v4 = builder.Stage("p4", builder.Input, static value => 4m);
        CpuTemplateValue<double> v5 = builder.Stage("p5", builder.Input, static value => 5.0);
        CpuTemplateValue<bool> v6 = builder.Stage("p6", builder.Input, static value => true);
        CpuTemplateValue<int> selected = builder.StageAsync("join", v1, v2, v3, v4, v5, v6, static (a1, a2, a3, a4, a5, a6, token) =>
        {
            Assert.Equal("two", a2);
            Assert.Equal(3L, a3);
            Assert.Equal(4m, a4);
            Assert.Equal(5.0, a5);
            Assert.True(a6);
            return ValueTask.FromResult(a1 + 6);
        });
        using CpuPipelineTemplate<int, int> template = builder.Build(selected);
        Assert.Equal(7, template.StageCount);
        using CpuTemplateBinding<int, int> binding = module.RegisterTemplate("binding", template, new CpuTemplateOptions { MaxInstances = 2 });
        using var fixture = new CpuFixture(module, mode);
        using CompiledCpuPipeline<int, int> first = binding.CreateInstance();
        using CompiledCpuPipeline<int, int> second = binding.CreateInstance();
        Assert.Equal(13, fixture.Wait(first.ExecuteAsync(7)));
        Assert.Equal(15, fixture.Wait(second.ExecuteAsync(9)));
    }

    /// <summary>Executes the 7-argument sync overload without packing or runtime dispatch.</summary>
    /// <param name="mode">One-worker backend.</param>
    [Theory]
    [InlineData(CpuExecutionMode.Cooperative)]
    [InlineData(CpuExecutionMode.ThreadPool)]
    public void Sync7(CpuExecutionMode mode)
    {
        var module = new CpuPipelineModule("cpu");
        using var builder = new CpuPipelineTemplateBuilder<int>("template");
        CpuTemplateValue<int> v1 = builder.Input;
        CpuTemplateValue<string> v2 = builder.Stage("p2", builder.Input, static value => "two");
        CpuTemplateValue<long> v3 = builder.Stage("p3", builder.Input, static value => 3L);
        CpuTemplateValue<decimal> v4 = builder.Stage("p4", builder.Input, static value => 4m);
        CpuTemplateValue<double> v5 = builder.Stage("p5", builder.Input, static value => 5.0);
        CpuTemplateValue<bool> v6 = builder.Stage("p6", builder.Input, static value => true);
        CpuTemplateValue<char> v7 = builder.Stage("p7", builder.Input, static value => 'g');
        CpuTemplateValue<int> selected = builder.Stage("join", v1, v2, v3, v4, v5, v6, v7, static (a1, a2, a3, a4, a5, a6, a7) =>
        {
            Assert.Equal("two", a2);
            Assert.Equal(3L, a3);
            Assert.Equal(4m, a4);
            Assert.Equal(5.0, a5);
            Assert.True(a6);
            Assert.Equal('g', a7);
            return a1 + 7;
        });
        using CpuPipelineTemplate<int, int> template = builder.Build(selected);
        Assert.Equal(8, template.StageCount);
        using CpuTemplateBinding<int, int> binding = module.RegisterTemplate("binding", template, new CpuTemplateOptions { MaxInstances = 2 });
        using var fixture = new CpuFixture(module, mode);
        using CompiledCpuPipeline<int, int> first = binding.CreateInstance();
        using CompiledCpuPipeline<int, int> second = binding.CreateInstance();
        Assert.Equal(14, fixture.Wait(first.ExecuteAsync(7)));
        Assert.Equal(16, fixture.Wait(second.ExecuteAsync(9)));
    }

    /// <summary>Executes the 7-argument async overload without packing or runtime dispatch.</summary>
    /// <param name="mode">One-worker backend.</param>
    [Theory]
    [InlineData(CpuExecutionMode.Cooperative)]
    [InlineData(CpuExecutionMode.ThreadPool)]
    public void Async7(CpuExecutionMode mode)
    {
        var module = new CpuPipelineModule("cpu");
        using var builder = new CpuPipelineTemplateBuilder<int>("template");
        CpuTemplateValue<int> v1 = builder.Input;
        CpuTemplateValue<string> v2 = builder.Stage("p2", builder.Input, static value => "two");
        CpuTemplateValue<long> v3 = builder.Stage("p3", builder.Input, static value => 3L);
        CpuTemplateValue<decimal> v4 = builder.Stage("p4", builder.Input, static value => 4m);
        CpuTemplateValue<double> v5 = builder.Stage("p5", builder.Input, static value => 5.0);
        CpuTemplateValue<bool> v6 = builder.Stage("p6", builder.Input, static value => true);
        CpuTemplateValue<char> v7 = builder.Stage("p7", builder.Input, static value => 'g');
        CpuTemplateValue<int> selected = builder.StageAsync("join", v1, v2, v3, v4, v5, v6, v7, static (a1, a2, a3, a4, a5, a6, a7, token) =>
        {
            Assert.Equal("two", a2);
            Assert.Equal(3L, a3);
            Assert.Equal(4m, a4);
            Assert.Equal(5.0, a5);
            Assert.True(a6);
            Assert.Equal('g', a7);
            return ValueTask.FromResult(a1 + 7);
        });
        using CpuPipelineTemplate<int, int> template = builder.Build(selected);
        Assert.Equal(8, template.StageCount);
        using CpuTemplateBinding<int, int> binding = module.RegisterTemplate("binding", template, new CpuTemplateOptions { MaxInstances = 2 });
        using var fixture = new CpuFixture(module, mode);
        using CompiledCpuPipeline<int, int> first = binding.CreateInstance();
        using CompiledCpuPipeline<int, int> second = binding.CreateInstance();
        Assert.Equal(14, fixture.Wait(first.ExecuteAsync(7)));
        Assert.Equal(16, fixture.Wait(second.ExecuteAsync(9)));
    }

    /// <summary>Executes the 8-argument sync overload without packing or runtime dispatch.</summary>
    /// <param name="mode">One-worker backend.</param>
    [Theory]
    [InlineData(CpuExecutionMode.Cooperative)]
    [InlineData(CpuExecutionMode.ThreadPool)]
    public void Sync8(CpuExecutionMode mode)
    {
        var module = new CpuPipelineModule("cpu");
        using var builder = new CpuPipelineTemplateBuilder<int>("template");
        CpuTemplateValue<int> v1 = builder.Input;
        CpuTemplateValue<string> v2 = builder.Stage("p2", builder.Input, static value => "two");
        CpuTemplateValue<long> v3 = builder.Stage("p3", builder.Input, static value => 3L);
        CpuTemplateValue<decimal> v4 = builder.Stage("p4", builder.Input, static value => 4m);
        CpuTemplateValue<double> v5 = builder.Stage("p5", builder.Input, static value => 5.0);
        CpuTemplateValue<bool> v6 = builder.Stage("p6", builder.Input, static value => true);
        CpuTemplateValue<char> v7 = builder.Stage("p7", builder.Input, static value => 'g');
        CpuTemplateValue<Guid> v8 = builder.Stage("p8", builder.Input, static value => Guid.Empty);
        CpuTemplateValue<int> selected = builder.Stage("join", v1, v2, v3, v4, v5, v6, v7, v8, static (a1, a2, a3, a4, a5, a6, a7, a8) =>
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
        using CpuPipelineTemplate<int, int> template = builder.Build(selected);
        Assert.Equal(9, template.StageCount);
        using CpuTemplateBinding<int, int> binding = module.RegisterTemplate("binding", template, new CpuTemplateOptions { MaxInstances = 2 });
        using var fixture = new CpuFixture(module, mode);
        using CompiledCpuPipeline<int, int> first = binding.CreateInstance();
        using CompiledCpuPipeline<int, int> second = binding.CreateInstance();
        Assert.Equal(15, fixture.Wait(first.ExecuteAsync(7)));
        Assert.Equal(17, fixture.Wait(second.ExecuteAsync(9)));
    }

    /// <summary>Executes the 8-argument async overload without packing or runtime dispatch.</summary>
    /// <param name="mode">One-worker backend.</param>
    [Theory]
    [InlineData(CpuExecutionMode.Cooperative)]
    [InlineData(CpuExecutionMode.ThreadPool)]
    public void Async8(CpuExecutionMode mode)
    {
        var module = new CpuPipelineModule("cpu");
        using var builder = new CpuPipelineTemplateBuilder<int>("template");
        CpuTemplateValue<int> v1 = builder.Input;
        CpuTemplateValue<string> v2 = builder.Stage("p2", builder.Input, static value => "two");
        CpuTemplateValue<long> v3 = builder.Stage("p3", builder.Input, static value => 3L);
        CpuTemplateValue<decimal> v4 = builder.Stage("p4", builder.Input, static value => 4m);
        CpuTemplateValue<double> v5 = builder.Stage("p5", builder.Input, static value => 5.0);
        CpuTemplateValue<bool> v6 = builder.Stage("p6", builder.Input, static value => true);
        CpuTemplateValue<char> v7 = builder.Stage("p7", builder.Input, static value => 'g');
        CpuTemplateValue<Guid> v8 = builder.Stage("p8", builder.Input, static value => Guid.Empty);
        CpuTemplateValue<int> selected = builder.StageAsync("join", v1, v2, v3, v4, v5, v6, v7, v8, static (a1, a2, a3, a4, a5, a6, a7, a8, token) =>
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
        using CpuPipelineTemplate<int, int> template = builder.Build(selected);
        Assert.Equal(9, template.StageCount);
        using CpuTemplateBinding<int, int> binding = module.RegisterTemplate("binding", template, new CpuTemplateOptions { MaxInstances = 2 });
        using var fixture = new CpuFixture(module, mode);
        using CompiledCpuPipeline<int, int> first = binding.CreateInstance();
        using CompiledCpuPipeline<int, int> second = binding.CreateInstance();
        Assert.Equal(15, fixture.Wait(first.ExecuteAsync(7)));
        Assert.Equal(17, fixture.Wait(second.ExecuteAsync(9)));
    }

    /// <summary>Executes the 9-argument sync overload without packing or runtime dispatch.</summary>
    /// <param name="mode">One-worker backend.</param>
    [Theory]
    [InlineData(CpuExecutionMode.Cooperative)]
    [InlineData(CpuExecutionMode.ThreadPool)]
    public void Sync9(CpuExecutionMode mode)
    {
        var module = new CpuPipelineModule("cpu");
        using var builder = new CpuPipelineTemplateBuilder<int>("template");
        CpuTemplateValue<int> v1 = builder.Input;
        CpuTemplateValue<string> v2 = builder.Stage("p2", builder.Input, static value => "two");
        CpuTemplateValue<long> v3 = builder.Stage("p3", builder.Input, static value => 3L);
        CpuTemplateValue<decimal> v4 = builder.Stage("p4", builder.Input, static value => 4m);
        CpuTemplateValue<double> v5 = builder.Stage("p5", builder.Input, static value => 5.0);
        CpuTemplateValue<bool> v6 = builder.Stage("p6", builder.Input, static value => true);
        CpuTemplateValue<char> v7 = builder.Stage("p7", builder.Input, static value => 'g');
        CpuTemplateValue<Guid> v8 = builder.Stage("p8", builder.Input, static value => Guid.Empty);
        CpuTemplateValue<DateTime> v9 = builder.Stage("p9", builder.Input, static value => DateTime.UnixEpoch);
        CpuTemplateValue<int> selected = builder.Stage("join", v1, v2, v3, v4, v5, v6, v7, v8, v9, static (a1, a2, a3, a4, a5, a6, a7, a8, a9) =>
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
        using CpuPipelineTemplate<int, int> template = builder.Build(selected);
        Assert.Equal(10, template.StageCount);
        using CpuTemplateBinding<int, int> binding = module.RegisterTemplate("binding", template, new CpuTemplateOptions { MaxInstances = 2 });
        using var fixture = new CpuFixture(module, mode);
        using CompiledCpuPipeline<int, int> first = binding.CreateInstance();
        using CompiledCpuPipeline<int, int> second = binding.CreateInstance();
        Assert.Equal(16, fixture.Wait(first.ExecuteAsync(7)));
        Assert.Equal(18, fixture.Wait(second.ExecuteAsync(9)));
    }

    /// <summary>Executes the 9-argument async overload without packing or runtime dispatch.</summary>
    /// <param name="mode">One-worker backend.</param>
    [Theory]
    [InlineData(CpuExecutionMode.Cooperative)]
    [InlineData(CpuExecutionMode.ThreadPool)]
    public void Async9(CpuExecutionMode mode)
    {
        var module = new CpuPipelineModule("cpu");
        using var builder = new CpuPipelineTemplateBuilder<int>("template");
        CpuTemplateValue<int> v1 = builder.Input;
        CpuTemplateValue<string> v2 = builder.Stage("p2", builder.Input, static value => "two");
        CpuTemplateValue<long> v3 = builder.Stage("p3", builder.Input, static value => 3L);
        CpuTemplateValue<decimal> v4 = builder.Stage("p4", builder.Input, static value => 4m);
        CpuTemplateValue<double> v5 = builder.Stage("p5", builder.Input, static value => 5.0);
        CpuTemplateValue<bool> v6 = builder.Stage("p6", builder.Input, static value => true);
        CpuTemplateValue<char> v7 = builder.Stage("p7", builder.Input, static value => 'g');
        CpuTemplateValue<Guid> v8 = builder.Stage("p8", builder.Input, static value => Guid.Empty);
        CpuTemplateValue<DateTime> v9 = builder.Stage("p9", builder.Input, static value => DateTime.UnixEpoch);
        CpuTemplateValue<int> selected = builder.StageAsync("join", v1, v2, v3, v4, v5, v6, v7, v8, v9, static (a1, a2, a3, a4, a5, a6, a7, a8, a9, token) =>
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
        using CpuPipelineTemplate<int, int> template = builder.Build(selected);
        Assert.Equal(10, template.StageCount);
        using CpuTemplateBinding<int, int> binding = module.RegisterTemplate("binding", template, new CpuTemplateOptions { MaxInstances = 2 });
        using var fixture = new CpuFixture(module, mode);
        using CompiledCpuPipeline<int, int> first = binding.CreateInstance();
        using CompiledCpuPipeline<int, int> second = binding.CreateInstance();
        Assert.Equal(16, fixture.Wait(first.ExecuteAsync(7)));
        Assert.Equal(18, fixture.Wait(second.ExecuteAsync(9)));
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
        using var builder = new CpuPipelineTemplateBuilder<int>("template");
        CpuTemplateValue<int> v1 = builder.Input;
        CpuTemplateValue<string> v2 = builder.Stage("p2", builder.Input, static value => "two");
        CpuTemplateValue<long> v3 = builder.Stage("p3", builder.Input, static value => 3L);
        CpuTemplateValue<decimal> v4 = builder.Stage("p4", builder.Input, static value => 4m);
        CpuTemplateValue<double> v5 = builder.Stage("p5", builder.Input, static value => 5.0);
        CpuTemplateValue<bool> v6 = builder.Stage("p6", builder.Input, static value => true);
        CpuTemplateValue<char> v7 = builder.Stage("p7", builder.Input, static value => 'g');
        CpuTemplateValue<Guid> v8 = builder.Stage("p8", builder.Input, static value => Guid.Empty);
        CpuTemplateValue<DateTime> v9 = builder.Stage("p9", builder.Input, static value => DateTime.UnixEpoch);
        CpuTemplateValue<object> v10 = builder.Stage("p10", builder.Input, value => marker);
        CpuTemplateValue<int> selected = builder.Stage("join", v1, v2, v3, v4, v5, v6, v7, v8, v9, v10, (a1, a2, a3, a4, a5, a6, a7, a8, a9, a10) =>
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
        using CpuPipelineTemplate<int, int> template = builder.Build(selected);
        Assert.Equal(11, template.StageCount);
        using CpuTemplateBinding<int, int> binding = module.RegisterTemplate("binding", template, new CpuTemplateOptions { MaxInstances = 2 });
        using var fixture = new CpuFixture(module, mode);
        using CompiledCpuPipeline<int, int> first = binding.CreateInstance();
        using CompiledCpuPipeline<int, int> second = binding.CreateInstance();
        Assert.Equal(17, fixture.Wait(first.ExecuteAsync(7)));
        Assert.Equal(19, fixture.Wait(second.ExecuteAsync(9)));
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
        using var builder = new CpuPipelineTemplateBuilder<int>("template");
        CpuTemplateValue<int> v1 = builder.Input;
        CpuTemplateValue<string> v2 = builder.Stage("p2", builder.Input, static value => "two");
        CpuTemplateValue<long> v3 = builder.Stage("p3", builder.Input, static value => 3L);
        CpuTemplateValue<decimal> v4 = builder.Stage("p4", builder.Input, static value => 4m);
        CpuTemplateValue<double> v5 = builder.Stage("p5", builder.Input, static value => 5.0);
        CpuTemplateValue<bool> v6 = builder.Stage("p6", builder.Input, static value => true);
        CpuTemplateValue<char> v7 = builder.Stage("p7", builder.Input, static value => 'g');
        CpuTemplateValue<Guid> v8 = builder.Stage("p8", builder.Input, static value => Guid.Empty);
        CpuTemplateValue<DateTime> v9 = builder.Stage("p9", builder.Input, static value => DateTime.UnixEpoch);
        CpuTemplateValue<object> v10 = builder.Stage("p10", builder.Input, value => marker);
        CpuTemplateValue<int> selected = builder.StageAsync("join", v1, v2, v3, v4, v5, v6, v7, v8, v9, v10, (a1, a2, a3, a4, a5, a6, a7, a8, a9, a10, token) =>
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
        using CpuPipelineTemplate<int, int> template = builder.Build(selected);
        Assert.Equal(11, template.StageCount);
        using CpuTemplateBinding<int, int> binding = module.RegisterTemplate("binding", template, new CpuTemplateOptions { MaxInstances = 2 });
        using var fixture = new CpuFixture(module, mode);
        using CompiledCpuPipeline<int, int> first = binding.CreateInstance();
        using CompiledCpuPipeline<int, int> second = binding.CreateInstance();
        Assert.Equal(17, fixture.Wait(first.ExecuteAsync(7)));
        Assert.Equal(19, fixture.Wait(second.ExecuteAsync(9)));
    }
}
