# 画像を読み込んで描画に渡す

アイコンと大きなプレビューに同じ画像を使うとします。ファイルの識別、内容の変換、表示の 3 段階に分けると、どこで失敗したかを調べられます。

## 1. 用途を決める

[用途を切り替える例](README.md)で元のファイル名が同じでも `variant` が異なることを試します。次は識別子を作るだけで、まだファイルを開きません。

```csharp
using Lumyte.Resources;

var id = new ResourceId("images/face.png");
var icon = new ResourceAddress(id, variant: "icon");
var full = new ResourceAddress(id, variant: "full");
```

`icon` という名前だけでは縮小されません。アプリ側で元のバイト列を読み、形式に合うデコーダーで画素に変換し、用途別にサイズを決める処理を登録します。

デコード結果を共有するには、[変換の例](README.md#実行するコード)の `MeshStage` にならい、変換元を選ぶ `GetInput` で `new ResourceAddress(output.Id)` を返します。用途を区別するのは出力を作る `BuildAsync` の中です。`context.Address.Variant` が `"icon"` なら縮小し、`"full"` なら元の寸法を使います。

## 2. 読み込みと更新を試す

[ローカルの実行例](README.md#手元での実行と検証)は画像の代わりに小さな JSON を使います。次のコマンドで同じ入力を二つの用途に変換し、ファイルの変更、再取得、解放を確認できます。PNG のデコーダーを実行する例ではありません。

```sh
dotnet run --project samples/Lumyte.Documentation.Runner -c Release -- --id features/resources/README.md#public-api
```

出力の `Existing lease` は更新前の 3 頂点、`same handle after reload` は更新後の 6 頂点です。画像を差し替えても古い絵のままなら、最初に [`Pin()`](../../../src/Core/Lumyte.Resources/ResourceReference.cs) で取得した世代を使い続けていないか調べます。`ResourceReference` は持ち続け、描画ごとに世代を取得し、使い終えたら返します。

## 3. 描画する

デコード済みの画素を GPU テクスチャに転送して、[2D の画像描画](../graphics/rendering.md)または [UI の Image](../ui/components/image.md) に渡します。画面が空なら、元ファイル、変換後の幅と高さ、テクスチャの寿命、描画先のサイズの順に調べます。

## チャレンジ：高解像度のアイコンでレイアウトをずらさない

[Image の Playground](../ui/components/image.md#playground)で、2 本の線の間に画像の場所を確保する引数を探してください。64 × 64 画素の画像全体を表示し、読み込み前も後も 32 × 32 の領域を使うには、どの寸法を指定しますか。

<!-- docs:hint -->

[`PreparedImage`](../../../src/UI/Lumyte.UI.Media/PreparedImage.cs) の `intrinsicSize` はレイアウトに伝える大きさ、`source` はテクスチャから切り出す範囲です。

<!-- docs:answer -->

待機中は `Image(placeholderSize: new System.Numerics.Vector2(32, 32))`、準備後は `Image(source: new PreparedImage(image, new(32, 32), new(0, 0, 64, 64)))` とします。`image` は準備済みの `Image2D` です。切り出す範囲まで 32 × 32 にすると左上の 4 分の 1 しか映りません。テクスチャは GPU が使い終えるまで保持します。

<!-- docs:end -->

[ファイルと世代管理の API](../../../src/Core/Lumyte.Resources/README.md) ／ [GPU 資源の登録](../../../src/Graphics/Lumyte.Resources.Graphics/README.md) ／ [2D レンダラーの取得](../../../src/Graphics/Lumyte.Resources.Graphics.Drawing2D/README.md)
