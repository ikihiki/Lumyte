# WAVE：ファイルのバイト列を音にする

WAVE の先頭には形式や長さの情報があり、そのまま PCM として再生することはできません。ここではコイン音を含む小さな PCM16 の WAVE をメモリー上で組み立て、実際のデコーダーに通します。

## Playground

「WAVE を再生」を押し、ファイルのバイト数とフレーム数の違いを確認します。通信やファイルの選択は不要です。

<!-- lumyte:example id=wave kind=signals -->
```csharp
using Lumyte.Audio.Abstractions;
using Lumyte.Resources.Audio;

byte[] bytes = LessonSounds.CoinWave();
AudioPcmData pcm = WaveAudioDecoder.Decode(bytes);
var audio = preview.Audio;
audio.Connect(device =>
{
    var clip = audio.Keep(device.CreateClip(pcm.Format, pcm.Samples.Span));
    var voice = audio.Track("PCM16", clip, device.CreateVoice(clip));
    audio.PlayButton("WAVE を再生", voice.Play);
    preview.Button("止める", voice.Stop);
    preview.Text("ファイル", () => bytes.Length + " B");
    preview.Text("形式", () => $"{pcm.Format.SampleRate} Hz / {pcm.Format.Channels} ch");
});
```

<!-- lumyte:verify -->
```csharp
if (pcm.Format != new AudioFormat(48000, 1) || pcm.Samples.Length != 17280 || bytes.Length != 34604) throw new InvalidOperationException("WAVE metadata");
if (Math.Abs(pcm.Samples.Span[400] - LessonSounds.Coin()[400]) > 0.00004f) throw new InvalidOperationException("PCM16");
try { WaveAudioDecoder.Decode(bytes.AsSpan(0, 40)); throw new InvalidOperationException("Truncated"); }
catch (InvalidDataException) { }
```

## 自分のファイルを使うには

デスクトップでは `LessonSounds.CoinWave()` の代わりに、非同期の準備処理で `await File.ReadAllBytesAsync("sounds/coin.wav")` を使います。読み込み・デコードを終えてから Device の所有スレッドで Clip を作ります。

標準の `WaveAudioDecoder` はモノラル／ステレオの PCM 8・16・24・32 bit と IEEE float32 を扱います。MP3 などの圧縮データを拡張子だけ変えても使えません。ファイルと PCM は一括でメモリーに載ります。複数画面で共有するには [リソース経由の読み込み](../resources.md) へ。

## チャレンジ：34,604 バイトの内訳を説明する

<!-- docs:hint -->

この見本は 16 bit のモノラルで、ヘッダーは 44 バイトです。

<!-- docs:answer -->

17,280 × 2 + 44 = 34,604 バイトです。実ファイルには別のチャンクも入り得ます。固定で 44 バイトを飛ばさずデコーダーを使います。

<!-- docs:end -->

次へ：[再生と停止](transport.md) ／ [オーディオの入口](first.md) ／ [音源の C#](../../../../samples/Lumyte.Documentation.Runner/Host/Shared/LessonSounds.cs)
