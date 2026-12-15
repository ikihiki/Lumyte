using System.Reflection;
using BenchmarkDotNet.Attributes;
using Lumyte.Graphics.Abstractions;
using Lumyte.UI.Application.Desktop.Benchmark.BackendCpu;
using Xunit;

namespace Lumyte.UI.Benchmark.Tests;

/// <summary>Separates native CPU command discard from untimed actual GPU correctness validation.</summary>
public sealed partial class NativeUiCpuTests
{
    /// <summary>Checks that only the two explicitly named small-scene backend CPU methods are registered.</summary>
    [Fact]
    public void NativeCpuCasesAreBoundedAndDoNotClaimPresentation()
    {
        Type type = typeof(NativeUiRecordingBenchmarks);
        MethodInfo[] methods = type.GetMethods().Where(method => method.IsDefined(typeof(BenchmarkAttribute))).ToArray();
        Assert.Equal(2, methods.Length);
        Assert.All(methods, method => Assert.Equal(typeof(Task<CommandBufferState>), method.ReturnType));
        Assert.Equal(new[] { "Comparison" }, type.GetCustomAttribute<BenchmarkCategoryAttribute>()!.Categories);
        Assert.DoesNotContain(type.GetProperties(), property => property.IsDefined(typeof(ParamsAttribute)));
        using var fixture = new NativeUiRecordingFixture();
        Assert.Null(fixture.AdapterIdentity);
        Assert.Equal(0, fixture.ValidationSubmissions);
    }
}
