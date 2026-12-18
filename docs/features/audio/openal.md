# Audio：OpenAL

[ブラウザー版を実行](../../../samples/Lumyte.Documentation.Runner/wwwroot/audio/browser/index.html) ／ [Audio：ブラウザーで再生する](browser.md)

ブラウザー版はWeb Audioで再生、一時停止、ループ、終了を確認します。下のローカル版とは実行環境が異なります。

実際のbackendを使用します。必要なnative library／driverがなければ失敗し、別のbackendへは切り替えません。

## ブラウザーとの違い

[同じコイン音](lessons/first.md) をデスクトップで鳴らす場合、音の出口は Web Audio ではなく `new OpenALDevice(maxVoices: 2)` で用意します。以下は Voice を最大 2 本にした例です。停止中でも解放するまでは 1 本に数えます。

- 生成したスレッドで Clip と Voice を作ります。入力イベントが別スレッドなら直接 Play せず、[Execution](execution.md) で所有スレッドへ渡します。
- `Play()` が戻っても曲は終わっていません。ゲームループで `Update()` を呼び、[終了状態](lessons/endpoint.md) を読みます。
- 終了時は Voice、Clip、Device の順に解放します。音が出ない場合は、まずドライバーと OpenAL Soft のロードを確認します。Web Audio の許可待ちとは異なります。

[バックエンドの設定と制約](../../../src/Audio/Lumyte.Audio.OpenAL/README.md)

## 手元での実行と検証

## 実行環境と操作

OpenAL Soft をインストールし、`mise exec -- dotnet run --project samples/Lumyte.Documentation.Runner -c Release -- --id features/audio/openal.md#workflow` で実行します。生成 PCM の再生と共通契約の検証を行い、成功時に `OpenAL audio contracts passed.` と出力します。

ヘッドレスの Linux では `ALSOFT_DRIVERS=null` を指定できます。null driver も OpenAL の実ライブラリと再生時計を使用しますが、スピーカーへ出力しません。

複数 device の分離、引数検証、voice 上限、参照中の解放拒否、再生・一時停止・再開・停止・ループ・自然終了、所有スレッド以外からの操作拒否を確認します。PCM の取得・デコードは行いません。

## 実行コード

<!-- lumyte:example id=workflow -->
```csharp
using Lumyte.Audio.Abstractions;
using Lumyte.Audio.OpenAL;
using Lumyte.Audio.Samples;

using var device = new OpenALDevice(maxVoices: 2);
using var other = new OpenALDevice(maxVoices: 2);
AudioExercise.Run(device, other);
Task.Run(() =>
{
    try
    {
        device.Update();
    }
    catch (InvalidOperationException)
    {
        return;
    }

    throw new InvalidOperationException("Wrong-thread access was accepted.");
}).GetAwaiter().GetResult();
using IAudioClip clip = device.CreateClip(new(48000, 1), AudioExercise.Tone(4800));
using IAudioVoice voice = device.CreateVoice(clip);
voice.Play();
Thread.Sleep(250);
device.Update();
AudioExercise.Equal(voice.State == AudioPlaybackState.Completed, "Natural completion");
voice.Play();
voice.Loop = true;
Thread.Sleep(250);
device.Update();
AudioExercise.Equal(voice.State == AudioPlaybackState.Playing, "Loop across clip boundary");
voice.Stop();
Console.WriteLine("OpenAL audio contracts passed.");
```
