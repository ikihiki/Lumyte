# 音声リソース：Clip を共有し、Voice を使い分ける

タイトルと設定画面で同じ決定音を使うなら、画面を開くたびにファイルを読み直す必要はありません。共有するのは音のデータです。再生位置は画面ごとに持てます。

## 直接作るか、管理を任せるか

- 生成した短い音を一画面だけで使うなら、[Clip と Voice](lessons/clips.md) のように自分で作って解放します。
- ファイルから読み、複数の画面で使い、差し替えにも対応するなら、ResourceManager に Clip を所有させます。Voice は再生する側が作ります。

## 何がどこで作られるか

1. `AudioDecodeStage` が Source から読み取り、[WAVE デコード](lessons/wave.md) で形式と PCM を持つ `AudioPcmData` を作ります。ここまでは CPU の仕事です。
2. `AudioClipStage` が `AudioResourceRuntime` を通じ、音声の所有スレッドで現在の Device に PCM をコピーします。できた `AudioClip` はその Device の世代に属します。
3. 画面は参照を取得し、`Pin()` で使う世代を固定します。固定した Clip から Voice を作り、[ミキサー](lessons/mixer.md) の出力先を選びます。

DI を使う場合は、メモリー管理と `AddAudioResources()` を登録し、音源を返す Source と `AddAudioPipeline()` を同じ Manager に設定します。[登録例と必要なパッケージ](../../../src/Audio/Lumyte.Resources.Audio.DependencyInjection/README.md) を参照してください。

## 画面を開いてから閉じるまで

次は起動済みの Manager を `resources` とした、正常系の順序です。再生開始の完了と、曲が終わる時刻は別です。

```csharp
using var reference = await resources.RetainAsync(new ResourceKey<AudioClip>("sounds/confirm.wav"));
ResourceLease<AudioClip> lease = reference.Pin();
AudioVoice voice = await lease.Value.CreateVoiceAsync(AudioBus.Effects);
await voice.PlayAsync();
// 画面を表示している間、voice と lease の両方を保持する。
await voice.DestroyAsync();
lease.Dispose();
```

`StopAsync` では借用は終わりません。複数の Voice があれば **全ての DestroyAsync が完了してから** Lease を返します。Voice の作成に失敗し借用がなければ Lease を返せますが、破棄に失敗した場合は Voice と Lease を保持して解放を再試行します。Manager 所有の Clip に `DestroyClipAsync` を直接呼んではいけません。

## 同じ名前の音を差し替えたら

新しい世代を公開しても、既に鳴っている Voice は元の Clip のままです。次の発音から切り替えるなら、新しい Lease から Voice を作り直し、前の音が終わってから古い方を解放します。進行中の曲を切り替える場合は [クロスフェード](lessons/crossfade.md) も選択肢です。

関連：[リソースの識別子](../resources/README.md) ／ [Device の復旧](recovery.md) ／ [音声リソースのライフサイクル](../../../src/Audio/Lumyte.Resources.Audio/README.md)
