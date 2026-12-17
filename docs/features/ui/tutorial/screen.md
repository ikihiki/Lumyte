# UI：1. 画面を部品に分ける

設定画面を作る · 1 / 9

完成版から操作を外し、設定・通知・通知音の三つを文字で表します。まだ状態は必要ありません。

## 操作と結果

左端を見比べます。三行の文字は同じ位置から始まります。

<!-- lumyte:example id=settings-screen kind=drawing2d -->
```csharp
using Lumyte.UI;
using static Lumyte.UI.Compose;
using static Lumyte.UI.Media.Compose;

return UiPreview.WithText(font =>
    Stack(spacing: 6, with: [Padding.All(10)])[
        Text(value: "設定", layoutProvider: font),
        Text(value: "通知：オフ", layoutProvider: font),
        Text(value: "通知音 65%", layoutProvider: font)
    ]);
```

<!-- lumyte:verify -->
```csharp
if (example.Record().Count == 0) throw new InvalidOperationException("Missing initial drawing.");
```

## コードの読み方

丸括弧は引数、角括弧は子です。外側の `Stack` は順に並べ、内側の `Text` が文字を描きます。
`UiPreview.WithText` はサイト専用で、320 × 180 の描画領域と日本語フォントを用意します。

## チャレンジ：「音楽 30%」はどこに足す？

<!-- docs:hint -->

行を増やすなら、列の親ではなく子の並びを見ます。

<!-- docs:answer -->

通知音の `Text` の後に `Text(value: "音楽 30%", layoutProvider: font)` を追加します。親は一つのままです。

<!-- docs:end -->

## 学習を続ける

[全9回の目次](../tutorial.md) ／ [次へ：項目名と値を揃える](layout.md)
