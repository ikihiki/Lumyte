# ADR-UI-0047: 名前付きスロットと採用済みIDによるフォーム関連付け

- 状態: 採用
- 日付: 2026-12-18
- 基準コミット: `9ff9b9c4320381f314ef2a17f49d57aaf1abdc4f`

## 背景

フォームの作成者はラベルと入力欄を並べるだけでなく、検証状態と検証表示の対象を特定する必要がある。基準時点の `Widget.LabelAssociation` は直接子の添字を保持するが、検証表示や採用済み要素のIDを表す契約ではない。

根拠は基準コミットの [`Compose.Widget.Automation.cs`](https://github.com/ikihiki/Lumyte/blob/9ff9b9c4320381f314ef2a17f49d57aaf1abdc4f/src/UI/Lumyte.UI/Compose.Widget.Automation.cs) の `Widget.LabelAssociation` と [`UiLabelAssociation.cs`](https://github.com/ikihiki/Lumyte/blob/9ff9b9c4320381f314ef2a17f49d57aaf1abdc4f/src/UI/Lumyte.UI/UiLabelAssociation.cs) の直接子インデックスである。

## 決定

FormFieldにLabel、Editor、Validationの名前付きスロットを設け、採用された子のIDを `UiAutomationNode.FormField` へ公開する。添字を利用側で管理する代わりにスロットの役割を宣言し、入力欄の宣言を書き換えずに関係を特定する。

### 利用者の変更前・変更後

変更前は次のようにラベルと入力欄をStackへ渡し、直接子の位置を指定する。検証表示や無効状態のID契約はこの宣言には含まれない。表示用と編集用のプロバイダー、値の保存コールバックは呼び出し側が用意する。

```csharp
using System;
using Lumyte.UI;
using Lumyte.UI.Media;
using Lumyte.UI.Controls;
using Lumyte.UI.TextEditing;
using static Lumyte.UI.Compose;
using Media = Lumyte.UI.Media.Compose;
using Editing = Lumyte.UI.TextEditing.Compose;
using Widget = Lumyte.UI.Compose.Definitions.Widget;

static Widget CreateNameField(ITextLayoutProvider labelLayout,
    IUiTextLayoutProvider editorLayout, string name, Action<UiTextChange> saveEdit)
{
    return Stack(labelAssociation: new UiLabelAssociation(0, 1, "名前"))[
        Media.Text(value: "名前", layoutProvider: UiArgument<ITextLayoutProvider?>.Constant(labelLayout)),
        Editing.TextBox(text: name, layoutProvider: UiArgument<IUiTextLayoutProvider?>.Constant(editorLayout),
            automationName: "名前", onTextChanged: saveEdit)];
}
```

変更後の提案APIでは同じラベルと入力欄を役割別に渡し、任意の検証表示と無効状態を加える。次の関数は宣言のみを返し、Surface、入力ホスト、プロバイダーの生成と解放は含まない。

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

呼び出し側は両プロバイダーを使用中は保持し、Surfaceの使用終了後に所有元で解放する。`saveEdit` で値を保存し、新しい値と検証結果で再構築する。検証規則と編集セッションをFormFieldへ移さない。

### スロットの個数とIDの公開

LabelとEditorは各一つを必須とし、Validationは最大一つとする。必須スロットが空の `Controls.FormField()` を採用すると `InvalidOperationException` になる。複数のエラー文はValidationMessage内にまとめる。通常の子スロットは使わない。

上の例を採用した後、フィールドノードの `FormField.Label` と `FormField.Editor` はそれぞれの実要素IDとなる。`FormField.Validation` はValidationMessageのIDであり、内部TextのIDではない。Validationスロットを省略した場合は `null` となるが、非表示で残した場合はIDを持つ。

`IsInvalid` は既定値falseであり、アプリケーションが明示する。たとえば `Controls.FormField(isInvalid: true)` に検証表示を渡さなくても無効状態はtrueとなる。表示から状態や名前を推測しないため、表示内容と言語に依存しない。

`Widget.LabelAssociation` は従来どおり宣言上の直接子インデックスである。新しい `UiAutomationNode.FormField` は採用後のIDと状態であり、同じプロパティの別表現ではない。更新準備が失敗した場合は旧IDと旧IsInvalidを公開し続け、未採用の子を参照しない。

### API 差分

以下は基準コミットに対する主要な追加である。Label、Editor、Validationのファクトリースロットは対応するWidgetChildrenを初期化する。

```diff
 namespace Lumyte.UI.Controls.Compose.Definitions
 {
+    public partial class FormField : Lumyte.UI.Compose.Definitions.Widget
+    {
+        // 既定値false。検証処理は呼び出し側が担当する。
+        public bool IsInvalid { get; set; }
+        // 各一つ必須。採用時に検査する。
+        public WidgetChildren LabelChildren { get; }
+        public WidgetChildren EditorChildren { get; }
+        // 最大一つ。省略可能。
+        public WidgetChildren ValidationChildren { get; }
+    }
+    // アプリケーション指定の検証表示。既定RoleはGroup。
+    public partial class ValidationMessage : Lumyte.UI.Compose.Definitions.Panel;
 }
 namespace Lumyte.UI
 {
+    public sealed record UiFormFieldState(UiAutomationId Label,
+        UiAutomationId Editor, UiAutomationId? Validation, bool IsInvalid);
+    public sealed class UiAutomationNode
+    {
+        // FormField以外ではnull。採用済み状態のみを返す。
+        public UiFormFieldState? FormField { get; }
+    }
 }
```

## 検討した代替案

直接子インデックスだけを拡張する案なら既存の配置を再利用できる。しかし検証表示の追加や子の順序変更のたびに位置の整合を利用側で維持する必要があるため、役割をスロットで指定する案を採る。

TextBoxのAutomationNameやエラー情報を書き換える案なら入力欄単体から情報を読める。しかし借用した宣言を変更し、ラベルの文言と名前を同一視するため採用しない。親の採用済み状態として関係を保持する。

## 結果と影響

フォーム作成者は検証規則、名前、メッセージを明示する責務を持つ。FormFieldは縦配置とID関係を提供するが、ラベルクリックによるフォーカス移動やOSブリッジ、自動読み上げは追加しない。既存のLabelAssociationの動作は変更しない。

受け入れ条件は必須スロットの検査、異なるラベルと入力のID、任意の検証ID、無効状態の公開、更新失敗後の旧状態保持とする。OSのアクセシビリティ対応はこのID契約の検査だけでは保証しない。
