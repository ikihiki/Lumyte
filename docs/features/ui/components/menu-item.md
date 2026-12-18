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

`MenuItemStyle.ThemeKey` をThemeまたはUiStyleへ登録できます。個別指定は `style: new MenuItemStyle { ... }` です。nullのプロパティは継承し、部品の `style:` が最後に重なります。

| プロパティ | 型・制約 | 未指定時の標準解決値 | 役割・適用先 |
| --- | --- | --- | --- |
| `Foreground` | `SRgba<float>?`、各成分0〜1 | `Colors.OnSurface` | マーク・記号の描画色（子Textの文字色ではありません） |
| `ForegroundToken` | `ThemeToken<SRgba<float>>?` | `null`（参照指定なし） | `Foreground` を供給する参照。解決後は同じ制約を適用 |
| `DisabledForeground` | `SRgba<float>?`、各成分0〜1 | `Colors.OnDisabledSurface` | 無効時のマーク・記号の描画色 |
| `DisabledForegroundToken` | `ThemeToken<SRgba<float>>?` | `null`（参照指定なし） | `DisabledForeground` を供給する参照。解決後は同じ制約を適用 |

チェック・サブメニュー記号に適用します。ラベルのTextはTypographyとUiStyle.Textを継承します。

[テーマの定義と優先順位](../styling/theme.md) ／ [部品別対応一覧](../styling/reference.md)

表の値は未指定のまま解決した場合のフォールバックです。Styleオブジェクトの初期値は各項目とも `null`（継承）で、明示した0・透明色は継承ではありません。部品Styleはテーマ → 外側Style → 内側Style → 個別指定の順に重ねます。

同じ項目の固定値とToken参照を同じStyleへ指定した場合は固定値が優先されます。内側Styleの参照は外側の固定値を置き換えます。[トークンの定義と解決](../styling/theme.md#型付きテーマトークン)を参照してください。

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
