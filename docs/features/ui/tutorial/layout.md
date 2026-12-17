# UI：2. 項目名と値を揃える

設定画面を作る · 2 / 9

画面は縦に積み、通知音の行だけ横に並べます。

## 操作と結果

「65%」が「通知音」のすぐ後ろではなく、値の列から始まることを確認します。

<!-- lumyte:example id=settings-layout kind=drawing2d -->
```csharp
using Lumyte.UI;
using static Lumyte.UI.Compose;
using static Lumyte.UI.Media.Compose;

return UiPreview.WithText(font =>
    Stack(spacing: 6, with: [Padding.All(10)])[
        Text(value: "設定", height: 22, layoutProvider: font),
        Text(value: "通知：オフ", height: 26, layoutProvider: font),
        Stack(orientation: UiOrientation.Horizontal, spacing: 8)[
            Text(value: "通知音", width: 124, layoutProvider: font),
            Text(value: "65%", layoutProvider: font)]
    ]);
```

<!-- lumyte:verify -->
```csharp
if (example.Record().Count == 0) throw new InvalidOperationException("Missing initial drawing.");
```

## コードの読み方

外側の `Padding.All(10)` は画面の縁、`spacing: 6` は行と行の間です。横の行だけ `UiOrientation.Horizontal` を使います。
内側の幅は 320 − 20 = 300。項目名を 124、隙間を 8 にすると、残り 168 に後でスライダーを置けます。

## チャレンジ：値の左端はどこ？

<!-- docs:hint -->

外周、項目名の幅、項目間の余白を足します。

<!-- docs:answer -->

左端から 10 + 124 + 8 = 142 です。[余白を切り替える例](../layout.md#example-columns)で、外周を変えずに間隔だけを変えられます。

<!-- docs:end -->

## 学習を続ける

[前へ：画面を部品に分ける](screen.md) ／ [全9回の目次](../tutorial.md) ／ [次へ：ボタンで通知を切り替える](actions.md)
