using System.Runtime.CompilerServices;
using Lumyte.Graphics.Abstractions;
using Lumyte.Graphics.Benchmarks.Testing;
using Lumyte.Graphics.Drawing2D;
using Lumyte.Graphics.Pipelines;
using Xunit;

namespace Lumyte.Graphics.Tests;

/// <summary>Proves direct typed allocation capacity and absence of renderer signature/cache machinery.</summary>
public sealed class RendererOwnedStorageTests
{
    /// <summary>Checks growth retains backing capacity after shrink, with independent typed ABI lanes and invocation owners.</summary>
    [Fact]
    public void CapacityGrowthShrinkAndTypeRoutingAreDirect()
    {
        using var device = new CpuGraphicsDevice();
        long resident = 0;
        var root = new GraphicsRendererStorage(bytes => resident += bytes, bytes => resident -= bytes);
        IGraphicsBuffer<int>? grown = null;
        try
        {
            int[] counts = [1, 33, 2];
            for (int frame = 0; frame < 3; frame++)
            {
                root.Begin();
                GraphicsRendererStorage first = root.NextInvocation();
                int requested = counts[frame];
                GraphicsOwnedAllocation slot = first.Buffer(new BufferDesc<int> { Count = (ulong)requested, Usage = BufferUsage.CopySource, Memory = MemoryPreference.Upload });
                var allocation = (IGraphicsBuffer<int>)slot.Acquire(device);
                Assert.True(allocation.Count >= (ulong)requested);
                if (frame == 1)
                {
                    grown = allocation;
                    slot.State = (TextureState.Undefined, new(PipelineStage.Copy, ResourceAccess.CopyRead));
                }
                else if (frame == 2)
                {
                    Assert.Same(grown, allocation);
                    Assert.Equal(33ul, allocation.Count);
                    Assert.Equal(ResourceAccess.CopyRead, slot.State!.Value.Scope.Access);
                }

                // A different element type cannot reinterpret the int backing, regardless of declaration order.
                var typed = (IGraphicsBuffer<float>)first.Buffer(new BufferDesc<float> { Count = 2, Usage = BufferUsage.CopySource, Memory = MemoryPreference.Upload }).Acquire(device);
                Assert.NotSame(allocation, typed);
                GraphicsRendererStorage second = root.NextInvocation();
                var separate = (IGraphicsBuffer<int>)second.Buffer(new BufferDesc<int> { Count = 2, Usage = BufferUsage.CopySource, Memory = MemoryPreference.Upload }).Acquire(device);
                Assert.NotSame(allocation, separate);
            }
        }
        finally
        {
            root.Release();
        }

        Assert.Equal(0, resident);
        root.Release();
    }

    /// <summary>Guards the renderer's source path against reintroducing full declaration signatures or persistent keyed asset matching.</summary>
    [Fact]
    public void RendererHasNoSignatureOrDictionaryMatching()
    {
        string root = Path.GetFullPath(Path.Combine(Path.GetDirectoryName(SourcePath())!, "../../.."));
        string renderer = File.ReadAllText(Path.Combine(root, "src/Graphics/Lumyte.Graphics.Drawing2D.RenderGraph/DrawingRenderer2D.cs"));
        string preparation = File.ReadAllText(Path.Combine(root, "src/Graphics/Lumyte.Graphics.Drawing2D.RenderGraph/DrawingStages.Preparation.cs"));
        string allocator = File.ReadAllText(Path.Combine(root, "src/Graphics/Lumyte.Graphics.Pipelines/GraphicsRendererStorage.cs"));
        string allocation = File.ReadAllText(Path.Combine(root, "src/Graphics/Lumyte.Graphics.Pipelines/GraphicsOwnedAllocation.cs"));
        foreach (string source in new[] { renderer, preparation, allocator, allocation })
        {
            Assert.DoesNotContain("SessionSignature", source, StringComparison.Ordinal);
            Assert.DoesNotContain("Dictionary<", source, StringComparison.Ordinal);
        }

        Assert.Contains("pipeline.SessionAssets = null", renderer, StringComparison.Ordinal);
        Assert.Contains("pipeline.SessionTables = null", renderer, StringComparison.Ordinal);
        Assert.DoesNotContain("commandSelections", renderer, StringComparison.Ordinal);
        Assert.DoesNotContain("DeclarationScope", renderer, StringComparison.Ordinal);
    }

    /// <summary>Reference-bearing arrays retain physical capacity while an active slice bounds visible elements.</summary>
    [Fact]
    public void OpaqueReferenceArraysRetainPhysicalCapacity()
    {
        using var device = new CpuGraphicsDevice();
        var data = new GraphicsRendererStorage(_ => { }, _ => { });
        try
        {
            Assert.True(DrawingInstruction.ReferenceCount > 0);
            data.Begin();
            var first = (IGraphicsShaderDataBuffer<DrawingInstruction>)data.ShaderData<DrawingInstruction>(DrawingShaders2D.Fragment, 3, MemoryPreference.Automatic).Acquire(device);
            data.Begin();
            var repeated = (IGraphicsShaderDataBuffer<DrawingInstruction>)data.ShaderData<DrawingInstruction>(DrawingShaders2D.Fragment, 3, MemoryPreference.Automatic).Acquire(device);
            Assert.Same(first, repeated);
            data.Begin();
            var smaller = (IGraphicsShaderDataBuffer<DrawingInstruction>)data.ShaderData<DrawingInstruction>(DrawingShaders2D.Fragment, 1, MemoryPreference.Automatic).Acquire(device);
            Assert.Same(first, smaller);
            Assert.Equal(3ul, smaller.Count);
            Assert.Equal(1ul, smaller.SliceElements(0, 1).Count);
        }
        finally
        {
            data.Release();
        }
    }

    /// <summary>Failed native cleanup keeps both the direct resource reference and its budget reservation available for retry.</summary>
    [Fact]
    public void AllocationReleaseFailureRetainsDirectOwnerAndBudget()
    {
        using var device = new CpuGraphicsDevice();
        long bytes = 0;
        var native = new FailingRelease();
        var allocation = new GraphicsOwnedAllocation(value => bytes += value, value => bytes -= value);
        allocation.Request(1, 4, (_, _) => native);
        Assert.Same(native, allocation.Acquire(device));
        Assert.Equal(132, bytes);
        Assert.Throws<InvalidOperationException>(allocation.Dispose);
        Assert.Equal(132, bytes);
        Assert.True(allocation.Reusing);
        allocation.Dispose();
        allocation.Dispose();
        Assert.Equal(0, bytes);
        Assert.Equal(2, native.Attempts);
    }

    /// <summary>Empty invocation and typed-slot metadata consumes the shared budget even before native creation.</summary>
    [Fact]
    public void MetadataReservationPrecedesRetainingOwnersAndSlots()
    {
        using var device = new CpuGraphicsDevice();
        long resident = 0;
        void Reserve(long bytes)
        {
            if (bytes > 512 - resident)
            {
                throw new InvalidOperationException("metadata budget exhausted");
            }

            resident += bytes;
        }

        var root = new GraphicsRendererStorage(Reserve, bytes => resident -= bytes);
        try
        {
            GraphicsRendererStorage owner = root.NextInvocation();
            owner.Buffer(new BufferDesc<int> { Count = 64, Usage = BufferUsage.CopySource, Memory = MemoryPreference.Upload });
            Assert.Equal(512, resident);
            Assert.Equal(0, device.Counters.BufferCreates);
            Assert.Throws<InvalidOperationException>(() => root.NextInvocation());
            Assert.Equal(512, resident);
        }
        finally
        {
            root.Release();
        }

        Assert.Equal(0, resident);
    }

    /// <summary>Reset drops high-water invocation backing storage before returning its metadata reservations.</summary>
    [Fact]
    public void ResetReleasesInvocationListBackingCapacity()
    {
        long resident = 0;
        var root = new GraphicsRendererStorage(bytes => resident += bytes, bytes => resident -= bytes);
        try
        {
            for (int index = 0; index < 64; index++)
            {
                root.NextInvocation();
            }

            root.Release(close: false);
            Assert.Equal(128, resident);
            var owners = (List<GraphicsRendererStorage>)typeof(GraphicsRendererStorage).GetField("_invocations", System.Reflection.BindingFlags.Instance | System.Reflection.BindingFlags.NonPublic)!.GetValue(root)!;
            Assert.Empty(owners);
            Assert.Equal(0, owners.Capacity);
            root.NextInvocation();
            Assert.Equal(256, resident);
        }
        finally
        {
            root.Release();
        }

        Assert.Equal(0, resident);
    }

    private static string SourcePath([CallerFilePath] string path = "") => path;

    private sealed class FailingRelease : IDisposable
    {
        internal int Attempts { get; private set; }

        public void Dispose()
        {
            if (++Attempts == 1)
            {
                throw new InvalidOperationException("injected native release failure");
            }
        }
    }
}
