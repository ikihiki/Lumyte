# 階層位置を示す（Breadcrumb）

現在位置までの経路を順序付きで表示する。祖先のボタンを押すとそのキーを通知する。

## Playground

見本を実行し、通常のButton入力で位置の切り替えを試せる。

## 使用例

入力と描画を行うUIホストの構築は省略する。Textには継承する `UiTextContext` の文字サービスを供給する。

```csharp
using Lumyte.UI;
using Lumyte.UI.Controls;
using static Lumyte.UI.Controls.Compose;
using static Lumyte.UI.Media.Compose;

static Widget Build(NavigationItem[] path, System.Action<string> navigate)
{
    return Breadcrumb(items: path, itemTemplate: item => Text(value: item.Label),
        onNavigate: navigate, width: 288, height: 28);
}
```

## プロパティと通知

- `Items` は `NavigationItem(Key, Label)` の順序付きリストで、採用時にコピーする。
- 最大128項目とし、キーとラベルは非空、キーはordinal比較で一意とする。ラベルの重複は許可する。
- `ItemTemplate` は必須で、項目ごとに新しいWidgetを返す。
- `OnNavigate` は祖先のキーを通知する。最後の項目は現在位置として無効化する。

## 操作と制約

祖先のButtonをTabで選び、EnterやSpaceまたはポインターで実行する。経路自体は自動で書き換えず、利用側が移動結果を次の宣言で渡す。空の経路を許可する。幅を超えた経路はクリップし、折り畳みメニューは作らない。

宣言と外部リストは利用中に並行変更しない。同じ宣言の再準備では採用済み状態を保持し、新しい宣言では初期値を通知せず採用する。古い宣言のコールバックは破棄する。

## 関連

- [部品カタログ](../components.md)
- [レシピ集](../recipes.md)

## ソース

- `src/UI/Lumyte.UI.Controls/Compose.Breadcrumb.cs`

## テーマ・スタイルのリファレンス

専用のStyleとThemeKeyを追加せず、子の既存部品の継承テーマを使う。

| 役割・適用先 | 外観の型 | 未指定時の標準解決値 |
| --- | --- | --- |
| ボタン | `ButtonStyle` | 継承テーマの標準Button |
