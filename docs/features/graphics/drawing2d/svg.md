# SVG を 2D で描く（SvgDocument2D）

ロゴやアイコンを何通りもの大きさで使うときは、静的な SVG を一度だけ解析し、[2D キャンバス](shapes.md)に描画命令として再生できます。PNG のように[画像を切り出す](image.md)のではなく、拡大した座標系でパスを描きます。

## Playground

左は原寸、右は拡大した同じコインです。右の星の向きに注目し、`degrees` で回転、`iconScale` で倍率を変えてください。絵を押すと 45 度ずつ回ります。`background` で透明な部分も見分けられます。

<!-- lumyte:example id=svg kind=drawing2d -->
```csharp
using System.Numerics;
using Lumyte.Graphics.Drawing2D;
using Lumyte.Graphics.Svg;
using Lumyte.Mathematics.Colors;

float iconScale = 2.5f;
int degrees = 0;
SRgba<float> background = new SRgba<float>(0.05f, 0.12f, 0.2f, 1);

var coin = SvgDocument2D.Parse("""
    <svg xmlns="http://www.w3.org/2000/svg" width="48" height="48" viewBox="0 0 48 48">
      <circle cx="24" cy="24" r="22" fill="#ffb127"/>
      <circle cx="24" cy="24" r="17" fill="#db6714"/>
      <path d="M24 10 L28 19 L38 20 L30 27 L33 37 L24 31 L15 37 L18 27 L10 20 L20 19 Z" fill="#fff3a6"/>
    </svg>
    """u8);

void Draw(Canvas2D canvas)
{
    canvas.FillRect(new Rect2D(0, 0, 320, 180), background);
    canvas.Save();
    canvas.Translate(new Vector2(44, 90) - coin.Size / 2);
    coin.Draw(canvas);
    canvas.Restore();
    canvas.Save();
    canvas.Translate(new Vector2(206, 90));
    canvas.Rotate(degrees * MathF.PI / 180);
    canvas.Scale(new Vector2(iconScale));
    canvas.Translate(-coin.Size / 2);
    coin.Draw(canvas);
    canvas.Restore();
}

int revision = 0;
return new DrawingExample2D(
    record: Draw,
    snapshot: () => new DrawingExampleState(new Vector2(iconScale, degrees), background, revision),
    click: () =>
    {
        degrees = (degrees + 225) % 360 - 180;
        revision++;
    });
```

<!-- lumyte:verify -->
```csharp
if (example.Record().Count < 7) throw new InvalidOperationException("Two SVG drawings");
example.Click();
if (example.Snapshot.Position != new Vector2(2.5f, 45)) throw new InvalidOperationException("SVG rotation");
```

## アイコンを読み込む

`u8` は文字列を UTF-8 のバイト列として渡す指定です。デスクトップでは [Lumyte.Graphics.Svg](../../../../src/Graphics/Lumyte.Graphics.Svg/README.md) とネイティブの usvg を使い、`File.ReadAllBytes("coin.svg")` の結果も同じ `Parse` に渡せます。

教材では Wasm 版の usvg で解析します。C# が記録した単色のパスをブラウザーの Canvas に描くので WebGPU は不要です。SVG の原文をブラウザーの画像として直接表示しているわけではありません。

## 同じ絵を 2 つのサイズで並べる

`coin.Size` は余白を含む 48 × 48 の表示枠です。`Draw` はこの枠の左上を原点にするため、右のコインは枠の半分だけ戻し、中心を軸に拡大・回転してから (206, 90) に置きます。

解析は初回だけです。描くたびに `Save` と `Restore` で変換を囲むと、後続の絵まで回転しません。命令の順序は[座標変換の Playground](transform.md)で試せます。

## 読み込めないとき

- [Parse](../../../../src/Graphics/Lumyte.Graphics.Svg/SvgDocument2D.cs) に渡すのは圧縮していない UTF-8 の SVG です。4 MiB を超えると `ArgumentOutOfRangeException` になります。
- 図形、曲線、グラデーション、クリップなどに対応します。空の入力や、解析時に非対応と判定された内容は `FormatException` になります。
- 外部の画像やフォントは読み込みません。固定ロゴの文字はパスに変換し、ゲーム中に変わる数値は[文字システム](../text-browser.md)で重ねます。

[描画記録の再利用](content.md) ／ [画像とレイヤー](../rendering.md)
