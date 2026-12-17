# シェーダーと描画状態で色を変える

青い背景に、透明度 50% の赤を重ねます。赤と青が混ざるでしょうか。それとも赤になるでしょうか。[2D の色と塗り](drawing2d/paint.md)から一歩進んで、同じシェーダーでも結果が変わる理由を調べます。

## 1. 8 × 8 の描画結果を確かめる

[WebGPU の検証](browser.md)で `Pipeline checks passed` を探します。手元でこの検証だけを試す場合は、[Vulkan と wgpu の実行例](native.md)で `wgpu pipelines` を指定します。

```sh
dotnet run --project samples/Lumyte.Documentation.Runner -c Release -- --id features/graphics/native.md#workflow wgpu pipelines
```

[PipelineExercise](contracts.md#pipelineexercise) は 8 × 8 のテクスチャを青でクリアし、三角形を一つ描き、画素を CPU に読み戻します。ウィンドウではなく、照合結果が表示されます。

```text
Draw(3) → 頂点番号 0、1、2 → 頂点シェーダー：位置と赤（α = 0.5）
                                   ↓ 三角形が覆う範囲を決める
                           フラグメントシェーダー：赤を出力
                                   ↓ ブレンドと書き込みマスク
                           青でクリアした画像の各画素を更新
```

[頂点シェーダー](../../../samples/Lumyte.Documentation.Runner/Assets/graphics-contracts/Shaders/fullscreen-vertex.slang)は番号から `(-1, -1)`、`(3, -1)`、`(-1, 3)` を選びます。表示範囲の外まで頂点を伸ばすので、一つの三角形で全面を覆えます。この例では頂点バッファは不要です。[フラグメントシェーダー](../../../samples/Lumyte.Documentation.Runner/Assets/graphics-contracts/Shaders/color-fragment.slang)は受け取った色をそのまま返します。

## 2. 二つのシェーダーを組み合わせる

サンプルは [`Native.targets`](../../../samples/Lumyte.Documentation.Runner/Native.targets) で Slang のソースごとに名前と段階（`vertex`、`fragment`）を指定します。[ビルド時のコンパイル](../../../src/Graphics/Lumyte.Graphics.Shaders/README.md)で、変換したコードと引数の配置などの情報が `.lshader` として DLL に埋め込まれます。

次は `PipelineExercise` 内で、作成済みの `IGraphicDevice device` に対して行う処理です。`CreateShader` は `device.Caps.ShaderTarget` に合うコードを選びます。

```csharp
var assembly = typeof(PipelineExercise).Assembly;
using var vertex = device.CreateShader(ShaderArtifact.LoadEmbedded(
    assembly, "Lumyte.Shaders.fullscreen-vertex.lshader"));
using var fragment = device.CreateShader(ShaderArtifact.LoadEmbedded(
    assembly, "Lumyte.Shaders.color-fragment.lshader"));
using var pipeline = device.CreateGraphicsPipeline(new()
{
    VertexShader = vertex,
    FragmentShader = fragment,
});
```

この [`IGraphicsPipeline`](../../../src/Graphics/Lumyte.Graphics.Abstractions/IGraphicsPipeline.cs) は描画に使うプログラムです。[RenderGraph](render-graph.md) のようにパス同士をつなぐものではありません。ブレンドを変えるたびにシェーダーを作り直す必要もありません。

## 3. 背景と混ぜるかを選ぶ

`DrawAsync` のブレンドありのケースです。`render` は青でクリアした描画先が一つあるパスの `IRenderEncoder` です。ここでは [`SetDynamicState`](../../../src/Graphics/Lumyte.Graphics.Abstractions/RenderEncoderExtensions.cs) で四つの設定をまとめています。

```csharp
render.SetPipeline(pipeline);
var color = new ColorBlendStateDesc
{
    BlendEnable = true,
    Color = new()
    {
        Source = BlendFactor.SourceAlpha,
        Destination = BlendFactor.OneMinusSourceAlpha,
    },
};
render.SetRenderState(new() { ColorTargets = [color] });
render.SetDynamicState(new Viewport(0, 0, 8, 8, 0, 1), new ScissorRect(0, 0, 8, 8));
render.Draw(3);
render.End();
```

`Viewport` は描画範囲、`ScissorRect` は書き込める矩形です。ブレンド定数とステンシル参照値はここではどちらも 0 です。`End` の後は[送信と完了待ち](gpu.md)までシェーダーとパイプラインを保持します。

`Rgba8Unorm` の場合、同じ赤でも次の違いが出ます。値は 8 ビットに丸めた目安です。

- **ブレンドあり**：RGB は赤 × 0.5 ＋ 青 × 0.5。紫 `(128, 0, 128)` になります。
- **`BlendEnable = false`**：α が 0.5 でも RGB は赤 `(255, 0, 0)` です。
- **`WriteMask = ColorWriteMask.None`**：どの成分も書かず、元の青 `(0, 0, 255)` が残ります。

## 4. 画像を渡す場合と計算だけを行う場合

- **画像を使って描く**：[ShaderBindingExercise](contracts.md#shaderbindingexercise) の `DrawAsync` は、画像のビューとサンプラーを[引数テーブル](../../../src/Graphics/Lumyte.Graphics.Abstractions/IArgumentTable.cs)に登録します。`SetArgumentTable` でそのテーブルを選び、`SetArguments` で材質への参照と個数を渡してから `Draw(3)` を呼びます。画像そのものを毎回引数にコピーする必要はありません。
- **計算だけを行う**：`PipelineExercise` の末尾では `CreateComputePipeline` で計算用のプログラムを作り、`BeginComputePass` → `SetPipeline` → [`Dispatch(2, 3, 1)`](../../../src/Graphics/Lumyte.Graphics.Abstractions/IComputeEncoder.cs) → `End` と進みます。指定するのは画素数ではなく作業グループ数です。この例の[計算シェーダー](../../../samples/Lumyte.Documentation.Runner/Assets/graphics-contracts/Shaders/empty-compute.slang)は中身が空で、起動と完了だけを調べます。

## どこで失敗したかを調べる

- **シェーダーを作れない**：コマンド末尾の `pipelines` を `shaders` に替え、[モジュールの作成](contracts.md#shaderexercise)を確認します。手元のこの起動方法では `slangc` による実行時コンパイルも試します。ブラウザー版は埋め込み済みの成果物を使います。
- **`Draw` が拒否される**：同じデバイスで作ったプログラムか、[描画状態](../../../src/Graphics/Lumyte.Graphics.Abstractions/GraphicsRenderStateDesc.cs)の `ColorTargets` が描画先の数と合うか、動的な設定を済ませたかを確認します。
- **画像や行列を渡すと崩れる**：`pipelines` を `bindings` に替え、引数を使う描画と計算を試します。選んだテーブルに参照先があるか、[C# とシェーダーのデータ配置](../../development/shader-data.md)が一致するかを調べます。

## チャレンジ：左半分だけ赤にするには？

背景は青のまま、左の 4 列だけを紫ではなく赤にします。頂点シェーダーを変えずにできますか。

<!-- docs:hint -->

色の混ぜ方と、書き込みを許す矩形を別々に設定します。

<!-- docs:answer -->

`BlendEnable = false` にして、`Viewport` は 8 × 8 のまま、`new ScissorRect(0, 0, 4, 8)` にします。左の 4 列は赤、右の 4 列はクリア時の青です。共通サンプルでも `scissorWidth` を 4 にして両側を検証しています。

<!-- docs:end -->

[描画命令の API](../../../src/Graphics/Lumyte.Graphics.Abstractions/IRenderEncoder.cs) ／ [深度やインデックスを使う例](contracts.md#advancedcommandexercise) ／ [GPU 描画の流れ](gpu.md)
