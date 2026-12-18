using System.Buffers.Binary;

namespace Lumyte.Documentation.Examples;

// Short original, low-amplitude sounds; no downloads or automatic playback.
internal static class LessonSounds
{
    internal const int Rate = 48000;

    internal static float[] Coin() => Notes(120, 660, 990, 1320);

    internal static float[] Melody() => Notes(500, 262, 330, 392, 494, 440, 392, 330, 294);

    internal static float[] Bass() => Notes(500, 131, 196, 165, 196, 220, 196, 165, 147);

    internal static float[] Notes(int milliseconds, params int[] frequencies)
    {
        int frames = Rate * milliseconds / 1000;
        float[] samples = new float[frames * frequencies.Length];
        for (int i = 0; i < samples.Length; i++)
        {
            int frame = i % frames;
            double phase = Math.Tau * frequencies[i / frames] * frame / Rate;
            double attack = Math.Min(1, frame / 240.0);
            double decay = (frames - 1 - frame) / (double)frames;
            samples[i] = (float)(0.09 * attack * decay * Math.Sin(phase));
        }

        return samples;
    }

    internal static byte[] CoinWave()
    {
        float[] samples = Coin();
        byte[] bytes = new byte[44 + (samples.Length * 2)];
        "RIFF"u8.CopyTo(bytes);
        BinaryPrimitives.WriteInt32LittleEndian(bytes.AsSpan(4), bytes.Length - 8);
        "WAVEfmt "u8.CopyTo(bytes.AsSpan(8));
        BinaryPrimitives.WriteInt32LittleEndian(bytes.AsSpan(16), 16);
        BinaryPrimitives.WriteInt16LittleEndian(bytes.AsSpan(20), 1);
        BinaryPrimitives.WriteInt16LittleEndian(bytes.AsSpan(22), 1);
        BinaryPrimitives.WriteInt32LittleEndian(bytes.AsSpan(24), Rate);
        BinaryPrimitives.WriteInt32LittleEndian(bytes.AsSpan(28), Rate * 2);
        BinaryPrimitives.WriteInt16LittleEndian(bytes.AsSpan(32), 2);
        BinaryPrimitives.WriteInt16LittleEndian(bytes.AsSpan(34), 16);
        "data"u8.CopyTo(bytes.AsSpan(36));
        BinaryPrimitives.WriteInt32LittleEndian(bytes.AsSpan(40), bytes.Length - 44);
        for (int i = 0; i < samples.Length; i++)
        {
            BinaryPrimitives.WriteInt16LittleEndian(bytes.AsSpan(44 + (2 * i)), (short)(samples[i] * short.MaxValue));
        }

        return bytes;
    }
}
