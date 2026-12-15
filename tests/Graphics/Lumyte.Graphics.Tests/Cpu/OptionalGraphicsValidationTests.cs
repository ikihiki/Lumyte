using Lumyte.Graphics.Abstractions;
using Lumyte.Graphics.Validation;
using Xunit;

namespace Lumyte.Graphics.Tests;

/// <summary>Exercises paired enabled and disabled diagnostics at a fake native boundary.</summary>
public sealed partial class OptionalGraphicsValidationTests
{
    /// <summary>Checks explicit diagnostic opt-in without issuing invalid native GPU commands.</summary>
    /// <param name="enabled">Whether the optional layer is enabled.</param>
    [Theory]
    [InlineData(false)]
    [InlineData(true)]
    public void LifetimeAndMappingAreOptIn(bool enabled)
    {
        GraphicsValidation? validation = enabled ? new() : null;
        object device = new(), resource = new(), command = new();
        validation?.Register(resource, device);
        validation?.Use(command, resource);
        void Release() => validation?.Release(resource);
        void Map() => validation?.Map(resource);
        if (enabled)
        {
            Assert.Throws<InvalidOperationException>(Release);
            Assert.Throws<InvalidOperationException>(Map);
            Assert.Throws<InvalidOperationException>(() => validation!.Release(device));
        }
        else
        {
            Release();
            Map();
            Assert.Null(validation);
        }

        validation?.Submit(command);
        if (enabled)
        {
            Assert.Throws<InvalidOperationException>(() => validation!.Discard(command));
        }

        validation?.Complete(command);
        Release();
        validation?.Release(device);
    }

    /// <summary>Checks explicit diagnostic opt-in without issuing invalid native GPU commands.</summary>
    /// <param name="enabled">Whether the optional layer is enabled.</param>
    [Theory]
    [InlineData(false)]
    [InlineData(true)]
    public void CopyHazardsAndScopesAreOptIn(bool enabled)
    {
        GraphicsValidation? validation = enabled ? new() : null;
        object buffer = new(), command = new();
        BarrierScope write = new(PipelineStage.Copy, ResourceAccess.CopyWrite);
        BarrierScope read = new(PipelineStage.Copy, ResourceAccess.CopyRead);
        validation?.Access(command, buffer, write);
        void Missing() => validation?.Access(command, buffer, read);
        void Wrong() => validation?.Barrier(command, buffer, read, read);
        if (enabled)
        {
            Assert.Throws<InvalidOperationException>(Missing);
            Assert.Throws<InvalidOperationException>(Wrong);
        }
        else
        {
            Missing();
            Wrong();
        }

        validation?.Barrier(command, buffer, write, read);
        validation?.Access(command, buffer, read);
    }

    /// <summary>Checks explicit diagnostic opt-in without issuing invalid native GPU commands.</summary>
    /// <param name="enabled">Whether the optional layer is enabled.</param>
    [Theory]
    [InlineData(false)]
    [InlineData(true)]
    public void BinarySemaphoreMisuseIsOptIn(bool enabled)
    {
        GraphicsValidation? validation = enabled ? new() : null;
        using var semaphore = new FakeSemaphore();
        var signal = new QueueSubmitDesc { CommandBuffers = [], SignalSemaphores = [semaphore] };
        var wait = new QueueSubmitDesc { CommandBuffers = [], WaitSemaphores = [new() { Semaphore = semaphore, Stages = PipelineStage.Copy }] };
        object first = new(), second = new();
        void Unsignaled() => validation?.ValidateSemaphores(wait);
        if (enabled)
        {
            Assert.Throws<InvalidOperationException>(Unsignaled);
        }
        else
        {
            Unsignaled();
        }

        validation?.ValidateSemaphores(signal);
        validation?.SubmittedSemaphores(first, signal);
        if (enabled)
        {
            Assert.Throws<InvalidOperationException>(() => validation!.ValidateSemaphores(signal));
        }

        validation?.ValidateSemaphores(wait);
        validation?.SubmittedSemaphores(second, wait);
        if (enabled)
        {
            Assert.Throws<InvalidOperationException>(() => validation!.Release(semaphore));
        }

        validation?.CompleteSemaphores(first);
        validation?.CompleteSemaphores(second);
        validation?.ValidateSemaphores(signal);
        validation?.Release(semaphore);
    }

    /// <summary>Checks explicit diagnostic opt-in without issuing invalid native GPU commands.</summary>
    /// <param name="enabled">Whether the optional layer is enabled.</param>
    [Theory]
    [InlineData(false)]
    [InlineData(true)]
    public void DeviceStateIsNullUntilExplicitlyEnabled(bool enabled)
    {
        Type type = typeof(Lumyte.Graphics.Vulkan.VulkanDevice);
        var raw = (IGraphicDevice)System.Runtime.CompilerServices.RuntimeHelpers.GetUninitializedObject(type);
        Assert.False(raw.ValidationEnabled);
        Assert.Null(type.GetMethod("EnableValidation"));
        Assert.DoesNotContain(type.GetFields(System.Reflection.BindingFlags.Instance | System.Reflection.BindingFlags.Public | System.Reflection.BindingFlags.NonPublic), field => field.FieldType == typeof(GraphicsValidation));
        Lumyte.Graphics.Wgpu.WgpuDevice backend = CreateManagedDevice();
        using ValidationDevice? layer = enabled ? new(backend) : null;
        IGraphicDevice device = layer ?? (IGraphicDevice)backend;
        Assert.Equal(enabled, device.ValidationEnabled);
        Assert.False(((IGraphicDevice)backend).ValidationEnabled);
    }

    /// <summary>Checks repeated texture Before states without a native GPU call.</summary>
    /// <param name="enabled">Whether the optional layer is enabled.</param>
    [Theory]
    [InlineData(false)]
    [InlineData(true)]
    public void TextureStateMismatchIsOptIn(bool enabled)
    {
        GraphicsValidation? validation = enabled ? new() : null;
        var texture = (IGraphicsTexture)System.Runtime.CompilerServices.RuntimeHelpers.GetUninitializedObject(typeof(Lumyte.Graphics.Vulkan.VulkanDevice).Assembly.GetType("Lumyte.Graphics.Vulkan.VulkanTexture")!);
        object command = new();
        var barrier = new TextureBarrierDesc { Texture = texture, Range = new(0, 1, 0, 1), BeforeState = TextureState.Undefined, AfterState = TextureState.CopyDestination, Before = new(PipelineStage.None, ResourceAccess.None), After = new(PipelineStage.Copy, ResourceAccess.CopyWrite) };
        validation?.TextureBarrier(command, barrier);
        if (enabled)
        {
            Assert.Throws<InvalidOperationException>(() => validation!.TextureBarrier(command, barrier));
        }
        else
        {
            validation?.TextureBarrier(command, barrier);
        }
    }

    /// <summary>Checks actual backend registration identity without native calls.</summary>
    /// <param name="enabled">Whether diagnostics are enabled.</param>
    [Theory]
    [InlineData(false)]
    [InlineData(true)]
    public void ReleasedRegistrationIsDiagnosed(bool enabled)
    {
        Lumyte.Graphics.Wgpu.WgpuDevice raw = CreateManagedDevice();
        using ValidationDevice? layer = enabled ? new(raw) : null;
        IGraphicDevice device = layer ?? (IGraphicDevice)raw;
        using IArgumentTable table = device.CreateArgumentTable(new() { BufferCapacity = 1 });
        const System.Reflection.BindingFlags Hidden = System.Reflection.BindingFlags.Instance | System.Reflection.BindingFlags.NonPublic;
        if (enabled)
        {
            System.Reflection.MethodInfo commit = table.GetType().GetMethod("Commit", Hidden)!;
            System.Reflection.MethodInfo validate = table.GetType().GetMethod("ValidateRevision", Hidden)!;
            object revision = commit.Invoke(table, [2, 0u])!;
            validate.Invoke(table, [2, 0u, revision]);
            table.ReleaseBuffer(0);
            validate.Invoke(table, [2, 0u, revision]); // Invalidated descriptor registrations warn without rejecting the call.
        }
        else
        {
            Assert.Null(table.GetType().GetMethod("ValidateRevision", Hidden));
            table.ReleaseBuffer(0);
        }
    }

    /// <summary>Checks whole-buffer metadata mutation before submission at a managed fake boundary.</summary>
    /// <param name="enabled">Whether diagnostics are enabled.</param>
    [Theory]
    [InlineData(false)]
    [InlineData(true)]
    public void WholeBufferRevisionChecksAreOptIn(bool enabled)
    {
        var source = new FakeDataSource();
        GraphicsValidation? validation = enabled ? new() : null;
        using var command = new FakeCommand();
        validation?.Metadata(command, source, source.Value, write: false);
        source.Value = new ShaderDependencyMetadata(source.Value.References);
        if (enabled)
        {
            Assert.Throws<InvalidOperationException>(() => validation!.PrepareSubmission([command]));
        }
        else
        {
            validation?.PrepareSubmission([command]);
        }
    }

    /// <summary>Rejects enabling diagnostics after resources have escaped the untracked device.</summary>
    [Fact]
    public void LateEnableIsRejectedBeforeCreatingTracker()
    {
        foreach (Type type in new[] { typeof(Lumyte.Graphics.Vulkan.VulkanDevice), typeof(Lumyte.Graphics.Wgpu.WgpuDevice) })
        {
            Assert.Null(type.GetMethod("EnableValidation"));
            Assert.Null(type.GetProperty("Validation"));
            Assert.DoesNotContain(type.GetFields(System.Reflection.BindingFlags.Instance | System.Reflection.BindingFlags.Public | System.Reflection.BindingFlags.NonPublic), field => field.FieldType == typeof(GraphicsValidation));
        }
    }

    /// <summary>Checks logical queue semaphore ownership at the real managed entry without reaching native code.</summary>
    [Fact]
    public void LogicalQueueRejectsForeignSemaphoreBeforeNativeCall()
    {
        Type deviceType = typeof(Lumyte.Graphics.Wgpu.WgpuDevice);
        Lumyte.Graphics.Wgpu.WgpuDevice owner = CreateManagedDevice();
        using var layer = new ValidationDevice(owner);
        var foreign = (Lumyte.Graphics.Wgpu.WgpuDevice)System.Runtime.CompilerServices.RuntimeHelpers.GetUninitializedObject(deviceType);

        const System.Reflection.BindingFlags Constructors = System.Reflection.BindingFlags.Instance | System.Reflection.BindingFlags.Public | System.Reflection.BindingFlags.NonPublic;
        var queue = (IGraphicsQueue)Activator.CreateInstance(deviceType.Assembly.GetType("Lumyte.Graphics.Wgpu.WgpuQueue")!, Constructors, null, [owner], null)!;
        var semaphore = (IGraphicsSemaphore)Activator.CreateInstance(deviceType.Assembly.GetType("Lumyte.Graphics.Wgpu.WgpuSemaphore")!, Constructors, null, [foreign], null)!;
        Assert.Throws<ArgumentException>(() => layer.Queue.Submit(new QueueSubmitDesc { CommandBuffers = [], SignalSemaphores = [semaphore] }));
        Assert.Throws<ArgumentException>(() => layer.Queue.Submit(new QueueSubmitDesc { CommandBuffers = [], SignalSemaphores = [owner.CreateSemaphore()] }));
        semaphore.Dispose();

        // The wrappers are identities only: never dispose either uninitialized native device.
    }

    /// <summary>Raw pending-map disposal is intrinsically rejected before invalidating the allocation.</summary>
    [Fact]
    public void PendingMapDisposalDoesNotInvalidateBuffer()
    {
        var owner = (Lumyte.Graphics.Wgpu.WgpuDevice)System.Runtime.CompilerServices.RuntimeHelpers.GetUninitializedObject(typeof(Lumyte.Graphics.Wgpu.WgpuDevice));

        Type bufferType = owner.GetType().Assembly.GetType("Lumyte.Graphics.Wgpu.WgpuBuffer`1")!.MakeGenericType(typeof(uint));
        object buffer = System.Runtime.CompilerServices.RuntimeHelpers.GetUninitializedObject(bufferType);
        bufferType.GetField("_owner", System.Reflection.BindingFlags.Instance | System.Reflection.BindingFlags.NonPublic)!.SetValue(buffer, owner);
        bufferType.GetField("_pending", System.Reflection.BindingFlags.Instance | System.Reflection.BindingFlags.NonPublic)!.SetValue(buffer, true);
        Assert.Throws<InvalidOperationException>(() => ((IDisposable)buffer).Dispose());
        Assert.False(((IGraphicDevice)owner).ValidationEnabled);
    }
}
