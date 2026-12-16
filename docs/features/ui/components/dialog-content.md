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
