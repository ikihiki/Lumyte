# RenderGraph で描画パスをつなぐ

[2D の描画](gpu.md)で、背景はそのまま、プレイヤーだけをぼかしたいとします。「プレイヤーを別の画像に描く → その画像をぼかす → 背景に重ねる」と分ければ、ぼかす処理が背景を読む必要はありません。

RenderGraph には、各パスが **何を読み、何を書き、最後に何を残すか** を伝えます。まずはぼかしの代わりにコピーを使い、途中で画素が変わっていないかを調べます。

## 1. 赤い画像を 1 枚追う

[WebGPU の検証](browser.md)で `Render graph checks passed` を探すか、[Vulkan の実行環境](native.md)で次を実行します。

```sh
dotnet run --project samples/Lumyte.Documentation.Runner -c Release -- --id features/graphics/native.md#workflow vulkan render-graph
```

[RenderGraphExercise](contracts.md#rendergraphexercise) の `CheckTexturesAsync` では、4 × 3 の画像を赤で塗り、別の画像にコピーし、CPU で 12 画素すべてを照合します。画面には表示せず、結果を報告します。

```text
clear    → color（赤）→ copy → copied → readback → result → CPU
dead     → unused（後で読むパスも、出力の指定もない）
```

コンパイルすると、`PassNames` に `clear`、`copy`、`readback` が、`CulledPassNames` に `dead` が残ります。`dead` の記録処理は呼ばれません。登録順にすべて実行するのではなく、必要な出力から依存をたどれるかがポイントです。

## 2. 画像と読み戻し先を用意する

ここからは `copy` と `dead` を省き、`color` を直接読み戻します。以下の断片は `Lumyte.Graphics.Abstractions` を読み込み、`IGraphicDevice device` を受け取る同じ非同期メソッド内で順に使います。

```csharp
using var graph = new Lumyte.Graphics.RenderGraph.RenderGraph(device);
var color = graph.CreateTexture(new()
{
    Width = 4, Height = 3, Format = TextureFormat.Rgba8Unorm,
    Usage = TextureUsage.RenderAttachment | TextureUsage.CopySource,
}, "color");
var layout = device.GetTextureCopyLayout(TextureFormat.Rgba8Unorm);
uint pitch = Math.Max(16u, layout.BytesPerRowAlignment);
var result = graph.CreateBuffer<byte>(new()
{
    Count = pitch * 3, Usage = BufferUsage.CopyDestination,
    Memory = MemoryPreference.Readback,
}, "readback");
```

`color` と `result` は、グラフ内で画像とバッファを識別するハンドルです。RGBA 各 1 バイトで 1 行は 4 × 4 = 16 バイトですが、次の行までの間隔 `pitch` には[デバイスが要求する余白](../../../src/Graphics/Lumyte.Graphics.Abstractions/TextureCopyLayout.cs)が入ることがあります。

## 3. 命令と読み書きを対にする

```csharp
graph.AddPass("clear", context =>
{
    var render = context.Commands.BeginRenderPass(new()
    {
        ColorAttachments = [new()
        {
            View = context.CreateTextureView(color),
            LoadOp = AttachmentLoadOp.Clear, StoreOp = AttachmentStoreOp.Store,
            ClearValue = new(1, 0, 0, 1),
        }],
    });
    render.End();
}).UseTexture(color, TextureState.ColorAttachment,
    new(PipelineStage.ColorOutput, ResourceAccess.ColorWrite));

graph.AddPass("readback", context => context.Commands.CopyTextureToBuffer(
    new() { Texture = context.GetTexture(color), Width = 4, Height = 3 },
    new() { Buffer = context.GetBuffer(result).SliceElements(0, pitch * 3),
            BytesPerRow = pitch, RowsPerImage = 3 }))
    .UseTexture(color, TextureState.CopySource, new(PipelineStage.Copy, ResourceAccess.CopyRead))
    .UseBuffer(result, new(PipelineStage.Copy, ResourceAccess.CopyWrite));
```

`AddPass` の中は記録する命令、[`UseTexture` と `UseBuffer`](../../../src/Graphics/Lumyte.Graphics.RenderGraph/StandaloneRenderGraphPass.cs) はその命令が使う資源の宣言です。`color` への書き込みからコピー元としての読み取りへのバリアは、宣言に基づいてグラフが用意します。パス内では `End` までを記録し、`Finish` や `Submit` は呼びません。

## 4. CPU に返すところまで指定する

```csharp
graph.ExportBuffer(result, new(PipelineStage.Host, ResourceAccess.HostRead));
await using var plan = graph.Compile();
await plan.ExecuteAsync();
var readback = plan.GetBuffer(result);
byte[] pixels = new byte[checked((int)readback.Count)];
await readback.MapAsync();
try
{
    readback.CopyTo(pixels);
}
finally
{
    readback.Unmap();
}
```

[`MarkOutput(result)`](../../../src/Graphics/Lumyte.Graphics.RenderGraph/RenderGraph.cs) は結果を残すだけです。CPU で読むので、ここでは代わりに `ExportBuffer` で最後の用途を指定しました。[`ExecuteAsync`](../../../src/Graphics/Lumyte.Graphics.RenderGraph/CompiledRenderGraph.cs) は送信と GPU 完了待ちまで行います。`pixels` の先頭 4 バイトは `255, 0, 0, 255`、2 行目の先頭は添字 `pitch` です。

- **所有者**：`GetBuffer` の戻り値やパスのビューは計画から借ります。直接解放しません。逆に `ImportTexture` などで渡す画像は呼び出し側の所有です。直前の状態とアクセスを指定し、GPU の使用が終わるまで保持します。
- **再実行**：計画は 1 回用です。次回はその時点の状態で新たに宣言します。共通サンプルでは他の処理と組み合わせられるよう、[`CompileToTemplate` と `Invoke`](../../../src/Graphics/Lumyte.Graphics.RenderGraph/README.md) を経て計画を作っています。

## うまくいかないとき

- **パスが動かない**：`CulledPassNames` に入っていたら、出力指定から手前へ、同じハンドルの読み書きをたどります。
- **ビューの作成で失敗する**：特定のレイヤーだけを描くなら、`UseTexture` と `CreateTextureView` の両方で同じ範囲を選びます。共通サンプルの `CheckTextureLayersAsync` が赤と緑の 2 層を描き分けています。
- **最初の行しか合わない**：画素 `(x, y)` の先頭は `y * pitch + x * 4` です。行末の余白を画素として読みません。

## チャレンジ：コピー先が要らなくなったら？

最初の図で、`readback` のコピー元を `copied` から `color` に変えます。どのパスが消えますか。

<!-- docs:hint -->

コピー命令の `GetTexture` だけでなく、`UseTexture` の宣言も同じ画像に変えます。

<!-- docs:answer -->

`dead` に加え、`copy` も消えます。`result` に必要な経路は `clear → readback` だけです。`copied` も別の処理で必要なら、`MarkOutput(copied)` で結果を残します。

<!-- docs:end -->

次へ：[シェーダーと描画状態](shaders.md) ／ [2D のレイヤー](../../../src/Graphics/Lumyte.Graphics.Drawing2D.RenderGraph/README.md) ／ [画像エフェクト](../../../src/Graphics/Lumyte.Graphics.ImageEffects/README.md) ／ [CPU の処理計画](../pipelines/README.md)
