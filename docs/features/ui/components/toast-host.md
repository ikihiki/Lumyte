# UI：通知の表示領域（ToastHost）

届いた通知をまとめて配置します。

## Playground

`width` で通知の表示領域を変えられます。

## 基本の使い方

`ToastHost(notices, width: 220, height: 96)` を画面に設置します。

[Toast と一緒に試す](../dialogs.md#example-try-toast)。

## バリエーションを試す

[保存通知の例](../dialogs.md#example-try-toast)の青いボタンを二度押します。一度目は通知を追加し、二度目は ID を指定して通知だけを閉じます。表示領域は作り直しません。

## 状態とイベント

通知の追加や消去は `notices` 側にまとめます。

## 主なプロパティ

| 引数 | 既定値 | 役割 |
| --- | --- | --- |
| `controller` | 必須 | 通知の供給元 |
| `height` | 未指定 | 領域の高さ |

## キーボードとアクセシビリティ

閉じる操作が必要なら、通知の内容が分かる名前を付けます。

## 注意点

所有者はホストが利用を終えてからコントローラーを破棄します。

## 関連項目

[Toast](toast.md) ／ [Panel](panel.md) ／ [使い方を組み合わせる](../dialogs.md) ／ [部品一覧](../components.md)

[APIリファレンス](../api.md) · [`Lumyte.UI.Controls` の ToastHost 定義](../../../../src/UI/Lumyte.UI.Controls/Compose.ToastHost.cs)
