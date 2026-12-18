# 2Dの基本図形

**形や色を変えてみたい**なら、[描画命令の一覧](#描画-playground)から [FillRect](rect.md) や [FillCircle](paint.md) を選びます。[文字](../text-browser.md)、[SVG](svg.md)、[地図](map.md)も同じキャンバスに描けます。

ここでは、**入力を受け取って次の絵を変える**ところまで試します。WebGPU に対応したブラウザーで「実行」を押してください。[対応機能を調べる](../browser.md)こともできます。

## キャンバスに命令を記録する

`Canvas2D` は画面そのものではなく、描画命令を順番に記録する場所です。後から描いた図形は前の図形の上に重なります。

1. `Begin()` で新しい記録を始めます。原点は左上、右が X の正方向、下が Y の正方向です。
2. `FillRect` などの命令で、今の位置や色を記録します。
3. `End()` で記録を閉じ、`DrawList2D` を受け取ります。記録を途中で捨てたいときは、`End()` の代わりに `Cancel()` を呼びます。

見本では実行環境が `Begin()` と `End()`、[GPU への送信](../gpu.md)を担当します。次の 2 例の `record` と、各 Playground の「描画のみ」は手順 2 に相当します。

## ポインターに追従する矩形

描画領域でポインターを動かすと、青い矩形が追従します。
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

ポインターを (120, 80) に動かすと、矩形の**左上**がそこに移ります。中心を合わせたい場合は幅と高さの半分、つまり (50, 30) を引きます。

`pointerMove` は変数 `position` を更新します。前の `DrawList2D` は書き換わりません。次に `record` が呼ばれたとき、新しい位置で命令が記録されます。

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

描画領域をクリック／タップするか、領域にフォーカスしてEnterを押すと、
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

今度は円の**中心**を固定し、クリックするたびに色だけを変えます。1 回で赤、2 回で橙色に戻ります。矩形も動かしてから円だけをリセットしてみましょう。矩形の位置は変わりません。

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

命令名から選べます。見本の設定を変えると、その値が C# にも反映されます。読み方が分からないときは、まず [FillRect](rect.md) で幅だけを動かしてみましょう。

### 基本図形とパス

- [FillRect](rect.md) — 矩形を塗る
- [FillRoundedRect](rounded-rect.md) — 角を丸める
- [FillCircle](paint.md) — 円の半径と色を変える
- [DrawLine](line.md) — 始点と終点を決めて線を引く
- [StrokePath](strokes.md) — 線の幅・端・接合を比べる
- [QuadraticTo・CubicTo](curves.md) — 制御点で曲がり方を変える
- [FillPath](paths.md) — 塗り規則で穴を開ける
- [DrawMesh](mesh.md) — 三角形の頂点と濃さを変える

### 変換と塗り

- [Translate・Rotate・Scale](transform.md) — 原点を移して回転・拡大する
- [ClipRect](clip.md) — 矩形の窓から風景をのぞく
- [ClipPath・ClipPathUnion](clip-path.md) — 複数の窓を一つの範囲にする
- [LinearGradient・RadialGradient](gradients.md) — 色の位置と繰り返しを変える
- [DrawPaintGraph](layers.md) — 重なりの色と不透明度を比べる

### 画像と描画の再利用

- [DrawImage](image.md) — 画像の一部を切り出して配置する
- [DrawCoverageMask](mask.md) — 濃淡を使って塗りを見せる
- [DrawDistanceField](distance-field.md) — 輪郭までの距離から描く
- [Replay・DrawContent](content.md) — 一度記録した絵を並べる
- [DrawPacket](packets.md) — 絵を登録し、準備の単位を決める

### SVG と地図

- [SVG を 2D で描く](svg.md) — アイコンの倍率と回転角度を変える
- [2D で地図を描く](map.md) — 水域・建物の色と道路の幅や縁取りを変える

この 2 例と [UI の MapView](../../ui/map-view.md) は WebGPU がなくても操作できます。

### 文字

[文字システム](../text-browser.md) ／ [DrawText](text.md) ／ [DrawTextRun](text-run.md) ／ [DrawGlyphRun](text-glyphs.md)

## 実行と検証の境界

実行例はそれぞれの状態とキャンバスを持ち、同じページ内の .NET Wasm ランタイムと GPU デバイスを共有します。「停止」は対象の描画完了を待って資源を解放します。WebGPU を使う例も、非対応の環境で初期画像と C# を確認できます。

[描画記録と GPU 資源の寿命](../../../../src/Graphics/Lumyte.Graphics.Drawing2D/README.md) ／ [見本の作成と検証](../../../../tools/docs/README.md)
