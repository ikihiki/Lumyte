# 複数のタグを入力する（TagInput）

追加用の入力欄と削除ボタン付きのタグ群を組み合わせる。タグの順序を保持し、重複と上限を検査する。

## Playground

見本は文字入力接続を持つホストで動き、入力・確定・ボタン操作を試せる。

## 使用例

入力と描画を行うUIホストの構築は省略する。Textには継承する `UiTextContext` の文字サービスを供給する。検索・タグ入力には `UiEditorTextContext` の文字サービスも必要である。

```csharp
using Lumyte.UI;
using Lumyte.UI.Controls;
using static Lumyte.UI.Collections.Compose;
using static Lumyte.UI.Media.Compose;

static Widget Build(System.Collections.Generic.IReadOnlyList<string> tags,
    System.Action<System.Collections.Generic.IReadOnlyList<string>> changed)
{
    return TagInput(tags: tags, onTagsChanged: changed, maxTags: 32,
        tagTemplate: tag => Text(value: tag + " ×"), addContent: () => Text(value: "追加"),
        width: 288, height: 100);
}
```

## プロパティと通知

- `Tags` は採用時にコピーする。各文字列は前後の空白と改行がない非空文字列とし、ordinal比較で一意とする。不正な初期値を拒否する。
- `MaxTags` は1〜1024で、既定32である。初期件数が上限を超える場合も拒否する。
- `TagTemplate` と `AddContent` は必須で、新しいWidgetを返す。
- `IsReadOnly` は入力・追加・削除を禁止する。`EditorStyle` は入力欄に適用する。
- `OnTagsChanged` は追加・削除の採用後に呼び、変更不能なコピーを渡す。

## 操作と制約

Enterまたは追加ボタンで、単一行に正規化して前後の空白を除いた下書きを追加する。空・重複・上限超過は追加せず下書きを保持する。追加できた場合だけ下書きを空にする。IME変換中のEnterは追加しない。

各タグボタンでそのタグを削除する。空の下書きでBackspaceを押すと末尾のタグを削除する。大文字小文字を区別し、カンマ分割や宛先形式の検証は行わない。

宣言と外部リストは利用中に並行変更しない。同じ宣言の再準備では採用済み状態を保持し、新しい宣言では初期値を通知せず採用する。本文が変わり、入力セッションの終了・解放待ちがある場合は本文への反映を保留し、その間の旧セッションの変更を新しい宣言へ通知しない。古い宣言のコールバックは破棄する。

## 関連

- [部品カタログ](../components.md)
- [レシピ集](../recipes.md)

## ソース

- `src/UI/Lumyte.UI.Collections/Compose.TagInput.cs`

## テーマ・スタイルのリファレンス

専用のStyleとThemeKeyを追加せず、子の既存部品の継承テーマを使う。

| 役割・適用先 | 外観の型 | 未指定時の標準解決値 |
| --- | --- | --- |
| ボタン | `ButtonStyle` | 継承テーマの標準Button |
| 入力欄 | `TextBoxStyle` | 継承テーマの標準TextBox。EditorStyleで上書き |
