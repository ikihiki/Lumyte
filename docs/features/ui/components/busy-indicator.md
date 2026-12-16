# UI：処理中インジケーター（BusyIndicator）

残り時間や総数がまだ分からないことを示します。

## 基本の使い方

処理中のラベルを添えます。カードは描画時点の表示で、アプリの連続アニメーションとは異なります。

<!-- lumyte:example id=try-busy-indicator kind=drawing2d -->
```csharp
using Lumyte.UI;
using static Lumyte.UI.Compose;
using static Lumyte.UI.Media.Compose;

return UiPreview.WithText(font =>
    Stack(spacing: 12, with: [Padding.All(16)])[
        BusyIndicator(automationName: "読み込み中", width: 40, height: 40),
        Text(value: "読み込み中", layoutProvider: font)
    ]);
```

<!-- lumyte:verify -->
```csharp
if (example.Record().Count == 0)
{
    throw new InvalidOperationException("Expected a visible initial drawing.");
}
```

## バリエーションを試す

[完了件数が分かるようになったら](../components/progress-bar.md) — 残りの作業量を示せる割合表示に切り替えます。

## 状態とイベント

処理の終了に合わせて取り除きます。アニメーションを進める時計はアプリ側が管理します。

## 主なプロパティ

| 引数 | 既定値 | 役割 |
| --- | --- | --- |
| `color` | 青系 | 描画色 |
| `isVisible` | true | 表示の有無 |

## キーボードとアクセシビリティ

表示専用です。操作が必要なら Button などの入力部品と組み合わせ、意味が伝わる名前を付けます。

## 注意点

進捗が判明したら ProgressBar に切り替えると、残量を伝えられます。

## 関連項目

[ProgressBar](progress-bar.md) ／ [Text](text.md) ／ [使い方を組み合わせる](../media.md) ／ [部品一覧](../components.md)

[APIリファレンス](../api.md) · [`Lumyte.UI.Media` の BusyIndicator 定義](../../../../src/UI/Lumyte.UI.Media/Compose.BusyIndicator.cs)
