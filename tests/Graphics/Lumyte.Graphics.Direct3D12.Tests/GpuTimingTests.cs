using System.Text.Json;
using Lumyte.Graphics.Abstractions;
using Xunit;

namespace Lumyte.Graphics.Direct3D12.Tests;

/// <summary>Checks timestamp readback only after completion without changing transfer results.</summary>
[Collection("D3D12 GPU timing")]
[Trait("Execution", "Integration")]
public sealed class GpuTimingTests
{
    /// <summary>Repeated completion waits emit one finite timestamp and disabled capture emits none.</summary>
    /// <returns>The real-device timestamp and byte comparison.</returns>
    [AgilityFact]
    [Trait("Execution", "Gpu")]
    public async Task CapturePreservesTransfersAndRecordsOnceAsync()
    {
        string path = Path.Combine(Path.GetTempPath(), $"lumyte-d3d12-timing-{Guid.NewGuid():N}.jsonl");
        string? previous = Environment.GetEnvironmentVariable("LUMYTE_DIRECT3D12_GPU_TIMINGS");
        try
        {
            using var device = Direct3D12Device.Create(new() { EnableDebugLayer = true });
            using IGraphicsBuffer<byte> upload = device.CreateBuffer<byte>(new() { Count = 256, Usage = BufferUsage.CopySource, Memory = MemoryPreference.Upload });
            using IGraphicsBuffer<byte> readback = device.CreateBuffer<byte>(new() { Count = 256, Usage = BufferUsage.CopyDestination, Memory = MemoryPreference.Readback });
            byte[] expected = Enumerable.Range(0, 256).Select(index => (byte)index).ToArray();
            await upload.MapAsync();
            upload.CopyFrom(expected);
            upload.Unmap();
            for (int round = 0; round < 2; round++)
            {
                Environment.SetEnvironmentVariable("LUMYTE_DIRECT3D12_GPU_TIMINGS", round == 0 ? path : null);
                using IGraphicsCommandBuffer commands = device.CreateCommandBuffer(new());
                commands.CopyBuffer(upload.SliceElements(0, 256), readback.SliceElements(0, 256));
                commands.Finish();
                using IGraphicsSubmission submission = device.Queue.Submit([commands]);
                await submission.WaitAsync();
                await submission.WaitAsync();
                await readback.MapAsync();
                byte[] actual = new byte[256];
                readback.CopyTo(actual);
                readback.Unmap();
                Assert.Equal(expected, actual);
                string line = Assert.Single(await File.ReadAllLinesAsync(path));
                using var json = JsonDocument.Parse(line);
                double milliseconds = json.RootElement.GetProperty("totalMilliseconds").GetDouble();
                Assert.True(double.IsFinite(milliseconds) && milliseconds >= 0);
                Assert.Equal("whole-command-buffer", json.RootElement.GetProperty("scope").GetString());
            }
        }
        finally
        {
            Environment.SetEnvironmentVariable("LUMYTE_DIRECT3D12_GPU_TIMINGS", previous);
            File.Delete(path);
        }
    }
}
