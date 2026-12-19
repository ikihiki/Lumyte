# UI：ダイアログの中身（DialogContent）

確認画面の見出しや操作を配置します。

## Playground

`width` で本文と操作欄の幅を変えられます。

## 基本の使い方

`DialogContent()[DialogContent.Header()[title], DialogContent.Content()[body], DialogContent.Actions()[buttons]]` と組み立てます。

[Dialog と一緒に試す](../dialogs.md#example-try-dialog)。

## バリエーションを試す

[削除の確認](../dialogs.md#example-try-dialog)で「キャンセル」を選び、リセットして「削除」を選びます。本文は変えず、操作ごとに違う結果を返しています。

## 状態とイベント

ボタンから呼ぶ処理で、所有者が管理している開閉状態を更新します。

## テーマ・スタイルのリファレンス

`ControlSurfaceStyle.DialogContentKey` をTheme／UiStyleへ登録するか、
`DialogContent(style: new ControlSurfaceStyle { ... })` で個別に上書きします。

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
| `closeName` | Close dialog | 閉じるボタンの名前 |

## キーボードとアクセシビリティ

最初に危険な操作を選ばないよう、初期フォーカスを確認します。

## 注意点

所有者の入力を止めるのは Dialog 側です。

## 関連項目

[Dialog](dialog.md) ／ [Button](button.md) ／ [使い方を組み合わせる](../dialogs.md) ／ [部品一覧](../components.md)

[APIリファレンス](../api.md) · [`Lumyte.UI.Controls` の DialogContent 定義](../../../../src/UI/Lumyte.UI.Controls/Compose.DialogContent.cs)
