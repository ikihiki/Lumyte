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

## 2. 読み込みと更新を試す

[ローカルの実行例](README.md#手元での実行と検証)は画像の代わりに小さな JSON を使います。次のコマンドで同じ入力を二つの用途に変換し、ファイルの変更、再取得、解放を確認できます。PNG のデコーダーを実行する例ではありません。

```sh
dotnet run --project samples/Lumyte.Documentation.Runner -c Release -- --id features/resources/README.md#public-api
```

元データを更新しても、使用中の描画が途中から別の世代を参照しないようにします。論理的な参照は持ち続け、描画に使う世代を取得し、その世代の使用が終わってから返します。

## 3. 描画する

デコード済みの画素を GPU テクスチャに転送して、[2D の画像描画](../graphics/rendering.md)または [UI の Image](../ui/components/image.md) に渡します。画面が空なら、元ファイル、変換後の幅と高さ、テクスチャの寿命、描画先のサイズの順に調べます。

[ファイルと世代管理の API](../../../src/Core/Lumyte.Resources/README.md) ／ [GPU 資源の登録](../../../src/Graphics/Lumyte.Resources.Graphics/README.md) ／ [2D レンダラーの取得](../../../src/Graphics/Lumyte.Resources.Graphics.Drawing2D/README.md)
