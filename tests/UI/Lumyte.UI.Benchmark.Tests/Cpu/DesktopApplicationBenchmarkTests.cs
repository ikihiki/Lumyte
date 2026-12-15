using System.Reflection;
using BenchmarkDotNet.Attributes;
using Lumyte.UI.Application.Desktop.Benchmark.HostCompletedFrame;
using Xunit;

namespace Lumyte.UI.Benchmark.Tests;

/// <summary>Validates exact completion joins independently of graphics and gates genuine native presentation coverage.</summary>
public sealed partial class DesktopApplicationBenchmarkTests
{
    /// <summary>Checks stale in-flight completion, foreign runs/sources and unassociated IDs cannot satisfy a request.</summary>
    /// <returns>The deterministic acknowledgment test.</returns>
    [Fact]
    public async Task CompletionRequiresNewAcceptedMatchingFrameAsync()
    {
        using var listener = new FrameAcknowledgment();
        var run = Guid.NewGuid();
        var source = Guid.NewGuid();
        listener.Observe(true, run, 1, source);
        Task<long> completion = listener.Arm();
        listener.Observe(false, run, 1, source, presented: true);
        listener.Observe(true, Guid.Empty, 0, source);
        Assert.False(completion.IsCompleted);
        listener.Observe(true, run, 2, source);
        listener.Observe(false, run, 1, source, presented: true);
        listener.Observe(false, Guid.NewGuid(), 2, source, presented: true);
        listener.Observe(false, run, 2, Guid.NewGuid(), presented: true);
        Assert.False(completion.IsCompleted);
        listener.Observe(false, run, 2, source, presented: true);
        Assert.Equal(2, await completion);
        Task<long> next = listener.Arm();
        listener.Observe(false, run, 2, source, presented: true);
        Assert.False(next.IsCompleted);
        listener.Observe(true, run, 3, source);
        listener.Observe(false, run, 3, source, presented: true);
        Assert.Equal(3, await next);
    }

    /// <summary>Rejects overlapping serial requests and failed presentation instead of counting success.</summary>
    /// <returns>The deterministic failure test.</returns>
    [Fact]
    public async Task FailedFrameDoesNotBecomeSuccessfulSampleAsync()
    {
        using var listener = new FrameAcknowledgment();
        Task<long> completion = listener.Arm();
        Assert.Throws<InvalidOperationException>(() => { _ = listener.Arm(); });
        var run = Guid.NewGuid();
        var source = Guid.NewGuid();
        listener.Observe(true, run, 1, source);
        listener.Observe(false, run, 1, source, outcome: 3);
        await Assert.ThrowsAsync<InvalidOperationException>(() => completion);
        Task<long> recovered = listener.Arm();
        listener.Observe(true, run, 2, source, generation: 1);
        await Assert.ThrowsAsync<InvalidOperationException>(() => recovered);
    }

    /// <summary>Rejects enumeration, CPU fallback and missing actual adapter identity without native initialization.</summary>
    [Fact]
    public void NativeAuditRequiresActualSelectedHardwareLine()
    {
        Assert.False(NativeAdapterAudit.IsHardwareSelection("* AdapterInfo { device_type: IntegratedGpu }"));
        Assert.False(NativeAdapterAudit.IsHardwareSelection("Request adapter result AdapterInfo { device_type: Cpu }"));
        Assert.False(NativeAdapterAudit.IsHardwareSelection("Request adapter result AdapterInfo { name: lavapipe, device_type: IntegratedGpu }"));
        Assert.True(NativeAdapterAudit.IsHardwareSelection("Request adapter result AdapterInfo { name: hardware, device_type: IntegratedGpu }"));
    }

    /// <summary>Checks the bounded eight-case contract and purpose category without constructing an application.</summary>
    [Fact]
    public void DesktopCasesAreBoundedAndExplicitlyIntegrated()
    {
        Type type = typeof(DesktopFrameBenchmarks);
        Assert.Equal(4, type.GetMethods().Count(method => method.IsDefined(typeof(BenchmarkAttribute))));
        Assert.Equal(new object[] { 100, 1000 }, type.GetProperty(nameof(DesktopFrameBenchmarks.ItemCount))!.GetCustomAttribute<ParamsAttribute>()!.Values);
        Assert.Equal(new[] { "Screening", "Comparison", "Diagnostic" }, type.GetCustomAttribute<BenchmarkCategoryAttribute>()!.Categories);
        Assert.Throws<InvalidDataException>(() => PresentationPixels.Verify(new byte[33], new[] { false }));
    }
}
