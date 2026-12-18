# 検索する（SearchBox）

入力欄、検索ボタン、クリアボタンを組み合わせた検索入力。入力文字列と検索実行を分けて通知する。

## Playground

見本は文字入力接続を持つホストで動き、入力・確定・ボタン操作を試せる。

## 使用例

入力と描画を行うUIホストの構築は省略する。Textには継承する `UiTextContext` の文字サービスを供給する。検索・タグ入力には `UiEditorTextContext` の文字サービスも必要である。

```csharp
using Lumyte.UI;
using Lumyte.UI.Controls;
using static Lumyte.UI.Collections.Compose;
using static Lumyte.UI.Media.Compose;

static Widget Build(string query, System.Action<string> changed, System.Action<string> search)
{
    return SearchBox(query: query, onQueryChanged: changed, onSearch: search,
        searchContent: () => Text(value: "検索"), clearContent: () => Text(value: "消去"),
        width: 288, height: 32);
}
```

## プロパティと通知

- `Query` は単一行へ正規化し、実行時要素の `Query` に採用する。
- `SearchContent` と `ClearContent` は必須の関数であり、呼び出しごとに新しいWidgetを返す。
- `IsReadOnly` は編集とクリアを禁止する。読み取り専用でも検索実行はできる。
- `EditorStyle` で子TextBoxの外観を上書きする。
- `OnQueryChanged` は確定本文の変更後に呼ぶ。`OnSearch` はEnterまたは検索ボタンだけで呼び、入力ごとには検索しない。

## 操作と制約

EnterのリピートとIME変換中のEnterでは検索を重複実行しない。クリアは本文を空にして変更を一度通知する。検索結果取得、デバウンス、通信取消は利用側が実装する。

宣言と外部リストは利用中に並行変更しない。同じ宣言の再準備では採用済み状態を保持し、新しい宣言では初期値を通知せず採用する。本文が変わり、入力セッションの終了・解放待ちがある場合は本文への反映を保留し、その間の旧セッションの変更を新しい宣言へ通知しない。現在の確定本文と同じQueryを再宣言する場合は入力とフォーカスを維持する。古い宣言のコールバックは破棄する。

## 関連

- [部品カタログ](../components.md)
- [レシピ集](../recipes.md)

## ソース

- `src/UI/Lumyte.UI.Collections/Compose.SearchBox.cs`

## テーマ・スタイルのリファレンス

専用のStyleとThemeKeyを追加せず、子の既存部品の継承テーマを使う。

| 役割・適用先 | 外観の型 | 未指定時の標準解決値 |
| --- | --- | --- |
| ボタン | `ButtonStyle` | 継承テーマの標準Button |
| 入力欄 | `TextBoxStyle` | 継承テーマの標準TextBox。EditorStyleで上書き |
