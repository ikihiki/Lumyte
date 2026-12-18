# UI：メニュー項目（MenuItem）

メニューの項目を一つ表示します。

## Playground

`isChecked` でチェック表示を切り替えられます。

## 基本の使い方

`MenuItem(key: "save", onInvoke: Save)[label]` を Menu に入れます。

[Menu と一緒に試す](../menus.md#example-try-menu)。

## バリエーションを試す

[メニューの例](../menus.md#example-try-menu)で「保存」から「印刷」に切り替えます。項目ごとに別の `onInvoke` を持ち、同じ結果欄を書き換えます。

## 状態とイベント

一度だけ動作する場合は `onInvoke`、状態を切り替える場合は `isCheckable` と `onChanged` を使います。

## テーマ・スタイルのリファレンス

`MenuItemStyle.ThemeKey` をThemeまたはUiStyleへ登録できます。nullのプロパティは継承し、部品の `style:` が最後に重なります。

| プロパティ | 型・制約 | 既定値 |
| --- | --- | --- |
| `Foreground` | `SRgba<float>?`、各成分0〜1 | `Colors.OnSurface` |
| `DisabledForeground` | `SRgba<float>?`、各成分0〜1 | `Colors.OnDisabledSurface` |

チェック・サブメニュー記号に適用します。ラベルのTextはTypographyとUiStyle.Textを継承します。

状態色は無効→pressed→hover→通常の順で選びます。該当する状態プロパティのない部品には、その状態色はありません。

[テーマの定義と優先順位](../styling/theme.md) ／ [部品別対応一覧](../styling/reference.md)

## 主なプロパティ

| 引数 | 既定値 | 役割 |
| --- | --- | --- |
| `isCheckable` | false | 切り替えの可否 |
| `isChecked` | false | 初期状態 |
| `onInvoke` | null | 命令の処理 |

## キーボードとアクセシビリティ

キーボードで選んでも何を実行するか分かる動詞を付けます。

## 注意点

`createSubmenu` では開くたびに新しい内容を返します。

## 関連項目

[Menu](menu.md) ／ [Tooltip](tooltip.md) ／ [使い方を組み合わせる](../menus.md) ／ [部品一覧](../components.md)

[APIリファレンス](../api.md) · [`Lumyte.UI.Controls` の MenuItem 定義](../../../../src/UI/Lumyte.UI.Controls/Compose.MenuItem.cs)
