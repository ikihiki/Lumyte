using System.Collections;
using System.Reflection;
using Lumyte.Graphics.Abstractions;
using Xunit;

namespace Lumyte.Graphics.Drawing.Tests;

/// <summary>Checks immutable per-draw descriptors, root ranges and command-owned retirement on Vulkan.</summary>
public sealed partial class DescriptorReuseGpuTests
{
    /// <summary>Checks ordered pixels across root-only updates, replacement, release, tables, layouts and passes.</summary>
    [Trait("Execution", "Gpu")]
    [Trait("GpuBackend", "Vulkan")]
    [DrawingGpuFact]
    public void OrderedDrawsPreserveEveryDescriptorSnapshot()
    {
        using var scene = new Scene();
        using IGraphicsCommandBuffer commands = scene.Device.CreateCommandBuffer(new());
        scene.BeginTarget(commands);
        IRenderEncoder render = scene.BeginPass(commands, clear: true);
        try
        {
            scene.Draw(render, 0, scene.Table, scene.Pipeline);
            scene.Repeat(render);
            scene.Draw(render, 1, scene.Table, scene.Pipeline);
            scene.Table.WriteTexture(0, scene.Views[1]);
            scene.Draw(render, 2, scene.Table, scene.Pipeline);
            scene.Table.WriteSampler(0, scene.SamplerB);
            scene.Draw(render, 3, scene.Table, scene.Pipeline);
            scene.Table.ReleaseTexture(0);
            scene.Table.WriteTexture(0, scene.Views[3]);
            scene.Draw(render, 4, scene.Table, scene.Pipeline);
            scene.Draw(render, 5, scene.TableB, scene.Pipeline);
            scene.Draw(render, 6, scene.TableB, scene.PipelineB);
            scene.Draw(render, 6, scene.Table, scene.Pipeline);
            scene.Draw(render, 6, scene.TableB, scene.PipelineB);
        }
        finally
        {
            render.End();
        }

        render = scene.BeginPass(commands, clear: false);
        try
        {
            scene.Draw(render, 7, scene.TableB, scene.PipelineB);
        }
        finally
        {
            render.End();
        }

        IEnumerable bindings = Bindings(commands);
        scene.CompleteAndVerify(commands);
        Assert.Equal(5, bindings.Cast<object>().Count());
        Assert.Equal(5, Counter(scene, "AllocatedSets"));
        IShaderReference[][] records = Snapshots(commands);
        Assert.Equal(10, records.Length);
        IShaderReference[] original = records.Single(a => a.Any(r => ReferenceEquals(r.Resource, scene.DrawData) && r.OffsetInBytes == 0) && a.Any(r => ReferenceEquals(r.Resource, scene.Views[0])));
        IShaderReference[] next = records.Single(a => a.Any(r => ReferenceEquals(r.Resource, scene.DrawData) && r.OffsetInBytes == scene.DrawData.ShaderElementStrideInBytes));
        Assert.Contains(original, r => ReferenceEquals(r.Resource, scene.DrawData) && r.OffsetInBytes == 0);
        Assert.Contains(next, r => ReferenceEquals(r.Resource, scene.DrawData) && r.OffsetInBytes == scene.DrawData.ShaderElementStrideInBytes);
        commands.Dispose();
        Assert.Empty(bindings);
        Assert.Empty(Snapshots(commands));
        Assert.Equal(2, Counter(scene, "LiveSets"));
        scene.Table.Dispose();
        scene.TableB.Dispose();
        Assert.Equal(0, Counter(scene, "LiveSets"));
        commands.Dispose();
    }

    /// <summary>Records thirty-two distinct root ranges with exactly one command-owned native descriptor binding.</summary>
    [Trait("Execution", "Gpu")]
    [Trait("GpuBackend", "Vulkan")]
    [DrawingGpuFact]
    public void UnchangedDescriptorsReuseOnePoolForThirtyTwoRoots()
    {
        using var scene = new Scene();
        using IGraphicsCommandBuffer commands = scene.Device.CreateCommandBuffer(new());
        scene.BeginTarget(commands);
        IRenderEncoder render = scene.BeginPass(commands, clear: true);
        try
        {
            for (int i = 0; i < 32; i++)
            {
                scene.Draw(render, i < 5 ? i : i + 3, scene.Table, scene.Pipeline);
            }
        }
        finally
        {
            render.End();
        }

        commands.Finish();
        IEnumerable bindings = Bindings(commands);
        Assert.Single(bindings.Cast<object>());
        object cached = ((IDictionary)scene.Table.GetType().GetField("_sets", BindingFlags.Instance | BindingFlags.NonPublic)!.GetValue(scene.Table)!).Values.Cast<object>().Single();
        IShaderReference[] cachedResources = Registrations(cached);
        Assert.Equal(2, cachedResources.Length);
        Assert.All(cachedResources, r => Assert.True(r.Resource is IGraphicsTextureView or IGraphicsSampler));
        scene.Table.ReleaseBuffer(1);
        Assert.DoesNotContain(cachedResources, r => ReferenceEquals(r.Resource, scene.DrawData));
        IShaderReference[][] snapshots = Snapshots(commands);
        Assert.Equal(32, snapshots.Length);
        Assert.Equal(32, TableCount(scene.Table, "SnapshotBuildCount"));
        Assert.Equal(1, TableCount(scene.Table, "LayoutScanCount"));
        Assert.Equal(1, Counter(scene, "AllocatedSets"));
        ulong[] offsets = snapshots.Select(a => Assert.Single(a, r => ReferenceEquals(r.Resource, scene.DrawData)).OffsetInBytes).ToArray();
        Assert.Equal(32, offsets.Distinct().Count());
        Assert.Contains(34 * scene.DrawData.ShaderElementStrideInBytes, offsets);
        scene.Table.Dispose();
        Assert.Equal(1, Counter(scene, "LiveSets"));
        commands.Dispose();
        Assert.Empty(bindings);
        Assert.Equal(0, Counter(scene, "LiveSets"));
    }

    /// <summary>Unchanged draws reuse all three identities; A/B/A retains each Set once.</summary>
    [Trait("Execution", "Gpu")]
    [Trait("GpuBackend", "Vulkan")]
    [DrawingGpuFact]
    public void RepeatedDrawsAndTableSwitchesTrackActualBinds()
    {
        using var scene = new Scene();
        using IGraphicsCommandBuffer commands = scene.Device.CreateCommandBuffer(new());
        scene.BeginTarget(commands);
        IRenderEncoder render = scene.BeginPass(commands, clear: true);
        try
        {
            scene.Draw(render, 0, scene.Table, scene.Pipeline);
            for (int i = 0; i < 32; i++)
            {
                scene.Repeat(render);
            }

            Assert.Equal(1, NativeBindCount(render, "_pipelineBindCount"));
            Assert.Equal(1, NativeBindCount(render, "_descriptorBindCount"));
            Assert.Single(Snapshots(commands));
            Assert.Equal(1, TableCount(scene.Table, "SnapshotBuildCount"));
            Assert.Equal(1, TableCount(scene.Table, "LayoutScanCount"));
            GraphicsRenderStateDesc state = ModelDrawing.CreateRenderState(ModelDrawing.DefaultMaterial, doubleSided: true) with { DepthStencil = new() };
            render.SetRenderState(state with { Rasterization = state.Rasterization with { FrontFace = FrontFace.Clockwise } });
            scene.Repeat(render);
            Assert.Equal(2, NativeBindCount(render, "_pipelineBindCount"));
            Assert.Equal(1, NativeBindCount(render, "_descriptorBindCount"));
            render.SetRenderState(state);
            scene.Draw(render, 5, scene.TableB, scene.Pipeline);
            scene.Draw(render, 1, scene.Table, scene.Pipeline);
            Assert.Equal(3, NativeBindCount(render, "_pipelineBindCount"));
            Assert.Equal(3, NativeBindCount(render, "_descriptorBindCount"));
            Assert.Equal(2, Bindings(commands).Cast<object>().Count());
            Assert.Equal(3, Snapshots(commands).Length);
            scene.Draw(render, 2, scene.Table, scene.PipelineB);
            Assert.Equal(4, NativeBindCount(render, "_pipelineBindCount"));
            Assert.Equal(4, NativeBindCount(render, "_descriptorBindCount"));
        }
        finally
        {
            render.End();
        }

        render = scene.BeginPass(commands, clear: false);
        scene.Draw(render, 0, scene.Table, scene.Pipeline);
        Assert.Equal(1, NativeBindCount(render, "_pipelineBindCount"));
        Assert.Equal(1, NativeBindCount(render, "_descriptorBindCount"));
        render.End();
        commands.Finish();
    }

    /// <summary>Distinct inline roots survive skipped binds and sparse descriptor layout changes.</summary>
    [Trait("Execution", "Gpu")]
    [Trait("GpuBackend", "Vulkan")]
    [DrawingGpuFact]
    public void StableRootsAndLayoutShapeChangesPreservePixels()
    {
        using var scene = new Scene();
        using IArgumentTable table = scene.CreateWideTable();
        IGpuRef<ModelDrawArguments> rows = table.WriteBuffer(1, scene.DrawData.SliceElements(0, 40));
        using IGraphicsCommandBuffer commands = scene.Device.CreateCommandBuffer(new());
        scene.BeginTarget(commands);
        IRenderEncoder render = scene.BeginPass(commands, clear: true);
        try
        {
            for (int row = 0; row < 8; row++)
            {
                if (row == 1)
                {
                    table.WriteTexture(3, scene.Views[0]);
                }
                else if (row == 2)
                {
                    table.ReleaseTexture(3);
                }

                render.SetPipeline(scene.Pipeline);
                render.SetArgumentTable(table);
                render.SetViewport(new(row * 8, 0, 8, 16, 0, 1));
                render.SetScissor(new((uint)row * 8, 0, 8, 16));
                var root = new ModelDrawRoot(rows.GetElement((ulong)row));
                render.SetArguments(in root);
                scene.Repeat(render);
            }

            Assert.Equal(3, NativeBindCount(render, "_pipelineBindCount"));
            Assert.Equal(3, NativeBindCount(render, "_descriptorBindCount"));
            Assert.Equal(3, TableCount(table, "SnapshotBuildCount"));
            Assert.Equal(3, TableCount(table, "LayoutScanCount"));
            Assert.Equal(3, Snapshots(commands).Length);
        }
        finally
        {
            render.End();
        }

        scene.CompleteAndVerify(commands, [0, 1, -1, -1, -1, 0, 1, 2]);
    }

    /// <summary>Rejects explicitly disposed resources on reuse, without executing invalid recorded commands.</summary>
    /// <param name="resource">The disposed resource category.</param>
    [Trait("Execution", "Gpu")]
    [Trait("GpuBackend", "Vulkan")]
    [DrawingGpuTheory]
    [InlineData("view")]
    [InlineData("texture")]
    [InlineData("sampler")]
    [InlineData("table")]
    public void DisposedDescriptorResourcesAreRejected(string resource)
    {
        using var scene = new Scene();
        using IGraphicsCommandBuffer commands = scene.Device.CreateCommandBuffer(new());
        scene.BeginTarget(commands);
        IRenderEncoder render = scene.BeginPass(commands, clear: true);
        try
        {
            scene.Draw(render, 0, scene.Table, scene.Pipeline);
            switch (resource)
            {
                case "view": scene.Views[0].Dispose(); break;
                case "texture": scene.Textures[0].Dispose(); break;
                case "sampler": scene.Sampler.Dispose(); break;
                default: scene.Table.Dispose(); break;
            }

            int snapshots = Snapshots(commands).Length;
            int sets = Bindings(commands).Cast<object>().Count();
            int pipelines = NativeBindCount(render, "_pipelineBindCount");
            int descriptors = NativeBindCount(render, "_descriptorBindCount");
            Assert.Throws<ObjectDisposedException>(() => scene.Repeat(render));
            Assert.Equal(pipelines, NativeBindCount(render, "_pipelineBindCount"));
            Assert.Equal(descriptors, NativeBindCount(render, "_descriptorBindCount"));
            Assert.Equal(snapshots, Snapshots(commands).Length);
            Assert.Equal(sets, Bindings(commands).Cast<object>().Count());
        }
        finally
        {
            render.End();
        }
    }

    /// <summary>Commits descriptor generations only for successful sampled-resource mutations.</summary>
    [Trait("Execution", "Gpu")]
    [Trait("GpuBackend", "Vulkan")]
    [DrawingGpuFact]
    public void BufferUpdatesAndFailedWritesDoNotChangeDescriptorGeneration()
    {
        using var scene = new Scene();
        PropertyInfo generation = scene.Table.GetType().GetProperty("DescriptorGeneration", BindingFlags.Instance | BindingFlags.NonPublic)!;
        long first = (long)generation.GetValue(scene.Table)!;
        scene.Table.WriteBuffer(1, scene.DrawData.SliceElements(0, 1));
        Assert.Equal(first, generation.GetValue(scene.Table));
        Assert.Throws<ArgumentOutOfRangeException>(() => scene.Table.WriteTexture(1, scene.Views[1]));
        Assert.Throws<ArgumentOutOfRangeException>(() => scene.Table.WriteSampler(1, scene.SamplerB));
        scene.Table.ReleaseBuffer(1);
        scene.Table.WriteTexture(0, scene.Views[0]);
        scene.Table.WriteSampler(0, scene.SamplerB);
        Assert.Equal(first, generation.GetValue(scene.Table));
        using IGraphicsCommandBuffer commands = scene.Device.CreateCommandBuffer(new());
        scene.BeginTarget(commands);
        IRenderEncoder render = scene.BeginPass(commands, clear: true);
        scene.Draw(render, 0, scene.Table, scene.Pipeline);
        scene.Table.WriteTexture(0, scene.Views[1]);
        scene.Table.ReleaseTexture(0);
        scene.Table.WriteTexture(0, scene.Views[0]);
        scene.Table.ReleaseSampler(0);
        scene.Table.WriteSampler(0, scene.Sampler);
        Assert.Equal(first + 1, generation.GetValue(scene.Table));
        Assert.Equal(1, Counter(scene, "AllocatedSets"));
        scene.Draw(render, 1, scene.Table, scene.Pipeline);
        Assert.Equal(2, Counter(scene, "AllocatedSets"));
        render.End();
    }

    /// <summary>Reuses canonical layouts across passes, command disposal and pipeline recreation.</summary>
    [Trait("Execution", "Gpu")]
    [Trait("GpuBackend", "Vulkan")]
    [DrawingGpuFact]
    public void UnchangedTableSurvivesCommandsFramesAndPipelineRecreation()
    {
        using var scene = new Scene();
        for (int frame = 0; frame < 4; frame++)
        {
            using IGraphicsCommandBuffer commands = scene.Device.CreateCommandBuffer(new());
            scene.BeginTarget(commands);
            for (int pass = 0; pass < 2; pass++)
            {
                IRenderEncoder render = scene.BeginPass(commands, clear: pass == 0);
                scene.Draw(render, 0, scene.Table, frame % 2 == 0 ? scene.Pipeline : scene.PipelineB);
                render.End();
            }

            commands.Finish();
            using IGraphicsSubmission submission = scene.Device.Queue.Submit([commands]);
            submission.WaitAsync().GetAwaiter().GetResult();
            Assert.Equal(1, Counter(scene, "AllocatedSets"));
        }

        scene.Pipeline.Dispose();
        using IGraphicsShader vertex = scene.Device.CreateShader(DrawingShaders.LoadModelVertex());
        using IGraphicsShader fragment = scene.Device.CreateShader(DrawingShaders.LoadModelFragment());
        using IGraphicsPipeline replacement = scene.Device.CreateGraphicsPipeline(new() { VertexShader = vertex, FragmentShader = fragment });
        using IGraphicsCommandBuffer last = scene.Device.CreateCommandBuffer(new());
        scene.BeginTarget(last);
        IRenderEncoder final = scene.BeginPass(last, clear: true);
        scene.Draw(final, 0, scene.Table, replacement);
        final.End();
        last.Finish();
        Assert.Equal(1, Counter(scene, "AllocatedSets"));
    }

    /// <summary>Shared pages cross capacity, then old generations retire without an unbounded table history.</summary>
    [Trait("Execution", "Gpu")]
    [Trait("GpuBackend", "Vulkan")]
    [DrawingGpuFact]
    public void SharedPagesCrossCapacityAndReclaimOldGenerations()
    {
        using var scene = new Scene();
        using IGraphicsCommandBuffer commands = scene.Device.CreateCommandBuffer(new());
        scene.BeginTarget(commands);
        IRenderEncoder render = scene.BeginPass(commands, clear: true);
        for (int i = 0; i < 70; i++)
        {
            scene.Table.WriteTexture(0, scene.Views[i % 2]);
            scene.Draw(render, 0, scene.Table, scene.Pipeline);
        }

        scene.Draw(render, 5, scene.TableB, scene.PipelineB);
        render.End();
        commands.Finish();
        Assert.Equal(71, Counter(scene, "AllocatedSets"));
        Assert.Equal(3, Counter(scene, "CreatedPools"));
        Assert.Equal(71, Counter(scene, "LiveSets"));
        scene.Table.Dispose();
        scene.TableB.Dispose();
        Assert.Equal(71, Counter(scene, "LiveSets"));
        commands.Dispose();
        Assert.Equal(0, Counter(scene, "LiveSets"));
        Assert.Equal(0, Counter(scene, "PoolCount"));
        Assert.Equal(71, Counter(scene, "FreedSets"));
    }

    /// <summary>Device destruction closes shared pools; delayed table release must not call a dead device.</summary>
    [Trait("Execution", "Gpu")]
    [Trait("GpuBackend", "Vulkan")]
    [DrawingGpuFact]
    public void TableCacheReleaseAfterDeviceDestructionIsManagedOnly()
    {
        using var scene = new Scene();
        using IGraphicsCommandBuffer commands = scene.Device.CreateCommandBuffer(new());
        scene.BeginTarget(commands);
        IRenderEncoder render = scene.BeginPass(commands, clear: true);
        scene.Draw(render, 0, scene.Table, scene.Pipeline);
        render.End();
        commands.Finish();
        commands.Dispose();
        Assert.Equal(1, Counter(scene, "LiveSets"));
        scene.DisposeKeepingTables();
        scene.Table.Dispose();
        scene.TableB.Dispose();
        Assert.Equal(0, Counter(scene, "PoolCount"));
    }
}
