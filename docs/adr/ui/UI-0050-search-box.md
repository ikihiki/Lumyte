# ADR-UI-0050: 検索本文と実行通知を分離するSearchBox

- 状態: 採用
- 日付: 2026-12-19
- 基準コミット: `971647a7c3a0d1287b9c0831bf36a714c4f51583`

## 背景

検索欄を作る利用者は入力ごとの変更と明示的な検索を区別する必要がある。TextBoxとButtonを個別に置くだけではEnter、クリア、IME変換中の扱いを利用側で繰り返し実装する。

根拠は基準コミットの [`Compose.TextBox.cs`](https://github.com/ikihiki/Lumyte/blob/971647a7c3a0d1287b9c0831bf36a714c4f51583/src/UI/Lumyte.UI.TextEditing/Compose.TextBox.cs) の `Compose.Definitions.TextBox.Text／OnTextChanged` である。

## 決定

検索欄の採用済みQueryを親の実行時要素に保持し、子は通常のTextBoxとButtonで構成する。入力変更と検索実行を別の通知にし、既存の入力接続と文字サービスを利用する。

### 利用者の変更前・変更後

以下はホスト構築を省略した宣言例である。Textの描画には借用するUiTextContext、テキスト入力にはUiEditorTextContextの文字サービスをホストから供給する。

変更前は利用側で操作を分けて組み立てる。

```csharp
using System;
using System.Collections.Generic;
using Lumyte.UI;
using Lumyte.UI.Controls;
using static Lumyte.UI.Compose;

static Widget Before(string query, Action<string> changed) =>
    TextBox(text: query, onTextChanged: change => changed(change.Text));
```

変更後は用途に合わせて次のAPIを使う。

```csharp
using System;
using System.Collections.Generic;
using Lumyte.UI;
using Lumyte.UI.Controls;
using static Lumyte.UI.Compose;

static Widget After(string query, Action<string> changed, Action<string> search) =>
    SearchBox(query: query, onQueryChanged: changed, onSearch: search,
        searchContent: () => Text(value: "検索"), clearContent: () => Text(value: "消去"));
```

### 値・操作・寿命の契約

Queryは単一行に正規化する。Enterと検索ボタンはOnSearchを呼び、確定本文の変更はOnQueryChangedを呼ぶ。EnterリピートとIME変換中は検索を開始しない。IsReadOnlyでは編集とクリアを禁止するが、検索は実行できる。

```csharp
SearchBox(query: "固定条件", isReadOnly: true, onSearch: Run,
    searchContent: () => Text(value: "検索"), clearContent: () => Text(value: "消去"));
```

`Run`は利用側の検索処理である。この例のQueryはボタンから検索できるが、クリアでは変化しない。新しい宣言は初期値を通知せず採用し、同じ宣言の再準備は編集中の値を保持する。再入で破棄・宣言置換された後は古い通知を出さない。

宣言や入力リストは利用中に並行変更しない。テンプレートは呼び出しごとに新しいWidgetを返す。子Buttonの外観は継承テーマを使い、独立したテーマ識別子を追加しない。

### 派生エディターの安全な本文再採用

本文が変わる外部更新では、以前の宣言値と同じ値へ戻す場合も入力セッションの終了・解放を待つ。基準の [`TextBoxElement.SynchronizeText`](https://github.com/ikihiki/Lumyte/blob/971647a7c3a0d1287b9c0831bf36a714c4f51583/src/UI/Lumyte.UI.TextEditing/TextBoxElement.cs) のsource同期経路を利用し、派生クラスが採用要求を予約する保護メソッドを追加する。保留中は旧セッションの本文通知を破棄し、検索やタグ確定を実行しない。

```csharp
// 派生エディターの採用commit内。Documentを直接書き換えない。
RequestApplicationTextAdoption();
```

現在の確定本文と同じ値を再宣言する場合は、未処理の変更を採用済みとして記録するだけで本文を編集せず、入力とフォーカスを維持する。それ以外の要求は次の安全な本文同期で消費する。OSによる終了通知を同期的だと仮定せず、タグ入力の本文リセットにも同じ経路を使う。

### API差分

公開する型の主な差分は次のとおりである。部品の宣言は `Lumyte.UI.Collections.Compose.Definitions`、レシピと値型は `Lumyte.UI.Controls` に追加する。

```diff
+public partial class SearchBox : Widget
+{
+    public string Query { get; set; } = string.Empty;
+    public Func<Widget>? SearchContent { get; set; } // 必須
+    public Func<Widget>? ClearContent { get; set; } // 必須
+    public bool IsReadOnly { get; set; }
+    public TextBoxStyle? EditorStyle { get; set; }
+    public Action<string>? OnQueryChanged { get; set; }
+    public Action<string>? OnSearch { get; set; }
+}
```

本文再採用用の保護APIも追加する。通常のTextBoxは明示的に要求しない限り従来の同期動作を維持する。

```diff
 public class TextBoxElement
 {
+    protected bool ApplicationTextAdoptionPending { get; }
+    protected void RequestApplicationTextAdoption();
 }
```

## 検討した代替案

- **debounceと非同期取得まで所有する案**: 検索基盤を統合できるが通信寿命とUI入力の責務が混ざるため、検索実行の通知に限定する。
- **利用側で毎回組み合わせる案**: 独自画面には適するが、標準的な配置と操作規則が重複するため、共通の宣言またはレシピを提供する。

## 結果と影響

既存の宣言と標準動作を変えず、新しい用途の宣言を選べる。入力接続、IME抑止、クリアの一度だけの通知、外部更新と同一宣言保持を検証する。検索結果取得と通信取消は利用側の責務である。
