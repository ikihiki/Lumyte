# Audio：共有する再生契約

このページはバックエンドの実装者向けです。共通の検証コードと型定義をこの文書からコンパイルし、各実行例から呼び出します。

使い方から読む場合：[効果音を鳴らす](browser.md) ／ [OpenAL を試す](openal.md)

## バックエンドを変えても同じこと

[再生モード](lessons/transport.md)、[位置の単位](lessons/seek.md)、[音量の掛け算](lessons/mixer.md)、[Voice から先に解放する順序](lessons/clips.md) は共通です。Device の生成、再生許可、利用できるドライバーは異なります。

`AudioExercise.Run` には異なる 2 台の Device を渡します。これはステレオの左右ではなく、別の Device の Clip を誤って借用できないことを確かめるためです。

## 手元での実行と検証

## AudioExercise

## 実行環境と操作

`AudioExercise` は共通インターフェースだけで実バックエンドの状態・引数・所有権・voice 上限を検証します。OpenAL と Browser の実行サンプルから同じ処理を呼びます。

## 実行コード

<!-- lumyte:declarations -->
```csharp
using Lumyte.Audio.Abstractions;

namespace Lumyte.Audio.Samples;

/// <summary>Exercises real backend objects through their common interfaces.</summary>
public static class AudioExercise
{
    /// <summary>Checks state, ownership, validation, and live-child disposal.</summary>
    /// <param name="device">The device under test, with a voice limit of two.</param>
    /// <param name="other">A distinct device of the same backend.</param>
    public static void Run(IAudioDevice device, IAudioDevice other)
    {
        Equal(device.OutputState != AudioOutputState.Unavailable, "Available output");
        using (var cancelled = new CancellationTokenSource())
        {
            cancelled.Cancel();
            Reject<OperationCanceledException>(() => device.ResumeOutputAsync(cancelled.Token));
        }

        var format = new AudioFormat(48000, 1);
        Reject<ArgumentException>(() => device.CreateClip(default, [0]));
        Reject<ArgumentException>(() => device.CreateClip(format, [float.NaN]));
        Reject<ArgumentException>(() => device.CreateClip(new(48000, 2), [0]));
        Reject<ArgumentException>(() => device.CreateClip(format, []));
        Reject<ArgumentOutOfRangeException>(() => device.SetBusGain(AudioBus.Master, float.PositiveInfinity));
        using IAudioClip clip = device.CreateClip(format, Tone(48000));
        Equal(clip.FrameCount == 48000, "Frame count");
        Reject<InvalidOperationException>(device.Dispose);
        Reject<ArgumentException>(() => other.CreateVoice(clip));
        Reject<ArgumentOutOfRangeException>(() => device.CreateVoice(clip, AudioBus.Master));
        using IAudioVoice voice = device.CreateVoice(clip);
        Reject<InvalidOperationException>(clip.Dispose);
        using (IAudioVoice second = device.CreateVoice(clip, AudioBus.Music))
        {
            Reject<InvalidOperationException>(() => device.CreateVoice(clip));
            voice.Gain = 0.75f;
            device.SetBusGain(AudioBus.Master, 0.8f);
            device.SetBusGain(AudioBus.Effects, 0.5f);
            voice.Loop = true;
            Equal(voice.Loop && voice.Gain == 0.75f, "Properties");
            Reject<ArgumentOutOfRangeException>(() => voice.Gain = -1);
            voice.Play();
            Equal(voice.State == AudioPlaybackState.Stopped, "State is a snapshot");
            device.Update();
            Equal(voice.State == AudioPlaybackState.Playing, "Play");
            voice.Play();
            voice.Pause();
            device.Update();
            Equal(voice.State == AudioPlaybackState.Paused, "Pause");
            voice.Play();
            device.Update();
            Equal(voice.State == AudioPlaybackState.Playing, "Resume");
            voice.Stop();
            device.Update();
            Equal(voice.State == AudioPlaybackState.Stopped, "Stop");
            voice.Play();
            voice.Stop();
            voice.Play();
            device.Update();
            Equal(voice.State == AudioPlaybackState.Playing, "Ordered restart");
        }

        voice.Dispose();
        voice.Dispose();
        Reject<ObjectDisposedException>(voice.Play);
        clip.Dispose();
        Reject<ObjectDisposedException>(() => device.CreateVoice(clip));
    }

    /// <summary>Creates one-channel finite PCM for sample playback.</summary>
    /// <param name="frames">Positive number of frames at 48 kHz.</param>
    /// <returns>The PCM samples.</returns>
    public static float[] Tone(int frames)
    {
        float[] samples = new float[frames];
        for (int i = 0; i < frames; i++)
        {
            samples[i] = 0.1f * MathF.Sin(2 * MathF.PI * 440 * i / 48000);
        }

        return samples;
    }

    /// <summary>Asserts a condition for executable sample verification.</summary>
    /// <param name="condition">Expected true condition.</param>
    /// <param name="message">Failure description.</param>
    public static void Equal(bool condition, string message)
    {
        if (!condition)
        {
            throw new InvalidOperationException(message);
        }
    }

    private static void Reject<T>(Action action)
        where T : Exception
    {
        try
        {
            action();
        }
        catch (T)
        {
            return;
        }

        throw new InvalidOperationException($"Expected {typeof(T).Name}.");
    }
}
```
