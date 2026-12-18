using Lumyte.Audio.Abstractions;
using Lumyte.Audio.Execution.Benchmark;
using Lumyte.Audio.OpenAL;
using Lumyte.Audio.OpenAL.Benchmark;
using Lumyte.Execution;
using Xunit;

namespace Lumyte.Audio.Benchmark.Tests;

/// <summary>Category-specific test cases.</summary>
public sealed partial class BackendAndExecutionTests
{
    /// <summary>Checks the retained runtime through the actual OpenAL backend when explicitly enabled.</summary>
    [BenchmarkOpenALFact]
    public void NativeRetainedRuntimeExecutesFiniteWavesAndOrderedCleanup()
    {
        OpenALBenchmarks.RequireNullOutput();
        VerifyRetainedRuntime(new NativeExecutionBenchmarks(), OwnerPlacement.Dedicated);
    }

    /// <summary>Native clips retain public format/frame metadata and independent state for odd pooled frame counts.</summary>
    [BenchmarkOpenALFact]
    public void NativeClipUploadAndControlBodiesHaveRealStateOracles()
    {
        OpenALBenchmarks.RequireNullOutput();
        foreach (int channels in new[] { 1, 2 })
        {
            foreach (int frames in new[] { 501, 16385 })
            {
                using (var device = new OpenALDevice())
                {
                    float[] input = Enumerable.Range(0, frames * channels).Select(i => (i % 7) - 3f).ToArray();
                    using IAudioClip clip = device.CreateClip(new(48000, channels), input);
                    Array.Fill(input, float.NaN);
                    Assert.Equal(frames, clip.FrameCount);
                    Assert.Equal(new AudioFormat(48000, channels), clip.Format);
                    using IAudioVoice voice = device.CreateVoice(clip);
                    voice.Seek(frames / 2);
                    device.Update();
                    Assert.Equal(frames / 2, voice.FramePosition);
                    Assert.Equal(AudioPlaybackState.Stopped, voice.State);
                    Assert.Throws<InvalidOperationException>(clip.Dispose);
                }

                var fixture = new OpenALBenchmarks { Channels = channels, Frames = frames, Voices = 8 };
                fixture.Setup();
                try
                {
                    Assert.Equal(frames, fixture.ClipConvertUploadDispose());
                    Assert.Equal(AudioPlaybackState.Stopped, fixture.VoiceCreateDispose());
                    Assert.Equal(8, fixture.ControlAndRefresh());
                    Assert.Equal(208, fixture.CachedSnapshots());
                }
                finally
                {
                    fixture.Cleanup();
                }
            }
        }
    }
}
