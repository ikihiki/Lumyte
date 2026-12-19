# UI：タブ項目（TabItem）

タブの見出しと内容を組にします。

## Playground

`label` で見本のタブ名を変えられます。

## 基本の使い方

`TabItem(key: "plan")[TabItem.Header()[title], TabItem.Content()[body]]` を TabView に追加します。

[TabView と一緒に試す](tab-view.md)。

## バリエーションを試す

[タブの例](tab-view.md)で左の「プラン」を押し、次に「アカウント」を押します。二つの見出しを残したまま、右の本文だけが入れ替わります。

## 状態とイベント

親の `selectedKey` がこの項目のキーになったときに本文が表示されます。

## テーマ・スタイルのリファレンス

`ControlSurfaceStyle.TabItemKey` をTheme／UiStyleへ登録するか、
`TabItem(style: new ControlSurfaceStyle { ... })` で個別に上書きします。

| 項目 | 対応・適用先 |
| --- | --- |
| `Background` | ヘッダー領域の通常色。未登録では透明。 |
| `HoverBackground`・`PressedBackground` | Expander／TabItemの見出しの状態色。 |
| `SelectedBackground` | TabItemの選択状態色。 |
| `DisabledBackground` | 無効状態の面色。 |
| `BorderColor`・`BorderWidth` | ヘッダー領域の内側枠。既定の太さは0。 |
| `CornerRadius` | ヘッダー領域の角丸。 |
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
| `key` | 未指定 | 選択用の一意なキー |
| `isEnabled` | true | 選択の可否 |

## キーボードとアクセシビリティ

短く区別できる見出しを付けます。左右に並べる前提で案内しないでください。

## 注意点

本文を見出しスロットに入れないようにします。

## 関連項目

[TabView](tab-view.md) ／ [Expander](expander.md) ／ [使い方を組み合わせる](../tabs.md) ／ [部品一覧](../components.md)

[APIリファレンス](../api.md) · [`Lumyte.UI.Controls` の TabItem 定義](../../../../src/UI/Lumyte.UI.Controls/Compose.TabItem.cs)
