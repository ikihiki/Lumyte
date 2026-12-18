# UI：タブ（TabView）

同じ領域で複数の内容を切り替えます。

## 見出し

`headerWidth` で見出しの幅を揃えます。

<!-- lumyte:example id=try-tab-view kind=drawing2d -->
```csharp
using Lumyte.UI;
using Lumyte.UI.Controls;
using static Lumyte.UI.Compose;

return UiPreview.WithText(font =>
    TabView(selectedKey: "account", headerWidth: 112, headerHeight: 40)[
        TabItem(key: "account")[
            TabItem.Header()[Text(value: "アカウント")],
            TabItem.Content()[Text(value: "名前：青木")]],
        TabItem(key: "plan")[
            TabItem.Header()[Text(value: "プラン")],
            TabItem.Content()[Text(value: "無料プラン")]]
    ]);
```

<!-- lumyte:verify -->
```csharp
if (example.Record().Count == 0)
{
    throw new InvalidOperationException("Expected a visible initial drawing.");
}
```

## Playground

`selectedKey` で表示するタブを切り替えられます。

## 見本の補足

左の二つの見出しを押します。表示名と本文は別のスロットです。

[色だけで切り替え先を確認する](../tabs.md) — 見出しと内容のスロットがどう対応するかを比較します。

## 状態とイベント

選択先をアプリ側で記録するには `onSelectionChanged` を受け取り、`selectedKey` に渡します。

## テーマ・スタイルのリファレンス

この部品自身に登録できる専用Styleプロパティはありません。

| 項目 | 対応・適用先 |
| --- | --- |
| テーマ経由の設定 | 枠組み本体の専用ThemeKeyなし。 |
| 継承と適用範囲 | 同一Surface上の子が参照するTheme／Styleは継承されますが、本体の装飾を一括変更する登録はありません。 |
| 個別指定・制限 | 各TabItemのHeader・Contentの宣言で外観を指定します。そこに配置した標準ButtonはButtonStyle、Textは文字設定をそれぞれ参照します。 |

[テーマとStyleの解決順序](../styling/theme.md) ／ [文字設定の詳細](../styling/typography.md)

## 主なプロパティ

| 引数 | 既定値 | 役割 |
| --- | --- | --- |
| `selectedKey` | null | 選択先 |
| `headerWidth` | 120 | 見出しの幅 |
| `headerHeight` | 24 | 各見出しの高さ |

## キーボードとアクセシビリティ

矢印キーで移動し、Home / End で端を選びます。見出しの語を重複させません。

## 注意点

プレビューでは見出しは左側に縦並びです。右側は操作先ではなく内容です。

## 関連部品

[TabItem](tab-item.md) ／ [Expander](expander.md) ／ [使い方を組み合わせる](../tabs.md) ／ [部品一覧](../components.md)

[APIリファレンス](../api.md) · [`Lumyte.UI.Controls` の TabView 定義](../../../../src/UI/Lumyte.UI.Controls/Compose.TabView.cs)
