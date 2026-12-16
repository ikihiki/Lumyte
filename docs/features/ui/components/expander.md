# UI：折り畳み（Expander）

概要を残したまま補足を開閉します。

## 基本の使い方

「配送の詳細」を押して、予定日の表示を切り替えます。

<!-- lumyte:example id=try-expander kind=drawing2d -->
```csharp
using Lumyte.Signals;
using Lumyte.UI.Controls;
using Lumyte.UI;
using static Lumyte.UI.Compose;
using static Lumyte.UI.Controls.Compose;
using static Lumyte.UI.Media.Compose;

var open = Signal.Create(false);

return UiPreview.WithText(font =>
    Stack(spacing: 12, with: [Padding.All(16)])[
        Expander(isExpanded: open.Value, onChanged: v => open.Value = v)[
            Expander.Header()[Text(value: open.Value ? "− 配送の詳細" : "＋ 配送の詳細",
                layoutProvider: font, height: 36)],
            Expander.Content()[Text(value: "明日お届け予定", layoutProvider: font)]]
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

[複数の階層を開く](../components/tree-view.md) — 折り畳みが入れ子になるなら、枝単位で状態を管理する方法もあります。

## 状態とイベント

`isExpanded` に展開状態を渡し、`onChanged` から次の状態を保存します。

## 主なプロパティ

| 引数 | 既定値 | 役割 |
| --- | --- | --- |
| `isExpanded` | false | 内容を展開するか |
| `onChanged` | null | 開閉操作の通知 |

## キーボードとアクセシビリティ

開閉できることと対象を見出しに含め、閉じた後のフォーカス位置を確認します。

## 注意点

展開しないと見えない領域には必須の案内を隠さないようにします。

## 関連項目

[TabView](tab-view.md) ／ [TreeView](tree-view.md) ／ [使い方を組み合わせる](../tabs.md) ／ [部品一覧](../components.md)

[APIリファレンス](../api.md) · [`Lumyte.UI.Controls` の Expander 定義](../../../../src/UI/Lumyte.UI.Controls/Compose.Expander.cs)
