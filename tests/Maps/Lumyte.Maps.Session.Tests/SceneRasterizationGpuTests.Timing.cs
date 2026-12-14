using System.Text.Json;
using Lumyte.Graphics.Abstractions;
using Lumyte.Graphics.Direct3D12;
using Xunit;

namespace Lumyte.Maps.Session.Tests;

/// <summary>Checks optional GPU region timing against real command completion.</summary>
public sealed partial class SceneRasterizationGpuTests
{
    /// <summary>Whole-buffer and region timing are nonnegative, partition the same interval and publish once.</summary>
    /// <returns>The completed timestamp assertions.</returns>
    [MapGpuFact(requiresDirect3D12: true)]
    [Trait("Execution", "Gpu")]
    public async Task GpuTimingRegionsPartitionCompletedCommandsAsync()
    {
        await CheckGpuTimingAsync(false);
        await CheckGpuTimingAsync(true);
        await CheckGpuTimingAsync(true, true);
    }

    private static async Task CheckGpuTimingAsync(bool regions, bool overflow = false)
    {
        string path = Path.GetTempFileName();
        string? oldPath = Environment.GetEnvironmentVariable("LUMYTE_DIRECT3D12_GPU_TIMINGS");
        string? oldScopes = Environment.GetEnvironmentVariable("LUMYTE_DIRECT3D12_GPU_SCOPES");
        try
        {
            Environment.SetEnvironmentVariable("LUMYTE_DIRECT3D12_GPU_TIMINGS", path);
            Environment.SetEnvironmentVariable("LUMYTE_DIRECT3D12_GPU_SCOPES", regions ? "1" : null);
            using var device = Direct3D12Device.Create(new() { EnableDebugLayer = true });
            using IGraphicsTexture texture = device.CreateTexture(new() { Width = 4, Height = 4, Format = TextureFormat.Rgba8Unorm, Usage = TextureUsage.RenderAttachment });
            using IGraphicsTextureView view = texture.CreateView();
            using IGraphicsCommandBuffer commands = device.CreateCommandBuffer(new() { Label = "timestamp-test" });
            commands.Barrier(new TextureBarrierDesc { Texture = texture, Range = new(0, 1, 0, 1), BeforeState = TextureState.Undefined, AfterState = TextureState.ColorAttachment, Before = default, After = new(PipelineStage.ColorOutput, ResourceAccess.ColorWrite) });
            IRenderEncoder encoder = commands.BeginRenderPass(new() { Label = "timestamp-test", ColorAttachments = [new() { View = view, LoadOp = AttachmentLoadOp.Clear, StoreOp = AttachmentStoreOp.Store, ClearValue = new(1, 0, 0, 1) }] });
            encoder.End();
            if (overflow)
            {
                for (int index = 0; index < 8200; index++)
                {
                    IComputeEncoder compute = commands.BeginComputePass(new() { Label = "capacity-test" });
                    compute.End();
                }
            }

            commands.Finish();
            using IGraphicsSubmission submission = device.Queue.Submit([commands]);
            await submission.WaitAsync();
            await submission.WaitAsync();
            using var document = JsonDocument.Parse(Assert.Single(File.ReadAllLines(path)));
            JsonElement root = document.RootElement;
            double total = root.GetProperty("totalMilliseconds").GetDouble();
            Assert.True(total >= 0);
            if (overflow)
            {
                Assert.True(root.GetProperty("droppedSections").GetInt32() > 0);
            }
            else
            {
                Assert.Equal(0, root.GetProperty("droppedSections").GetInt32());
            }

            if (regions)
            {
                JsonElement[] sections = root.GetProperty("sections").EnumerateArray().ToArray();
                Assert.Contains(sections, section => section.GetProperty("Name").GetString() == "render:timestamp-test");
                Assert.Contains(sections, section => section.GetProperty("Name").GetString() == "barrier.texture");
                Assert.All(sections, section => Assert.True(section.GetProperty("DurationMilliseconds").GetDouble() >= 0));
                Assert.InRange(Math.Abs(sections.Sum(section => section.GetProperty("DurationMilliseconds").GetDouble()) - total), 0, 0.000001);
            }
            else
            {
                Assert.Equal(JsonValueKind.Null, root.GetProperty("sections").ValueKind);
            }
        }
        finally
        {
            Environment.SetEnvironmentVariable("LUMYTE_DIRECT3D12_GPU_TIMINGS", oldPath);
            Environment.SetEnvironmentVariable("LUMYTE_DIRECT3D12_GPU_SCOPES", oldScopes);
            File.Delete(path);
        }
    }
}
