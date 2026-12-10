# 2Dの基本図形

このページには、矩形と円の独立した実行例を置きます。
各例は別のプログラムとしてコンパイルされ、変数・Canvas・記録を共有しません。

## 現在の実行範囲

現時点ではCLIでCanvas2Dの描画命令を記録し、命令数と記録の独立性を検証します。
**ページ内の描画ビュー・ポインター操作・GPU描画はまだ実装していません。**
このCPU記録の成功を、表示やピクセルの正しさの証拠にはしません。
将来のサイトでは、下記のIDごとに独立した描画ビューを接続します。

実行にはPython 3.10以上と`global.json`の.NET SDKを使います。
Drawing2Dの製品プロジェクトのビルドには、実行時にGPUを使わなくてもSlangとその依存が必要です。
[開発環境](../../../development-environment.md)を用意し、リポジトリルートで実行してください。

## 矩形を記録する

実行例IDは`rectangle`です。青い矩形を一つ記録します。
同じCanvasで次の記録を始めても、前のDrawListは変わらないことを確認します。

```sh
python3 tools/markdown/run_example.py docs/features/graphics/drawing2d/shapes.md --example rectangle --reference src/Graphics/Lumyte.Graphics.Drawing2D/Lumyte.Graphics.Drawing2D.csproj
```

<!-- lumyte:example id=rectangle -->
```csharp
using Lumyte.Graphics.Drawing2D;
using Lumyte.Mathematics.Colors;

var canvas = new Canvas2D();
canvas.Begin();
canvas.FillRect(new Rect2D(20, 20, 100, 60), SRgba<float>.Blue);
DrawList2D first = canvas.End();

canvas.Begin();
canvas.FillRect(new Rect2D(40, 20, 100, 60), SRgba<float>.Blue);
canvas.FillRect(new Rect2D(160, 20, 100, 60), SRgba<float>.Blue);
DrawList2D next = canvas.End();

if (first.Count != 1 || next.Count != 2 || ReferenceEquals(first, next))
{
    throw new InvalidOperationException("Rectangle recordings must be independent snapshots.");
}

Console.WriteLine("PASS rectangle: one command, then two; the first recording stays unchanged.");
```

## 円を記録する

実行例IDは`circle`です。橙色の円を一つ記録します。
次のフレームを空にしても、前の記録が消えないことを確認します。
矩形の例と同じ変数名を使えますが、実行状態は別です。

```sh
python3 tools/markdown/run_example.py docs/features/graphics/drawing2d/shapes.md --example circle --reference src/Graphics/Lumyte.Graphics.Drawing2D/Lumyte.Graphics.Drawing2D.csproj
```

<!-- lumyte:example id=circle -->
```csharp
using System.Numerics;
using Lumyte.Graphics.Drawing2D;
using Lumyte.Mathematics.Colors;

var canvas = new Canvas2D();
canvas.Begin();
canvas.FillCircle(new Vector2(80, 80), 40, SRgba<float>.Orange);
DrawList2D first = canvas.End();

canvas.Begin();
DrawList2D next = canvas.End();

if (first.Count != 1 || next.Count != 0 || ReferenceEquals(first, next))
{
    throw new InvalidOperationException("Circle recordings must survive the next empty frame.");
}

Console.WriteLine("PASS circle: one command, then an empty frame; the first recording stays unchanged.");
```

## 実行例の境界

- `lumyte:example id=...`は直後のC#ブロックから新しい実行例を始めます。
- その例を説明の途中で分割するときは、続きのブロックに`lumyte:run`を付けます。
- 複数の例を含むページでは`--example`による選択が必須です。
  全ブロックを一つにつなげたり、別の例の変数を共有したりしません。
- GitHubではコードと期待結果をそのまま読めます。現在は実行ボタンや画像を自動生成しません。

描画結果を実際のデバイスへ送る方法は、[Drawing2DのAPIと描画手順](../../../../src/Graphics/Lumyte.Graphics.Drawing2D/README.md)を参照してください。
