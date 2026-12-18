# ADR-UI-0051: タグの採用状態と入力途中の本文を分けるTagInput

- 状態: 採用
- 日付: 2026-12-19
- 基準コミット: `971647a7c3a0d1287b9c0831bf36a714c4f51583`

## 背景

タグ入力を作る利用者は追加確定前の本文と確定後のタグを分けて保持する必要がある。TextBoxとWrapだけでは重複判定や削除操作を各画面で重複して実装する。

根拠は基準コミットの [`Compose.Wrap.cs`](https://github.com/ikihiki/Lumyte/blob/971647a7c3a0d1287b9c0831bf36a714c4f51583/src/UI/Lumyte.UI.Core/Compose.Wrap.cs) の `CoreCompose.Definitions.Wrap` である。

## 決定

有限の順序付きタグ集合を実行時要素で保持し、入力途中の本文は内部のTextBoxへ分ける。タグの表示と追加ボタンは利用側の新しいWidgetを受け取り、既存ButtonとWrapで配置する。

### 利用者の変更前・変更後

以下はホスト構築を省略した宣言例である。Textの描画には借用するUiTextContext、テキスト入力にはUiEditorTextContextの文字サービスをホストから供給する。

変更前は利用側で操作を分けて組み立てる。

```csharp
using System;
using System.Collections.Generic;
using Lumyte.UI;
using Lumyte.UI.Controls;
using static Lumyte.UI.Compose;

static Widget Before(string draft) => TextBox(text: draft);
```

変更後は用途に合わせて次のAPIを使う。

```csharp
using System;
using System.Collections.Generic;
using Lumyte.UI;
using Lumyte.UI.Controls;
using static Lumyte.UI.Compose;

static Widget After(IReadOnlyList<string> tags, Action<IReadOnlyList<string>> changed) =>
    TagInput(tags: tags, onTagsChanged: changed, maxTags: 32,
        tagTemplate: tag => Text(value: tag), addContent: () => Text(value: "追加"));
```

### 値・操作・寿命の契約

Tagsは採用時にコピーし、空文字、前後空白、改行、Ordinal比較の重複を拒否する。MaxTagsは1〜1024、既定32であり、初期件数が超過する宣言も拒否する。ユーザー追加時は本文をTrimし、空、重複、上限では本文を消さず通知しない。

```csharp
TagInput(tags: new[] { "red" }, maxTags: 1,
    tagTemplate: tag => Text(value: tag), addContent: () => Text(value: "追加"));
```

この例ではredを削除するまで新しい値を追加できない。Enterと追加ボタンは変換中でなければ追加し、空の本文でBackspaceを押すと最後のタグを削除する。IsReadOnlyはすべての編集を禁止する。新しい宣言はタグを通知せず採用して本文を空にし、同じ宣言の再準備は両方を保持する。

宣言や入力リストは利用中に並行変更しない。テンプレートは呼び出しごとに新しいWidgetを返す。子Buttonの外観は継承テーマを使い、独立したテーマ識別子を追加しない。

### API差分

公開する型の主な差分は次のとおりである。部品の宣言は `Lumyte.UI.Collections.Compose.Definitions`、レシピと値型は `Lumyte.UI.Controls` に追加する。

```diff
+public partial class TagInput : Widget
+{
+    public IReadOnlyList<string> Tags { get; set; }
+    public Func<string, Widget>? TagTemplate { get; set; } // 必須
+    public Func<Widget>? AddContent { get; set; } // 必須
+    public int MaxTags { get; set; } = 32;
+    public bool IsReadOnly { get; set; }
+    public TextBoxStyle? EditorStyle { get; set; }
+    public Action<IReadOnlyList<string>>? OnTagsChanged { get; set; }
+}
```

## 検討した代替案

- **任意のオブジェクトをタグとして受け取る案**: 汎用性は増すが等値判定と入力文字列への変換が曖昧になるため、Ordinal一意の文字列に限定する。
- **利用側で毎回組み合わせる案**: 独自画面には適するが、標準的な配置と操作規則が重複するため、共通の宣言またはレシピを提供する。

## 結果と影響

既存の宣言と標準動作を変えず、新しい用途の宣言を選べる。入力接続による確定、拒否時の本文保持、削除、コピー、外部更新、読み取り専用を検証する。大量候補の検索や自動補完、タグ間のドラッグは含めない。
