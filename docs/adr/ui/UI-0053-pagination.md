# ADR-UI-0053: 有限のボタン窓でページを選択するPagination

- 状態: 採用
- 日付: 2026-12-19
- 基準コミット: `971647a7c3a0d1287b9c0831bf36a714c4f51583`

## 背景

一覧の利用者は大量のページでも前後移動と近隣ページの選択を行いたい。全ページ分のButtonを生成すると結果件数に応じて宣言数が増え続ける。

根拠は基準コミットの [`Compose.Button.cs`](https://github.com/ikihiki/Lumyte/blob/971647a7c3a0d1287b9c0831bf36a714c4f51583/src/UI/Lumyte.UI.Controls/Compose.Button.cs) の `Compose.Definitions.Button` である。

## 決定

Paginationの採用済みPageIndexを実行時要素で保持し、VisiblePagesで制限した近隣ボタンと前後ボタンだけを生成する。データ取得を所有せず、受理したページ変更を利用側に通知する。

### 利用者の変更前・変更後

以下はホスト構築を省略した宣言例である。Textの描画には借用するUiTextContext、テキスト入力にはUiEditorTextContextの文字サービスをホストから供給する。

変更前は利用側で操作を分けて組み立てる。

```csharp
using System;
using System.Collections.Generic;
using Lumyte.UI;
using Lumyte.UI.Controls;
using static Lumyte.UI.Compose;

static Widget Before(Action next) => Button(onClick: next)[Text(value: "次へ")];
```

変更後は用途に合わせて次のAPIを使う。

```csharp
using System;
using System.Collections.Generic;
using Lumyte.UI;
using Lumyte.UI.Controls;
using static Lumyte.UI.Compose;

static Widget After(int count, Action<int> changed) => Pagination(pageCount: count,
    pageTemplate: index => Text(value: (index + 1).ToString()),
    previousContent: () => Text(value: "前へ"), nextContent: () => Text(value: "次へ"),
    onPageChanged: changed);
```

### 値・操作・寿命の契約

PageCountと宣言のPageIndexは非負、VisiblePagesは1〜31で既定7とする。PageIndexは0始まりで採用時に範囲へ丸める。0件の採用済みPageIndexだけは-1を表し、前後ボタンは無効にする。

```csharp
Pagination(pageCount: 0, pageTemplate: index => Text(value: index.ToString()),
    previousContent: () => Text(value: "前へ"), nextContent: () => Text(value: "次へ"));
```

この例には選択ページがない。ユーザー操作は値が変わった後に一度だけ通知し、新しい宣言による範囲変更は通知しない。int.MaxValue件でも生成数はVisiblePagesと前後2個以内とする。

宣言や入力リストは利用中に並行変更しない。テンプレートは呼び出しごとに新しいWidgetを返す。子Buttonの外観は継承テーマを使い、独立したテーマ識別子を追加しない。

### API差分

公開する型の主な差分は次のとおりである。部品の宣言は `Lumyte.UI.Controls.Compose.Definitions`、レシピと値型は `Lumyte.UI.Controls` に追加する。

```diff
+public partial class Pagination : Widget
+{
+    public int PageCount { get; set; }
+    public int PageIndex { get; set; }
+    public int VisiblePages { get; set; } = 7;
+    public Func<int, Widget>? PageTemplate { get; set; } // 必須
+    public Func<Widget>? PreviousContent { get; set; } // 必須
+    public Func<Widget>? NextContent { get; set; } // 必須
+    public Action<int>? OnPageChanged { get; set; }
+}
```

## 検討した代替案

- **全ページを仮想化して横スクロールする案**: 任意ページへ到達できるが固定の前後移動とは操作が異なるため、有限窓を標準とする。
- **利用側で毎回組み合わせる案**: 独自画面には適するが、標準的な配置と操作規則が重複するため、共通の宣言またはレシピを提供する。

## 結果と影響

既存の宣言と標準動作を変えず、新しい用途の宣言を選べる。空結果、境界、巨大な件数、外部更新の通知抑止を検証する。件数の確定と取得競合の取消は利用側の責務である。
