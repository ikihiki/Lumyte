# UI：宣言的UIと部品ツリー

「保存済みなら完了と表示する」と書きます。「既存のラベルを探して書き換える」処理は書きません。
[保存ボタン](state.md#example-save)を押して、変わるのが文字だけであることを確かめてください。

## 画面をツリーとして読む

ボタンの文字を押し、次は同じボタンの端を押します。文字と背景を別に宣言しても、クリックを処理するのは親のボタン一つです。
ここでの `Signal` は完了かどうかを覚える箱です。値の更新は[状態とイベント](state.md)で扱います。

<!-- lumyte:example id=slot kind=drawing2d -->
```csharp
using Lumyte.Mathematics.Colors;
using Lumyte.Signals;
using Lumyte.UI;
using static Lumyte.UI.Compose;
using static Lumyte.UI.Media.Compose;

var done = Signal.Create(false);
return UiPreview.WithText(font =>
    Button(width: 168, height: 44, with: [Align.Center()],
        onClick: () => done.Value = !done.Value)[
        Button.Background()[Rectangle(fill: done.Value
            ? new SRgba<float>(0.05f, 0.45f, 0.38f, 1)
            : new SRgba<float>(0.12f, 0.32f, 0.64f, 1))],
        Text(value: done.Value ? "完了" : "未完了", layoutProvider: font,
            with: [Align.Center()])
    ]);
```

<!-- lumyte:verify -->
```csharp
if (example.Record().Count == 0) throw new InvalidOperationException("Missing initial drawing.");
example.MovePointer(new(160, 88));
example.Click();
if (example.Record().Count == 0 || example.Snapshot.Revision != 1) throw new InvalidOperationException("Expected click 1: slot.");
example.MovePointer(new(91, 89));
example.Click();
if (example.Record().Count == 0 || example.Snapshot.Revision != 2) throw new InvalidOperationException("Expected click 2: slot.");
```

## 括弧の読み方

`Button(onClick: Save)[Text(value: "保存", layoutProvider: font)]` を外側から読みます。

- `Button(...)` は部品の宣言です。丸括弧で寸法やイベントを指定します。
- `[...]` は子です。Button の通常の子は一つなので、横に二つ置くなら [Stack](../components/stack.md) でまとめます。
- `Button.Background()[...]` のような専用の置き場所を「スロット」と呼びます。通常の子とは別に背景を置けます。
- `with: [Padding.All(12)]` は部品自身に付ける修飾です。もう一つの子ではありません。

## 誰が画面を更新するか

宣言を返す関数は複数回呼ばれます。ファイルの保存やネットワーク送信はその関数ではなくクリックの処理に置きます。
アプリのホストは状態をもとにツリーを更新し、配置と描画を進めます。描画ループを直接扱う必要がある場合だけ [自前のホスト](../rendering.md) を参照します。

## チャレンジ：アイコンと文字を並べるには？

<!-- docs:hint -->

背景スロットを使わず、通常の子を一つにまとめます。

<!-- docs:answer -->

横向きの `Stack` を唯一の子にし、その中にアイコンと文字を置きます。[アイコンの位置](../components/button.md#example-look-icon)も見比べてください。

<!-- docs:end -->

次は[条件と繰り返し](structure.md)でデータから子を作ります。
