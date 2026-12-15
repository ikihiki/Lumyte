using System.Reflection;
using System.Reflection.Emit;
using Lumyte.Graphics.Abstractions;
using Lumyte.Graphics.Validation;
using Lumyte.Graphics.Vulkan;
using Xunit;

namespace Lumyte.Graphics.Tests;

/// <summary>Deterministic count, ownership, direct-span and callback lifetime regressions.</summary>
public sealed partial class ShaderCopyHotPathTests
{
    /// <summary>Static counts describe physical slots without reading instances or getters.</summary>
    [Fact]
    public void GeneratedCountsMatchPhysicalWriterCalls()
    {
        CheckCount(new ReadonlyOuterArguments(17), 0);
        CheckCount(default(UnifiedTransferValue), 1);
        CheckCount(new WireCursorValue(31), 2);
        CheckCount(new CopyEightReferences(), 8);
        var value = new WireCursorGetterValue { Number = 17 };
        Assert.Equal(1, Count<WireCursorGetterValue>());
        Assert.Equal(0, value.GetterCalls);
        CheckCount(value, 1);
        Assert.Equal(1, value.GetterCalls);
        Assert.Equal(17u, value.Number);
        MethodInfo getter = typeof(IShaderArguments).GetProperty(nameof(IShaderArguments.ReferenceCount))!.GetMethod!;
        Assert.True(getter.IsStatic);
        Assert.True(getter.IsAbstract);
    }

    /// <summary>Dependency snapshots own immutable copies of reference identities.</summary>
    [Fact]
    public void MetadataOwnsImmutableDependencySnapshot()
    {
        IShaderReference reference = new Reference();
        IShaderReference[] slots = [reference, reference];
        var metadata = new ShaderDependencyMetadata(slots);
        slots[0] = new Reference();
        Assert.Equal(2, metadata.References.Count);
        Assert.All(metadata.References, item => Assert.Same(reference, item));
        Assert.False(metadata.References is IShaderReference[]);
        Assert.Throws<NotSupportedException>(() => ((IList<IShaderReference>)metadata.References)[0] = slots[0]);
        Assert.Empty(new ShaderDependencyMetadata([]).References);
    }

    /// <summary>Raw writers have no semantic count fields, constructor parameters or guards.</summary>
    /// <param name="backend">The backend under test.</param>
    [Theory]
    [InlineData("Wgpu")]
    [InlineData("Vulkan")]
    public void RawWritersHaveNoReferenceCountContract(string backend)
    {
        Type writer = Assembly.Load("Lumyte.Graphics." + backend).GetType($"Lumyte.Graphics.{backend}.{backend}ShaderValueWriter", true)!;
        Assert.Null(writer.GetMethod("ValidateExpectedCount", BindingFlags.Static | BindingFlags.NonPublic));
        Assert.DoesNotContain(writer.GetFields(Hidden), field => field.Name.Contains("referenceCount", StringComparison.OrdinalIgnoreCase) || field.Name.Contains("expectedCount", StringComparison.OrdinalIgnoreCase));
        Assert.All(writer.GetConstructors(Hidden), constructor => Assert.DoesNotContain(constructor.GetParameters(), parameter => parameter.Name == "expectedCount"));
    }

    /// <summary>Leases reject every overlapping writer and release safely on exception unwinding.</summary>
    [Fact]
    public void ValidationLeaseProtectsMappedAllocationAndCleansUp()
    {
        var validation = new GraphicsValidation();
        object buffer = new();
        var original = new ApplicationException("original codec failure");
        Exception? error = Record.Exception((Action)(() =>
        {
            using GraphicsValidation.HostWriteLease lease = validation.BeginHostWrite(buffer, 16, 32);
            Assert.Throws<InvalidOperationException>(() => validation.BeginHostWrite(buffer, 32, 1));
            Assert.Throws<InvalidOperationException>(() => validation.HostAccess(buffer, ResourceAccess.HostWrite, 16, 1));
            Assert.Throws<InvalidOperationException>(() => validation.ValidateUnmap(buffer));
            Assert.Throws<InvalidOperationException>(() => validation.Map(buffer));
            Assert.Throws<InvalidOperationException>(() => validation.ValidateRelease(buffer));
            using GraphicsValidation.HostWriteLease disjoint = validation.BeginHostWrite(buffer, 48, 16);
            validation.HostAccess(buffer, ResourceAccess.HostWrite, 0, 16);
            throw original;
        }));
        Assert.Same(original, error);
        validation.ValidateUnmap(buffer);
        validation.Map(buffer);
        validation.ValidateRelease(buffer);
        GraphicsValidation.HostWriteLease later = validation.BeginHostWrite(buffer, 16, 32);
        later.Dispose();
        later.Dispose();
        validation.Release(buffer);
    }

    /// <summary>Disabled validation does not create a tracker or execute unsafe native callbacks.</summary>
    [Fact]
    public void DisabledValidationDoesNotAllocateLeaseOrInvokeCallback()
    {
        GraphicsValidation? validation = null;
        int callbacks = 0;
        object Buffer()
        {
            callbacks++;
            return new();
        }

        using GraphicsValidation.HostWriteLease? lease = validation?.BeginHostWrite(Buffer(), 0, 4);
        Assert.Null(validation);
        Assert.Null(lease);
        Assert.Equal(0, callbacks);
    }

    /// <summary>Native compiled transfer entrypoints perform exactly one borrow without a diagnostic lease.</summary>
    /// <param name="backend">The native backend under test.</param>
    [Theory]
    [InlineData("Wgpu")]
    [InlineData("Vulkan")]
    public void NativeILBorrowsOnceAndWriterDoesNotCallBufferCopies(string backend)
    {
        var assembly = Assembly.Load("Lumyte.Graphics." + backend);
        Type transfer = assembly.GetType($"Lumyte.Graphics.{backend}.{backend}ShaderTransfer", true)!;
        MethodInfo copy = transfer.GetMethod("CopyFrom", BindingFlags.Static | BindingFlags.NonPublic)!;
        (System.Reflection.Emit.OpCode Code, MemberInfo? Member)[] instructions = ImmediateRootCommandTests.Instructions(copy).ToArray();
        Assert.Single(instructions, item => item.Member?.Name == "GetMappedUploadSpan");
        Assert.DoesNotContain(instructions, item => item.Member?.Name == "BeginHostWrite");
        Assert.DoesNotContain(instructions, item => item.Member?.Name == "get_ReferenceCount");
        Type writer = assembly.GetType($"Lumyte.Graphics.{backend}.{backend}ShaderValueWriter", true)!;
        MethodInfo write = writer.GetMethod("WriteValue")!;
        Assert.DoesNotContain(ImmediateRootCommandTests.Instructions(write), item => item.Member?.Name == "CopyBytesFrom");
        (OpCode Code, MemberInfo? Member)[] referenceInstructions = ImmediateRootCommandTests.Instructions(writer.GetMethod("WriteReference")!).ToArray();
        Assert.DoesNotContain(referenceInstructions, item => item.Member?.Name is "GetBufferDeviceAddress" or "WriteValue");
        Assert.DoesNotContain(referenceInstructions, item => item.Code == OpCodes.Localloc);
        Assert.Single(referenceInstructions, item => item.Member?.Name == "ValidateWrite");
    }

    /// <summary>The Vulkan native address query is constructor-only; D3D caches at allocation.</summary>
    [Fact]
    public void NativeAddressQueriesRemainAllocationOnly()
    {
        Type buffer = typeof(VulkanDevice).Assembly.GetType("Lumyte.Graphics.Vulkan.VulkanBuffer`1", true)!;
        FieldInfo address = buffer.GetField("_shaderAddress", Hidden)!;
        Assert.Equal(typeof(ulong), address.FieldType);
        Assert.True(address.IsInitOnly);
        ConstructorInfo constructor = Assert.Single(buffer.GetConstructors(Hidden));
        Assert.Single(ImmediateRootCommandTests.Instructions(constructor), item => item.Member?.Name == "GetBufferDeviceAddress");
        foreach (MethodInfo method in buffer.GetMethods(Hidden | BindingFlags.Public))
        {
            Assert.DoesNotContain(ImmediateRootCommandTests.Instructions(method), item => item.Member?.Name == "GetBufferDeviceAddress");
        }
    }
}
