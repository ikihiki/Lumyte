# UI：折り畳み（Expander）

概要を残したまま補足を開閉します。

## 展開

`isExpanded` で内容の表示を切り替えます。

<!-- lumyte:example id=look-expander kind=drawing2d -->
```csharp
using Lumyte.UI;
using Lumyte.UI.Controls;
using static Lumyte.UI.Compose;

return UiPreview.WithLabels((light, dark) =>
    Expander(isExpanded: true, with: [Align.Center()])[
        Expander.Header()[Lumyte.UI.Media.UiTextContext.Provide(dark, Text(value: "配送の詳細", height: 36))],
        Expander.Content()[Lumyte.UI.Media.UiTextContext.Provide(dark, Text(value: "明日お届け予定"))]
    ]);
```

<!-- lumyte:verify -->
```csharp
if (example.Record().Count == 0)
{
    throw new InvalidOperationException("Expected a visible control.");
}
```

## Playground

`isExpanded` で開閉を切り替えます。

## テーマ・スタイルのリファレンス

この部品自身に登録できる専用Styleプロパティはありません。

| 項目 | 対応・適用先 |
| --- | --- |
| テーマ経由の設定 | 枠組み本体の専用ThemeKeyなし。 |
| 継承と適用範囲 | 同一Surface上の子が参照するTheme／Styleは継承されますが、本体の装飾を一括変更する登録はありません。 |
| 個別指定・制限 | Header・Contentの宣言で外観を指定します。そこに配置した標準ButtonはButtonStyle、Textは文字設定をそれぞれ参照します。 |

[テーマとStyleの解決順序](../styling/theme.md) ／ [文字設定の詳細](../styling/typography.md)

## 主なプロパティ

| 引数 | 既定値 | 役割 |
| --- | --- | --- |
| `isExpanded` | false | 内容を展開するか |
| `onChanged` | null | 開閉操作の通知 |

## キーボードとアクセシビリティ

開閉できることと対象を見出しに含め、閉じた後のフォーカス位置を確認します。

## 注意点

展開しないと見えない領域には必須の案内を隠さないようにします。

## 関連部品

[配送の詳細を開閉する](../tabs.md#example-try-expander) ／ [TabView](tab-view.md) ／ [TreeView](tree-view.md) ／ [使い方を組み合わせる](../tabs.md) ／ [部品一覧](../components.md)

[APIリファレンス](../api.md) · [`Lumyte.UI.Controls` の Expander 定義](../../../../src/UI/Lumyte.UI.Controls/Compose.Expander.cs)

<!-- docs:guide-examples -->

## 配送の詳細を開閉する

「配送の詳細」を押して、予定日の表示を切り替えます。

<!-- lumyte:example id=try-expander kind=drawing2d -->
```csharp
using Lumyte.Signals;
using Lumyte.UI.Controls;
using Lumyte.UI;
using static Lumyte.UI.Compose;

var open = Signal.Create(false);

return UiPreview.WithText(font =>
    Stack(spacing: 12, with: [Padding.All(16)])[
        Expander(isExpanded: open.Value, onChanged: v => open.Value = v)[
            Expander.Header()[Text(value: open.Value ? "− 配送の詳細" : "＋ 配送の詳細",
height: 36)],
            Expander.Content()[Text(value: "明日お届け予定")]]
    ]);
```

<!-- lumyte:verify -->
```csharp
if (example.Record().Count == 0)
{
    throw new InvalidOperationException("Expected a visible initial drawing.");
}
```

[複数の階層を開く](../components/tree-view.md) — 折り畳みが入れ子になるなら、枝単位で状態を管理する方法もあります。

`isExpanded` に展開状態を渡し、`onChanged` から次の状態を保存します。
