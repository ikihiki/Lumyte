# UI：処理中インジケーター（BusyIndicator）

進行中の処理を示します。

## 表示色

`color` で処理中のマークの色を変えます。

<!-- lumyte:example id=try-busy-indicator kind=drawing2d -->
```csharp
using Lumyte.UI;
using static Lumyte.UI.Compose;

return UiPreview.Show(() =>
    BusyIndicator(automationName: "読み込み中", width: 40, height: 40,
        with: [Align.Center()]));
```

<!-- lumyte:verify -->
```csharp
if (example.Record().Count == 0)
{
    throw new InvalidOperationException("Expected a visible initial drawing.");
}
```

## Playground

`color` で読み込み表示の色を変えます。

## 見本の補足

マークは描画時点の表示で、アプリの連続アニメーションとは異なります。

[完了件数が分かるようになったら](../components/progress-bar.md) — 残りの作業量を示せる割合表示に切り替えます。

## 状態とイベント

処理の終了に合わせて取り除きます。アニメーションを進める時計はアプリ側が管理します。

## テーマ・スタイルのリファレンス

- **テーマ経由の設定**：専用ThemeKeyなし。
- **継承と適用範囲**：テーマ色・文字設定は本体の円弧へ自動適用されません。
- **個別指定・制限**：円弧の色は `color` の直接引数です。`theme.Colors.Primary` を渡して共通配色にできます。

[テーマとStyleの基本](../styling.md) ／ [部品別対応一覧](../styling/reference.md) ／ [文字設定の全項目](../styling/typography.md)

## 主なプロパティ

| 引数 | 既定値 | 役割 |
| --- | --- | --- |
| `color` | 青系 | 描画色 |
| `isVisible` | true | 表示の有無 |

## キーボードとアクセシビリティ

表示専用です。操作が必要なら Button などの入力部品と組み合わせ、意味が伝わる名前を付けます。

## 注意点

進捗が判明したら ProgressBar に切り替えると、残量を伝えられます。

## 関連部品

[ProgressBar](progress-bar.md) ／ [Text](text.md) ／ [使い方を組み合わせる](../media.md) ／ [部品一覧](../components.md)

[APIリファレンス](../api.md) · [`Lumyte.UI.Media` の BusyIndicator 定義](../../../../src/UI/Lumyte.UI.Media/Compose.BusyIndicator.cs)
