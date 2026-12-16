# UI：タブ（TabView）

同じ領域で複数の内容を切り替えます。

## 見出し

`headerWidth` で見出しの幅を揃えます。

<!-- lumyte:example id=try-tab-view kind=drawing2d -->
```csharp
using Lumyte.UI.Controls;
using static Lumyte.UI.Compose;
using static Lumyte.UI.Controls.Compose;
using static Lumyte.UI.Media.Compose;

return UiPreview.WithText(font =>
    TabView(selectedKey: "account", headerWidth: 112, headerHeight: 40)[
        TabItem(key: "account")[
            TabItem.Header()[Text(value: "アカウント", layoutProvider: font)],
            TabItem.Content()[Text(value: "名前：青木", layoutProvider: font)]],
        TabItem(key: "plan")[
            TabItem.Header()[Text(value: "プラン", layoutProvider: font)],
            TabItem.Content()[Text(value: "無料プラン", layoutProvider: font)]]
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
