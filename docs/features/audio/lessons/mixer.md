# ミキサー：BGM と効果音を分ける

曲を小さくしてもコイン音をはっきり残したいときは、音の用途ごとにバスを分けます。Master は両方に効く全体の音量です。

## Playground

「BGM を再生」してから「コイン」を何度か押します。Music だけを 0 にした場合と、Master を 0 にした場合でコイン音がどう変わるか比べてください。

<!-- lumyte:example id=mixer kind=signals -->
```csharp
using Lumyte.Audio.Abstractions;

float[] song = LessonSounds.Melody();
float[] effect = LessonSounds.Coin();
int master = 80;
int music = 50;
int effects = 100;
float Effective(int group) => master / 100f * (group / 100f);
var audio = preview.Audio;
audio.Connect(device =>
{
    var theme = audio.Keep(device.CreateClip(new(48000, 1), song));
    var coin = audio.Keep(device.CreateClip(new(48000, 1), effect));
    var bgm = audio.Track("BGM", theme, device.CreateVoice(theme, AudioBus.Music));
    var se = audio.Track("コイン", coin, device.CreateVoice(coin, AudioBus.Effects));
    bgm.Loop = true;
    audio.Slider(nameof(master), "Master (%)", master, 100, n =>
        device.SetBusGain(AudioBus.Master, (master = n) / 100f));
    audio.Slider(nameof(music), "Music (%)", music, 100, n =>
        device.SetBusGain(AudioBus.Music, (music = n) / 100f));
    audio.Slider(nameof(effects), "Effects (%)", effects, 100, n =>
        device.SetBusGain(AudioBus.Effects, (effects = n) / 100f));
    audio.PlayButton("BGM を再生", bgm.Play);
    audio.PlayButton("コイン", () => { se.Stop(); se.Play(); });
    preview.Button("両方止める", () => { bgm.Stop(); se.Stop(); });
    preview.Text("BGM の実効倍率", () => Effective(music) * bgm.Gain);
    preview.Text("コインの実効倍率", () => Effective(effects) * se.Gain);
});
```

<!-- lumyte:verify -->
```csharp
if (Effective(music) != 0.4f || Effective(effects) != 0.8f || Effective(25) != 0.2f || Effective(0) != 0) throw new InvalidOperationException("Mix");
```

## Voice × 所属バス × Master

バーの `Gain` は Voice 自身の値です。画面下部の実効倍率はバス設定を含めた計算値で、スピーカーの音圧を測定したものではありません。初期値なら BGM は 1 × 0.5 × 0.8 = 0.4、効果音は 1 × 1 × 0.8 = 0.8 です。

`CreateVoice` の省略時は `Effects`。`AudioBus.Master` は出力先として指定できません。`SetBusGain` を使えば、同じグループの Voice へまとめて反映できます。

## チャレンジ：効果音を残して BGM だけを 20% にする

<!-- docs:hint -->

Master は 80% のままです。

<!-- docs:answer -->

Music を 25% にします。Effects を変えないのでコインは 80% のままです。

<!-- docs:end -->

次へ：[重ね鳴らし](overlap.md) ／ [オーディオの入口](first.md) ／ [音源の C#](../../../../samples/Lumyte.Documentation.Runner/Host/Shared/LessonSounds.cs)
