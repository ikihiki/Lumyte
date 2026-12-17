# 2Dの基本図形

矩形と円は、それぞれ独立したC#の状態・描画・入力を持ちます。
「実行」を押し、最初の例ではポインターを動かし、次の例では円をクリックします。WebGPU 対応ブラウザーが必要です。[対応機能を調べる](../browser.md)こともできます。

線や色を変えて試す場合は、[8 種類の描画 Playground](#描画-playground) から選べます。

## ポインターに追従する矩形

実行例IDは`rectangle`です。描画領域でポインターを動かすと、青い矩形が追従します。
入力座標は320×180の論理座標です。初期位置は(20, 20)です。

<!-- lumyte:example id=rectangle kind=drawing2d -->
```csharp
using System.Numerics;
using Lumyte.Graphics.Drawing2D;
using Lumyte.Mathematics.Colors;

Vector2 position = new(20, 20);
SRgba<float> color = SRgba<float>.Blue;
int revision = 0;
return new DrawingExample2D(
    record: canvas => canvas.FillRect(new Rect2D(position.X, position.Y, 100, 60), color),
    snapshot: () => new DrawingExampleState(position, color, revision),
    pointerMove: point =>
    {
        position = point;
        revision++;
    });
```

### 操作と期待結果

新しい例を起動して初期位置を確認し、Browser hostと同じ入力入口へ移動を送ります。
移動前の不変記録を保持し、新しい記録と独立していることも検証します。

<!-- lumyte:verify -->
```csharp
if (example.Snapshot.Position != new Vector2(20, 20))
{
    throw new InvalidOperationException("Rectangle initial position must be (20, 20).");
}

DrawList2D first = example.Record();
example.MovePointer(new Vector2(120, 80));
DrawList2D next = example.Record();
if (example.Snapshot.Position != new Vector2(120, 80) || example.Snapshot.Revision != 1
    || first.Count != 1 || next.Count != 1 || ReferenceEquals(first, next))
{
    throw new InvalidOperationException("Rectangle input and immutable recordings diverged.");
}
```

## クリックで色が変わる円

実行例IDは`circle`です。描画領域をクリック／タップするか、領域にフォーカスしてEnterを押すと、
円が橙色と赤色に交互に切り替わります。位置は(80, 80)、半径は40です。
カード上部の「リセット」はこの例だけの状態を作り直します。

<!-- lumyte:example id=circle kind=drawing2d -->
```csharp
using System.Numerics;
using Lumyte.Graphics.Drawing2D;
using Lumyte.Mathematics.Colors;

Vector2 position = new(80, 80);
SRgba<float> color = SRgba<float>.Orange;
int revision = 0;
return new DrawingExample2D(
    record: canvas => canvas.FillCircle(position, 40, color),
    snapshot: () => new DrawingExampleState(position, color, revision),
    click: () =>
    {
        revision++;
        color = revision % 2 == 1 ? SRgba<float>.Red : SRgba<float>.Orange;
    });
```

### 操作と期待結果

初期色、1回のクリック後、2回のクリック後を検証します。
この操作はブラウザーの自由な操作とは分け、新規作成した例に対してだけ実行します。

<!-- lumyte:verify -->
```csharp
if (example.Snapshot.Color != SRgba<float>.Orange)
{
    throw new InvalidOperationException("Circle must start orange.");
}

example.Click();
if (example.Snapshot.Color != SRgba<float>.Red || example.Snapshot.Revision != 1 || example.Record().Count != 1)
{
    throw new InvalidOperationException("Circle must become red after activation.");
}

example.Click();
if (example.Snapshot.Color != SRgba<float>.Orange || example.Snapshot.Revision != 2)
{
    throw new InvalidOperationException("Circle must return to orange after two activations.");
}
```

次へ：[色と大きさ](paint.md) ／ [プレイヤーを動かす](../../game/movement.md) ／ [GPU に送るまで](../gpu.md)

## 描画 Playground

描きたい形から選べます。初期画像は C# の描画結果です。各ページで値を調整し、必要なコードをコピーしてください。

- [色と大きさ](paint.md) — 半径を変えて比較
- [線の太さ・端・角](strokes.md) — 折れ線の形
- [曲線](curves.md) — 制御点と軌道
- [塗り規則](paths.md) — 穴の開いた輪郭
- [グラデーション](gradients.md) — 色の繰り返し
- [回転と拡大](transform.md) — 中心と向き
- [クリップ](clip.md) — 描画範囲
- [合成](layers.md) — 重なりと透明度

## 実行と検証の境界

各「実行」ボタンから専用iframe内の.NET WasmとLumyte WebGPU rendererを起動し、GPUCanvasContextのsurfaceへGPU描画パスで提示します。
CPU readbackやImageDataへのコピーは行いません。
コードはこのMarkdownが正本で、Source Generatorが生成した同じ本体をBrowser hostとxUnitから使います。
WebGPUが利用できない環境では、理由を表示して停止し、JavaScriptの図形描画へ置き換えません。

```sh
dotnet test tests/Tools/Lumyte.Documentation.Tests -c Release
```

- `kind=drawing2d`のブロックは、その例のfactoryを定義します。using以外はメソッド本体となり、DrawingExample2Dを返します。
- `lumyte:verify`は同じ例の検証本体です。生成した`RunAsync`が新規のfactoryを呼び、`example`変数を用意して実行・破棄します。
- Browser hostはfactoryだけを使います。ユーザーが自由に操作しても、期待結果のassertは走りません。
- 各例は独立した状態とcanvasを持ち、同じページのWasmランタイムとGPUデバイスを共有します。「停止」はその例の描画完了を待って資源を解放します。
- CPUテストは入力・状態・記録の契約を検証します。Browserの入力配送や実際の画素は、別のBrowser検証で確認します。
- 製品ビルドには[開発環境](../../../development-environment.md)のSlangとその依存が必要です。

描画資源の準備・送信・GPU完了の扱いは[Drawing2DのAPI](../../../../src/Graphics/Lumyte.Graphics.Drawing2D/README.md)を参照してください。
