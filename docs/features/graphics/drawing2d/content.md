# 描画記録を再利用する（Replay・DrawContent・DrawContentInstances）

カメラのアイコンを一度だけ記録し、位置を変えて 4 個並べます。完成した画像を拡大するのではなく、矩形や円を描く命令をまとめて再利用します。

## Playground

左から順に、1 個目は `Replay`、2 個目は `DrawContent`、残りの 2 個は `DrawContentInstances` です。`iconGap` で中心同士の間隔を調節します。`stagger` をオンにするか、プレビューをクリックすると、最後の 2 個だけが上下にずれます。

<!-- lumyte:example id=content kind=drawing2d -->
```csharp
using System.Numerics;
using Lumyte.Graphics.Drawing2D;
using Lumyte.Mathematics.Colors;

int iconGap = 72;
bool stagger = false;

var icon = new Canvas2D();
icon.Begin();
icon.FillRoundedRect(new Rect2D(-23, -17, 46, 34), 7, SRgba<float>.SkyBlue);
icon.FillCircle(Vector2.Zero, 12, SRgba<float>.White);
icon.FillCircle(Vector2.Zero, 8, new SRgba<float>(0.05f, 0.12f, 0.2f, 1));
icon.FillCircle(new Vector2(16, -10), 3, SRgba<float>.Orange);
var camera = icon.End();

void Draw(Canvas2D canvas)
{
    canvas.FillRect(new Rect2D(0, 0, 320, 180), new SRgba<float>(0.05f, 0.12f, 0.2f, 1));
    canvas.Save();
    canvas.Translate(new Vector2(160 - 1.5f * iconGap, 90));
    canvas.Replay(camera);
    canvas.Restore();

    canvas.DrawContent(camera, Matrix3x2.CreateTranslation(160 - 0.5f * iconGap, 90));

    float shift = stagger ? 26 : 0;
    DrawingContentInstance2D[] copies = [
        new(camera, Matrix3x2.CreateTranslation(160 + 0.5f * iconGap, 90 - shift)),
        new(camera, Matrix3x2.CreateTranslation(160 + 1.5f * iconGap, 90 + shift))
    ];
    canvas.DrawContentInstances(copies);
}

int revision = 0;
return new DrawingExample2D(
    record: Draw,
    snapshot: () => new DrawingExampleState(new Vector2(160 + 1.5f * iconGap, stagger ? 116 : 90), SRgba<float>.SkyBlue, revision),
    click: () => { stagger = !stagger; revision++; },
    caption: () => $"間隔 {iconGap} ・ {(stagger ? "段違い" : "横一列")}");
```

<!-- lumyte:verify -->
```csharp
if (example.Record().Count != 7 || example.Snapshot.Position != new Vector2(268, 90)) throw new InvalidOperationException("Four cameras");
example.Click();
if (example.Record().Count != 7 || example.Snapshot.Position.Y != 116) throw new InvalidOperationException("Staggered cameras");
```

## 部品を記録する（Begin・End・Cancel）

「プレビュー全体」に切り替えると、`camera` を作る部分も読めます。アイコン専用の `Canvas2D` を用意し、レンズの中心を原点にしておくと、配置先に中心の座標をそのまま渡せます。

- `Begin()`：新しい記録を開始します。変換は単位行列で、クリップによる制限はありません。記録中の同じキャンバスで再び呼ぶことはできません。
- `End()`：記録を終え、変更できない `DrawList2D` を返します。`Save` と `Restore` の対応が取れていないと完了できません。ここではまだ GPU に送信しません。
- `Cancel()`：記録中の命令と状態をすべて破棄します。途中で作成に失敗した場合などに使い、やり直すときは改めて `Begin()` を呼びます。

## 1 個置く（Replay・DrawContent）

`Replay(camera)` は、アイコンの各命令を現在の変換とクリップの下で親の記録に追加します。`Replay` 自体は親の状態を変えません。例の `Restore` は直前の `Translate` を戻すためです。

`DrawContent(camera, transform)` は子の記録を参照する命令を 1 個追加します。`transform` は子の座標を親の座標に移す行列です。親の変換とクリップも適用されます。配置を変えないなら `DrawContent(camera)` と書けます。

## 複数を順に置く（DrawContentInstances）

`DrawingContentInstance2D` に子の記録と配置行列を組にして渡します。配列の順に描くので、重なれば後の要素が手前です。呼び出し時に配置をコピーするため、その後で配列を書き換えても記録済みの位置は変わりません。

この例の親の `Count` は **7** です。背景が 1、`Replay` が 4、単独の参照が 1、2 個分の配置をまとめた参照が 1 です。これは直接記録した命令の数で、GPU の描画回数ではありません。

## 使い回すときの注意

画像を含む命令を再利用しても、画素まではコピーされません。借りているテクスチャなどは、最後に使う GPU 処理が終わるまで保持します。

[変換の順序](transform.md) ／ [画像を切り出す](image.md) ／ [ID で登録して使う](packets.md)
