# GPU 描画の流れ

[青い矩形を動かす](drawing2d/shapes.md#example-rectangle)例で、ポインターを移動してください。矩形の位置を変えるだけなら、`Canvas2D` の `FillRect` で十分です。ここでは、記録した矩形が画面に届くまでの **1 フレーム** を追います。

## 1. 描画先を二つに分ける

[ブラウザーの描画処理](../../../samples/Lumyte.Documentation.Runner/Host/Browser/Drawing2D/Program.cs)の `DrawAsync` では、矩形をいきなり画面に描きません。まず画像を 1 枚作り、それを読み取って表示用の画像に描きます。ひとまとまりの描画を「パス」と呼びます。

```text
ポインター移動 → Record() → DrawList2D（矩形の位置と色）
                              ↓ PrepareAsync → prepared.Record(commands)
2D の描画パス     → 中間画像に書く（ColorAttachment）
                              ↓ バリア
表示用の描画パス  → 中間画像を読む（Sampled）→ 画面用の画像に書く
                                                ↓ Present 状態へ
                              Finish → Submit → frame.Present()
```

`DrawList2D` は図形の記録、`commands` は GPU に渡す命令の記録です。どちらも作っただけでは表示されません。

## 2. 書いた画像を次のパスで読む

画像データを置くのが **テクスチャ**、その中のどの部分を使うかを選ぶのが **ビュー** です。中間画像は作成時に `TextureUsage.RenderAttachment | TextureUsage.Sampled` として、描画先と読み取り元の両方に使えるようにします。

その上で、2D 描画の直後に[バリア](../../../src/Graphics/Lumyte.Graphics.Abstractions/TextureBarrierDesc.cs)を記録します。次は中間画像を `target` とした抜粋です。

```csharp
commands.Barrier(new TextureBarrierDesc
{
    Texture = target,
    Range = new(0, 1, 0, 1),
    BeforeState = TextureState.ColorAttachment,
    AfterState = TextureState.Sampled,
    Before = new(PipelineStage.ColorOutput, ResourceAccess.ColorWrite),
    After = new(PipelineStage.FragmentShader, ResourceAccess.ShaderRead),
});
```

`Range` は先頭の縮小段階（mip）と先頭のレイヤーを一つずつ選びます。`Usage` は許可する用途、`Before` と `After` は「色を書いた後にシェーダーが読む」という順序です。バリアのたびに CPU が待つ必要はありません。

## 3. 送信と解放を分ける

1. `render.End()` で描画パスを閉じます。画面用の画像を `TextureState.Present` にして、[コマンドバッファ](../../../src/Graphics/Lumyte.Graphics.Abstractions/IGraphicsCommandBuffer.cs)の `Finish()` で記録を終えます。
2. `device.Queue.Submit([commands])` で一度だけ送信し、`frame.Present()` で表示を依頼します。取得や表示にセマフォが必要な場合は、[SurfaceExercise](contracts.md#surfaceexercise)のように取得完了を送信側が待ち、描画完了を表示側が待つように指定します。
3. [`submission.WaitAsync()`](../../../src/Graphics/Lumyte.Graphics.Abstractions/IGraphicsSubmission.cs) で GPU の処理完了を、[`frame.WaitForReleaseAsync()`](../../../src/Graphics/Lumyte.Graphics.Abstractions/IGraphicsSurfaceFrame.cs) で画面用の画像の返却を確認します。前者だけでは返却を、後者だけでは GPU の完了を確認できません。

最後の使用が終わるまで、命令と、そこから参照する画像・ビュー・引数の登録を保持します。自分で作ったビューを先に解放し、借りた `frame.Texture` は直接解放せず `frame` を解放します。

## 4. 画面が出ないときはコピーとクリアを試す

WebGPU の実行例 [`features/graphics/browser.md#workflow`](browser.md)で `Command checks passed` を探します。手元でコピーとクリアの検証だけを試す場合は、[Vulkan と wgpu の実行例](native.md)を使います。リポジトリのルートから、実行 ID の後ろにバックエンドと検証名を指定します。

```sh
dotnet run --project samples/Lumyte.Documentation.Runner -c Release -- --id features/graphics/native.md#workflow wgpu commands
```

[CommandExercise](contracts.md#commandexercise) は、`11, 22, …, 88` の 8 要素を GPU に送り、`SliceElements(2, 4)` で選んだ `33, 44, 55, 66` が CPU に戻ることを照合します。ウィンドウは開きません。

- **デバイスを作れない**：`commands` を `caps` に替え、選んだバックエンドが起動するか確認します。画像の大きさは [`MaxTextureDimension2D`](../../../src/Graphics/Lumyte.Graphics.Abstractions/DeviceCaps.cs) と比べます。
- **コピーは通るが表示されない**：画面用の画像を取得できたか、`Present` の戻り値は何かを確認します。Windows では [Direct3D 12 の `warp window`](direct3d12.md) で表示だけを試せます。
- **2 枚目から崩れる**：中間画像を再利用するなら、前回の `Sampled` から `ColorAttachment` に戻すバリアと、使用中の資源の上書きを調べます。[検証用デバイス](../../../src/Graphics/Lumyte.Graphics.Validation/README.md)を使う場合は、子資源もそこから作ります。

## チャレンジ：待機を取り消したら？

`Submit` の直後に `submission.WaitAsync(token)` がキャンセルされました。送信用のバッファをすぐ書き換えてよいでしょうか。

<!-- docs:hint -->

キャンセルしたのは、GPU の仕事と CPU の待機のどちらでしょうか。

<!-- docs:answer -->

まだ書き換えられません。同じ `submission` に対して改めて `await submission.WaitAsync()` で完了を確認してから再利用します。再送信は不要です。`Dispose` も完了待ちの代わりにはなりません。

<!-- docs:end -->

次へ：[複数のパスを RenderGraph でつなぐ](render-graph.md) ／ [シェーダーと描画状態で色を変える](shaders.md)

[バッファとテクスチャ](../../../src/Graphics/Lumyte.Graphics.Abstractions/README.md) ／ [デバイスロストからの復旧](../../../src/Graphics/Lumyte.Graphics.Hosting/README.md) ／ [共通契約の検証コード](contracts.md)
