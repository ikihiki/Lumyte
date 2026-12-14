using Lumyte.Audio.Abstractions;
using Lumyte.Resources.Audio.Benchmark;
using Xunit;

namespace Lumyte.Audio.Benchmark.Tests;

/// <summary>Exact PCM and bounded ownership assertions; no timing or GC thresholds.</summary>
public sealed partial class DecodeAndResourceTests
{
    /// <summary>Only one owner-registering fixture: real DI pipeline copies, publishes and releases clips.</summary>
    /// <returns>The completed owner pipeline check.</returns>
    [Trait("Execution", "Integration")]
    [ResourcePipelineFact]
    public async Task DiClipPipelineHasBalancedColdAndWarmOwnershipAsync()
    {
        var benchmark = new AudioPipelineBenchmarks { Frames = 257 };
        benchmark.Setup();
        try
        {
            Assert.Equal(1, benchmark.Device.Created);
            Assert.Equal(257, await benchmark.WarmClipRetainPinAsync());
            Assert.Equal(257, benchmark.ResidentClipPin());
            Assert.Equal(1, benchmark.Source.Opens);
            Assert.Equal(1, benchmark.Device.Created);
            Assert.Equal(257, await benchmark.ColdDecodeCreateReleaseAsync());
            Assert.Equal(257, await benchmark.ColdDecodeCreateReleaseAsync());
            Assert.Equal(3, benchmark.Source.Opens);
            Assert.Equal(3, benchmark.Device.Created);
            Assert.Equal(2, benchmark.Device.Released);
            double expected = 0;
            for (int i = 0; i < 514; i++)
            {
                expected += (((i % 7) - 3) / 4f) * ((i % 13) + 1);
            }

            Assert.Equal(expected, benchmark.Device.LastChecksum);
        }
        finally
        {
            benchmark.Cleanup();
        }

        Assert.Equal(benchmark.Device.Created, benchmark.Device.Released);
    }

    /// <summary>The CPU control rejects invalid shape, nonfinite input, premature device release and foreign owners.</summary>
    [Trait("Execution", "Integration")]
    [Fact]
    public void CpuStorageControlEnforcesContract()
    {
        var device = new CpuClipDevice();
        Assert.Throws<ArgumentException>(() => device.CreateClip(new(0, 1), new float[] { 0 }));
        Assert.Throws<ArgumentException>(() => device.CreateClip(new(48000, 2), new float[] { 0 }));
        Assert.Throws<ArgumentException>(() => device.CreateClip(new(48000, 1), new float[] { float.NaN }));
        float[] samples = { -0.75f, 0, 0.5f };
        IAudioClip clip = device.CreateClip(new(48000, 1), samples);
        Array.Fill(samples, float.NaN);
        Assert.Equal(3, clip.FrameCount);
        Assert.Equal(0.75, device.LastChecksum);
        Assert.Throws<InvalidOperationException>(device.Dispose);
        Exception? foreignError = null;
        var foreignOwner = new Thread(() =>
        {
            try
            {
                device.Update();
            }
            catch (Exception error)
            {
                foreignError = error;
            }
        });
        foreignOwner.Start();
        foreignOwner.Join();
        Assert.IsType<InvalidOperationException>(foreignError);
        clip.Dispose();
        Assert.Throws<ObjectDisposedException>(clip.Dispose);
        device.Invalidate();
        Assert.Equal(AudioOutputState.Unavailable, device.OutputState);
        Assert.Throws<AudioDeviceUnavailableException>(() => device.CreateClip(new(48000, 1), new float[] { 0 }));
        device.Dispose();
        Assert.Equal(device.Created, device.Released);
    }
}
