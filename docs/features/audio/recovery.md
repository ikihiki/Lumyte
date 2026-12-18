# 音声出力の中断と復旧

バーが止まったら、まず Voice の `State` と Device の `OutputState` を分けて確認します。「曲を止めた」のか「出口を使えない」のかで、再開方法が変わります。

## 使える出口で再生が止まっている

出力が有効なら [Play・Pause・Stop](lessons/transport.md) の状態を調べます。位置が進むのに聞こえない場合は Voice の Gain だけでなく、所属バス・Master・端末の出力先も確認します。

## Suspended：同じ音源を残して再開する

Web Audio の suspended や interrupted は、デバイスを失ったことを意味しません。[ブラウザーの例](browser.md) のように、利用者のクリックから `ResumeOutputAsync` を開始します。許可を待つ間に毎フレーム再実行しないでください。既存の Clip と Voice は保持できます。

## Unavailable：新しい出口で音源を作り直す

失効した Device は元に戻りません。直接 Device を管理しているなら、古い Voice・Clip・Device を順に解放し、新しい Device で作り直します。古い Clip を新しい Device の `CreateVoice` に渡すことはできません。

[Execution](execution.md) と [音声リソース](resources.md) を併用する場合は、次の順をアプリ側で管理します。

1. 新しい再生要求をいったん止め、`await audio.Devices.RecoverAsync(cancellationToken)` で新しい世代を用意します。
2. `await resources.RebuildRuntimeAsync(["Audio"], cancellationToken)` で新しい出口に依存する Clip を再構築します。
3. 新しい Lease から Voice を作り、音量・ループを明示的に設定します。古い Voice を破棄し、その後に古い Lease と Snapshot を返します。
4. `await resources.TrimAsync(cancellationToken)` で古い Clip を解放し、`await audio.Devices.RetireAsync(cancellationToken)` で不要な世代を整理します。後始末が終わるまでホストの更新を続けます。

## 曲の続きから再開するには

失効前に最後に観測できた位置を使います。48 kHz で 96,000 フレームなら 2 秒なので、44.1 kHz の新しい Clip では 88,200 フレームです。新しい曲の長さに収め、[終端とループの条件](lessons/endpoint.md) を決めてから Seek します。観測は更新単位なので、切断直前の厳密な位置までは保証できません。

実際の障害パターンは [世代と解放の結合テスト](../../../tests/Audio/Lumyte.Resources.Audio.IntegrationTests/README.md) を参照してください。教材のリセットは故障の再現ではなく、見本を初期化する操作です。
