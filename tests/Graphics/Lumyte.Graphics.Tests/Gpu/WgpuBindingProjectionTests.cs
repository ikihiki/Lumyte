using System.Reflection;
using System.Runtime.ExceptionServices;
using Lumyte.Graphics.Abstractions;
using Lumyte.Graphics.Shared;
using Lumyte.Graphics.Wgpu;
using Xunit;

namespace Lumyte.Graphics.Tests;

/// <summary>Checks that a reused table projection preserves old snapshots and invalidates on registration changes.</summary>
public sealed partial class WgpuBindingProjectionTests
{
    /// <summary>Replacing a range or access updates remapping without mutating already recorded snapshots.</summary>
    [Trait("GpuBackend", "Wgpu")]
    [GpuFact]
    [Trait("Execution", "Gpu")]
    public void RegistrationChangesInvalidateProjection()
    {
        using var device = WgpuDevice.Create();
        using IGraphicsBuffer<uint> buffer = device.CreateBuffer<uint>(new() { Count = 32, Usage = BufferUsage.ShaderRead | BufferUsage.ShaderWrite, Memory = MemoryPreference.Automatic });
        using IArgumentTable selected = device.CreateArgumentTable(new() { BufferCapacity = 8 });
        object Invoke(string name, params object[] arguments)
        {
            try
            {
                return selected.GetType().GetMethod(name, BindingFlags.Instance | BindingFlags.NonPublic)!.Invoke(selected, arguments)!;
            }
            catch (TargetInvocationException exception) when (exception.InnerException is not null)
            {
                ExceptionDispatchInfo.Capture(exception.InnerException).Throw();
                throw;
            }
        }

        IReadOnlyCollection<IShaderReference> Snapshot() => (IReadOnlyCollection<IShaderReference>)Invoke("SnapshotRegistrations");
        ShaderBindingData Data(ShaderTargetData target) => (ShaderBindingData)Invoke("GetBindingData", target);
        selected.WriteBuffer(5, buffer.SliceElements(0, 8));
        IReadOnlyCollection<IShaderReference> first = Snapshot();
        var target = new ShaderTargetData(ShaderTarget.Wgsl, ShaderStage.Compute, "main", "test", "row-major", [], "{}");
        ShaderBindingData firstData = Data(target);
        Assert.Same(first, Snapshot());
        Assert.Same(firstData, Data(target));
        selected.ReleaseBuffer(6);
        Assert.Same(firstData, Data(target));
        selected.WriteBuffer(5, buffer.SliceElements(0, 16), ShaderBufferAccess.ReadWrite);
        ShaderBindingData replacement = Data(target);
        Assert.NotSame(first, Snapshot());
        Assert.NotSame(firstData, replacement);
        Assert.Equal(32UL, Assert.Single(first).RegistrationSizeInBytes);
        Assert.Equal(64UL, Assert.Single(Snapshot()).RegistrationSizeInBytes);
        Assert.Single(firstData.Buffers);
        Assert.Empty(firstData.Writable);
        Assert.Empty(replacement.Buffers);
        Assert.Single(replacement.Writable);
        selected.ReleaseBuffer(5);
        Assert.Empty(Snapshot());
        Assert.Empty(Data(target).Map);
        selected.Dispose();
        Assert.Throws<ObjectDisposedException>(() => Snapshot());
        Assert.Throws<ObjectDisposedException>(() => Data(target));
    }
}
