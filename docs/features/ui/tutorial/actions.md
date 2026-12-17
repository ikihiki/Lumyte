# UI：3. ボタンで通知を切り替える

設定画面を作る · 3 / 9

操作しても覚えておきたい値を「状態」と呼びます。`Signal.Create(false)` はオフから始まる状態を一つ作ります。

## 操作と結果

「通知：オフ」を押してオンにします。もう一度押すとオフに戻ります。

<!-- lumyte:example id=settings-actions kind=drawing2d -->
```csharp
using Lumyte.Mathematics.Colors;
using Lumyte.Signals;
using Lumyte.UI;
using static Lumyte.UI.Compose;
using static Lumyte.UI.Media.Compose;

var notify = Signal.Create(false);
return UiPreview.WithText(font =>
    Stack(spacing: 6, with: [Padding.All(10)])[
        Text(value: "設定", height: 22, layoutProvider: font),
        Button(width: 164, height: 32, automationName: "通知",
            onClick: () => notify.Value = !notify.Value)[
            Button.Background()[Rectangle(fill: new SRgba<float>(0.1f, 0.36f, 0.65f, 1))],
            Text(value: notify.Value ? "通知：オン" : "通知：オフ",
                layoutProvider: font, with: [Align.Center()])],
        Text(value: "通知音 65%", layoutProvider: font)
    ]);
```

<!-- lumyte:verify -->
```csharp
if (example.Record().Count == 0) throw new InvalidOperationException("Missing initial drawing.");
foreach (var point in new System.Numerics.Vector2[] { new(48, 52), new(48, 52) })
{
    example.MovePointer(point);
    example.Click();
    if (example.Record().Count == 0) throw new InvalidOperationException("Missing drawing after input.");
}
if (example.Snapshot.Revision != 2) throw new InvalidOperationException("Not all controls responded.");
```

## コードの読み方

クリック時に `onClick` が `notify.Value` を反転します。次の組み立てで `Text` がその値を読みます。ボタンの文言を直接書き換える処理はありません。
`Button.Background()` は背景のためのスロットです。入力を受けるのは外側のボタンです。

## チャレンジ：常にオフに戻るのはなぜ？

<!-- docs:hint -->

もし `Signal.Create(false)` を画面を組み立てるラムダの中に書いたらどうなるでしょう。

<!-- docs:answer -->

組み立てのたびに別の初期値を読んでしまいます。例のように作成を外に出し、読み取りだけを内側に置きます。

<!-- docs:end -->

## 学習を続ける

[前へ：項目名と値を揃える](layout.md) ／ [全9回の目次](../tutorial.md) ／ [次へ：一つの状態で二か所を変える](state.md)
