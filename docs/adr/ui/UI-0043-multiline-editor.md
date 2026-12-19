# ADR-UI-0043: TextArea による制御された編集

- 状態: 採用
- 日付: 2026-12-18
- 基準コミット: `9ff9b9c43`

## 背景

入力フォームの利用者は長い文章を複数行で編集する必要がある。基準コードの `src/UI/Lumyte.UI.TextEditing/TextBoxElement.cs` の `LayoutEditor` は単一行の表示幅を前提にする。

## 決定

配置幅に応じた折り返しと二軸のキャレット追従を持つ複数行編集を追加する。受動的な宣言と状態を所有する実行時要素を分離し、既存の入力接続を使う。

### 利用者の変更前・変更後

変更前は `Compose.Definitions.TextBox` だけでは改行した文章を幅に合わせて表示できない。変更後は次の宣言を使用する。

```csharp
string value = "";
var editor = new Compose.Definitions.TextArea
{
    Text = value,
    OnTextChanged = change => value = change.Text,
    // ホスト所有の LayoutProvider と入力接続の設定は省略する。
};
```

変更通知をアプリの状態へ反映し、再構築した宣言へ渡す。実行時要素は文書と選択を保持する。

### 契約

`WrapText = false` とすると提供者に無限幅を渡す。既定値 `true` では配置幅を使い、キャレットに合わせて表示をスクロールする。

```csharp
var editor = new Compose.Definitions.TextArea { WrapText = false };
```

Enter は読み取り専用でないときだけ改行を挿入する。上下移動は提供者のキャレット境界とヒットテストを使う。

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
+            public partial class TextArea : TextBox
+            {
+                // 既定値 true。false は折り返しを無効にする。
+                public bool WrapText { get; set; }
+            }
+        }
+    }
+    public sealed class TextAreaElement : TextBoxElement;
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

既存の `TextBox` の単一行の描画幅は維持する。

`TextDocument` のコンストラクターへ `bool acceptsReturn = false` を追加し、
`AcceptsReturn` と `NormalizeInput(string)` で文書ごとの入力正規化を定義する。
複数行文書では CRLF/CR を LF に変換する。既定の単一行正規化は変更しない。

## 検討した代替案

独立した入力実装は用途固有の制御が容易だが、選択と IME の状態機械が重複する。文書と入力接続を共有し、用途ごとの表示と操作だけを変える。

## 結果と影響

アプリは値と変更通知を明示して編集部品を利用できる。ホストはレイアウト提供者と入力サービスの寿命を管理する。検証では宣言の既定値、再構築時の文書保持、折り返し幅と改行操作を確認する。
