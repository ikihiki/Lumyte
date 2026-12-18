# 3. ポーズ中もゲーム画面を残す

[コインラン](README.md)は小さいのでフラグ一つで止まります。複数のシーンをまとめて止める場合は、ゲーム本体とポーズメニューを別の `World` にします。`World` は一緒に動く `Scene` のまとまり、`WorldStack` はどの層に何を許すかを決める仕組みです。

## 下の層で止めるものを選ぶ

「メニューを重ねる」を押し、下のゲームで **表示だけが続く** ことを確認します。もう一度押すと再開します。ゲーム画面の再生成は不要です。

<!-- lumyte:example id=pause kind=signals -->
```csharp
using Lumyte.Worlds;

var manager = new WorldManager();
var game = manager.CreateWorld();
var menu = manager.CreateWorld();
manager.Stack.Push(game);
manager.BeginFrame();
preview.Text("ゲームの更新", () => game.ExecutionState.UpdateEnabled ? "進む" : "停止");
preview.Text("ゲームの描画", () => game.ExecutionState.DrawEnabled ? "表示" : "非表示");
preview.Text("ゲームの入力", () => game.ExecutionState.InputEnabled ? "受け取る" : "遮断");
preview.Button("メニューを重ねる / 戻す", () =>
{
    if (manager.Stack.Worlds.Count == 1)
    {
        manager.Stack.Push(menu, new WorldLayerPolicy(
            BlocksUpdateBelow: true, BlocksDrawBelow: false, BlocksInputBelow: true));
    }
    else
    {
        manager.Stack.Pop();
    }

    manager.BeginFrame();
});
```

<!-- lumyte:verify -->
```csharp
preview.Invoke("メニューを重ねる / 戻す");
if (game.ExecutionState != new WorldExecutionState(false, true, false)) throw new InvalidOperationException("Pause failed.");
preview.Invoke("メニューを重ねる / 戻す");
if (game.ExecutionState != new WorldExecutionState(true, true, true) || menu.IsDestroyed) throw new InvalidOperationException("Resume failed.");
```

`Push` と `Pop` は要求です。ここでは 1 回の操作を 1 フレームとみなして `BeginFrame` で確定します。実際のループでは入力収集後に一度だけ確定し、`HandleInput` → 必要な回数の `FixedUpdate` → `Update` → `Draw` と進めます。停止中の時間を再開時にまとめて進めないようにします。

`Pop` は破棄ではありません。もう使わないときは `RequestDestroy` で破棄を要求します。具体的なループは [World と Scene の API](../../../src/Core/Lumyte.Worlds/README.md)、操作できるメニューは [UI のゲームメニュー](../ui/tutorial/game.md)で確認できます。

[完成版に戻る](README.md) ／ [設定を次の起動に残す](../resources/settings.md) ／ [入力を診断する](../diagnostics/README.md)
