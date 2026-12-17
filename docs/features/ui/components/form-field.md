# FormField

ラベル、入力欄、任意の検証表示を名前付きスロットで組み合わせる。縦方向の配置に加え、採用済み要素の関係をAutomationスナップショットへ公開する。入力値の検証や送信はアプリケーションが担当する。

## Text と TextBox を組み合わせる

以下は宣言を返す関数である。呼び出し側から表示用と編集用のレイアウトプロバイダーを借用する。プロバイダーの生成、入力ホストとUiSurfaceへの接続は省略する。呼び出し側は使用中のプロバイダーを保持し、Surfaceの使用終了後に所有元で解放する。

```csharp
using System;
using Lumyte.UI;
using Lumyte.UI.Media;
using Lumyte.UI.Controls;
using Lumyte.UI.TextEditing;
using Controls = Lumyte.UI.Controls.Compose;
using Media = Lumyte.UI.Media.Compose;
using Editing = Lumyte.UI.TextEditing.Compose;
using Widget = Lumyte.UI.Compose.Definitions.Widget;

static Widget CreateNameField(
    ITextLayoutProvider labelLayout,
    IUiTextLayoutProvider editorLayout,
    string name,
    bool invalid,
    Action<UiTextChange> saveEdit)
{
    return Controls.FormField(isInvalid: invalid)[
        Controls.FormField.Label()[
            Media.Text(value: "名前", layoutProvider: UiArgument<ITextLayoutProvider?>.Constant(labelLayout))],
        Controls.FormField.Editor()[
            Editing.TextBox(text: name, layoutProvider: UiArgument<IUiTextLayoutProvider?>.Constant(editorLayout),
                automationName: "名前", onTextChanged: saveEdit)],
        Controls.FormField.Validation()[
            Controls.ValidationMessage(isVisible: invalid)[
                Media.Text(value: "名前を入力してください", layoutProvider: UiArgument<ITextLayoutProvider?>.Constant(labelLayout))]]];
}
```

`saveEdit` はアプリケーションの値を更新し、更新した `name` と検証結果で宣言を再構築する。FormFieldは検証規則もTextBoxの編集セッションも所有しない。表示用の `ITextLayoutProvider` と編集用の `IUiTextLayoutProvider` は別の契約であり、代用できない。

## 引数とスロット

- `isInvalid` の既定値は `false`。アプリケーションが検証結果を指定する。検証表示の有無からは推測しない。
- `FormField.Label()` と `FormField.Editor()` はそれぞれ子を一つ要求する。省略や空の指定は宣言の採用時に `InvalidOperationException` となる。
- `FormField.Validation()` は省略可能で、子は最大一つである。複数の説明を渡す場合は一つのコンテナー内にまとめる。
- 通常の子スロットは空とし、内容は上記の名前付きスロットへ渡す。既定の `Role` は `Group`。

ラベル、入力欄、検証表示の順に縦配置する。独自の余白、色、文字スタイルは渡す内容側で指定する。検証表示の非表示と `isInvalid` は独立している。

## Automationで観測する関係

`surface.CaptureAutomationSnapshot()` のフィールドノードにある `UiAutomationNode.FormField` は `UiFormFieldState` を返す。`Label` と `Editor` は採用済みの子の `UiAutomationId`、`Validation` は任意の検証コンテナーのIDである。検証スロットを省略した場合は `null` となる。非表示の検証コンテナーを宣言した場合はIDを持つ。

`Widget.LabelAssociation` は直接子の添字を指定する宣言メタデータであり、このスナップショットのID関係とは異なる。FormFieldは借用したTextBoxの宣言や `AutomationName` を書き換えず、文字列から名前も推測しない。必要な名前は例のように明示する。

更新準備が失敗した場合、採用済みのIDと `IsInvalid` を維持する。OSのアクセシビリティブリッジ、スクリーンリーダーの読み上げ、ラベルクリックによるフォーカス移動は保証しない。

## 関連項目

[ValidationMessage](validation-message.md) ／ [Text](text.md) ／ [TextBox](text-box.md)
