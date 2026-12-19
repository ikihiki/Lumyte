# ADR-UI-0044: PasswordBox による制御された編集

- 状態: 採用
- 日付: 2026-12-18
- 基準コミット: `9ff9b9c43`

## 背景

入力フォームの利用者は秘密値を画面や診断出力へ表示せず入力する必要がある。基準コードの `src/UI/Lumyte.UI.TextEditing/TextBoxElement.cs` の `LayoutEditor` は単一行の表示幅を前提にする。

## 決定

編集文書を共有し、描画、コピー、診断読み出しに秘密値の制限を追加する。受動的な宣言と状態を所有する実行時要素を分離し、既存の入力接続を使う。

### 利用者の変更前・変更後

変更前は `Compose.Definitions.TextBox` だけでは秘密値向けの表示と診断制限を表現できない。変更後は次の宣言を使用する。

```csharp
string value = "";
var editor = new Compose.Definitions.PasswordBox
{
    Text = value,
    OnTextChanged = change => value = change.Text,
    // ホスト所有の LayoutProvider と入力接続の設定は省略する。
};
```

変更通知をアプリの状態へ反映し、再構築した宣言へ渡す。実行時要素は文書と選択を保持する。

### 契約

描画提供者には UTF-16 コード単位ごとの黒丸を渡す。コピーと切り取りを無効にし、貼り付けは通常の編集として扱う。診断ホストは検査が許可されていてもパスワードの読み出しを拒否する。

```csharp
var editor = new Compose.Definitions.PasswordBox { Text = "secret" };
// UiTextAutomationHost.ReadValue は NotSupportedException になる。
```

`Text`、`Document`、明示的な変更通知と OS 入力セッションは平文の managed string を扱う。メモリ消去、ダンプからの保護、文字数の秘匿は保証しない。アプリはログへの記録を避け、不要な参照を保持しない。

レイアウト提供者は借用する。作成結果のリビジョンを確認してからレイアウトを置き換え、作成失敗時には古い結果を保持する。

### API 差分

```diff
 namespace Lumyte.UI.TextEditing
 {
+    public static partial class Compose
+    {
+        public static partial class Definitions
+        {
+            // Text と明示的な OnTextChanged を継承する。
+            public partial class PasswordBox : TextBox;
+        }
+    }
+    public sealed class PasswordBoxElement : TextBoxElement;
+    public class TextBoxElement
+    {
+        // Enter の改行挿入可否。既定値 false。
+        public virtual bool AcceptsReturn { get; }
+        // コピーと診断読み出しを禁止する。既定値 false。
+        public virtual bool IsPassword { get; }
+        // キャレット追従による縦方向の表示オフセット。
+        public float VerticalOffset { get; }
+        // 描画提供者へ渡すスナップショットの変換点。
+        protected virtual TextDocumentSnapshot LayoutSnapshot(TextDocumentSnapshot snapshot);
+    }
 }
```

接続は `Lumyte.UI.Windowing.TextInput.UiTextInputConnection.IsPasswordSession` を公開する。診断ホストは終了待ちの秘密値セッションにも検査制限を適用する。

```diff
 namespace Lumyte.UI.Windowing.TextInput
 {
+    public sealed class UiTextInputConnection
+    {
+        // 現在または終了待ちのセッションが秘密値を扱うかを示す。
+        public bool IsPasswordSession { get; }
+    }
 }
```

既存の `TextBox` の単一行の描画幅は維持する。

## 検討した代替案

独立した入力実装は用途固有の制御が容易だが、選択と IME の状態機械が重複する。文書と入力接続を共有し、用途ごとの表示と操作だけを変える。

## 結果と影響

アプリは値と変更通知を明示して編集部品を利用できる。ホストはレイアウト提供者と入力サービスの寿命を管理する。検証では宣言の既定値、再構築時の文書保持、描画提供者への平文非公開と診断拒否を確認する。
