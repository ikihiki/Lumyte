# SVG を 2D で描く（SvgDocument2D）

ロゴやアイコンを何通りもの大きさで使うときは、静的な SVG を一度だけ解析し、[2D キャンバス](shapes.md)に描画命令として再生できます。PNG のように[画像を切り出す](image.md)のではなく、拡大した座標系でパスを描きます。

**対象はデスクトップです。** [Lumyte.Graphics.Svg](../../../../src/Graphics/Lumyte.Graphics.Svg/README.md) とネイティブの usvg ライブラリを使います。アニメーション教材でブラウザーが図形を SVG として表示する機能とは別です。

## アイコンを読み込む

次の例では、24 × 24 の枠にオレンジ色の円を置きます。`u8` は文字列を UTF-8 のバイト列として渡すための指定です。ファイルから読む場合は `File.ReadAllBytes("coin.svg")` の結果を同じ `Parse` に渡せます。

```csharp
using System.Numerics;
using Lumyte.Graphics.Drawing2D;
using Lumyte.Graphics.Svg;

SvgDocument2D coin = SvgDocument2D.Parse("""
    <svg xmlns="http://www.w3.org/2000/svg" width="24" height="24" viewBox="0 0 24 24">
      <circle cx="12" cy="12" r="10" fill="#ef961f"/>
    </svg>
    """u8);
```

`coin.Size` は表示枠の幅と高さを論理ピクセルで返します。円の直径は 20 ですが、余白も含む枠は 24 です。位置合わせにはこの違いが効きます。

## 同じ絵を 2 つのサイズで並べる

先ほどの `coin` を使い、左上に原寸、その右に 2 倍で描きます。毎フレーム必要なのは描画の記録で、SVG の再解析は不要です。

```csharp
var canvas = new Canvas2D();
canvas.Begin();
coin.Draw(canvas);
canvas.Save();
canvas.Translate(new Vector2(coin.Size.X + 8, 0));
canvas.Scale(new Vector2(2, 2));
coin.Draw(canvas);
canvas.Restore();
DrawList2D drawing = canvas.End();
```

円の中心は左が (12, 12)、右が (56, 24) です。`Draw` は呼び出し元の変換とクリップを使うので、2 枚目の後で `Restore` すると、後続の文字まで 2 倍になりません。位置と倍率の関係は[座標変換の Playground](transform.md)で試せます。

## 読み込めないとき

- [Parse](../../../../src/Graphics/Lumyte.Graphics.Svg/SvgDocument2D.cs) に渡すのは圧縮していない UTF-8 の SVG です。4 MiB を超えると `ArgumentOutOfRangeException` になります。
- 図形、曲線、グラデーション、クリップなどに対応します。空の入力や、解析時に非対応と判定された内容は `FormatException` になります。
- 外部の画像やフォントは読み込みません。固定ロゴの文字はパスに変換し、ゲーム中に変わる数値は[文字システム](../text-browser.md)で重ねます。

[描画記録の再利用](content.md) ／ [画像とレイヤー](../rendering.md)
