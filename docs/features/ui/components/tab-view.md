# UI：タブ（TabView）

同じ領域で複数の内容を切り替えます。

## Playground

`headerWidth` で見出しの幅を揃えます。`selectedKey` で表示するタブを切り替えられます。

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

## 見本の補足

左の二つの見出しを押します。表示名と本文は別のスロットです。

[色だけで切り替え先を確認する](../tabs.md) — 見出しと内容のスロットがどう対応するかを比較します。

## 状態とイベント

選択先をアプリ側で記録するには `onSelectionChanged` を受け取り、`selectedKey` に渡します。

## テーマ・スタイルのリファレンス

`ControlSurfaceStyle.TabViewKey` をTheme／UiStyleへ登録するか、
`TabView(style: new ControlSurfaceStyle { ... })` で個別に上書きします。

| 項目 | 対応・適用先 |
| --- | --- |
| `Background` | 本体の背景領域の通常色。未登録では透明。 |
| `HoverBackground`・`PressedBackground` | Expander／TabItemの見出しの状態色。 |
| `SelectedBackground` | TabItemの選択状態色。 |
| `DisabledBackground` | 無効状態の面色。 |
| `BorderColor`・`BorderWidth` | 本体の背景領域の内側枠。既定の太さは0。 |
| `CornerRadius` | 本体の背景領域の角丸。 |
| 各プロパティの `Token` 接尾辞 | 型付きトークンでThemeの値を参照。 |

解決順はTheme → UiStyle → 直接のstyle引数です。nullの項目だけを外側から継承します。
色は0〜1、寸法は有限・非負です。値だけを保持し、フォントやGPU資源を所有しません。
Themeを明示しなくても `StandardThemes.Light` の配色と4論理単位の角丸が適用されます。`ModernThemes` も同じ共有トークンを参照します。旧外観は `LegacyThemes` で選択できます。
子のスロットはそのまま上に描画され、独自の不透明な背景はテーマ背景を覆います。
テーマの変更は既存Elementの描画へ反映しますが、余白・入力・内容の配置は変更しません。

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
