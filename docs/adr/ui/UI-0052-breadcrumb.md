# ADR-UI-0052: 経路の表示と画面移動を分離するBreadcrumb

- 状態: 採用
- 日付: 2026-12-19
- 基準コミット: `971647a7c3a0d1287b9c0831bf36a714c4f51583`

## 背景

階層画面の利用者は現在位置と祖先への移動を同時に示したい。Buttonを毎回並べるだけでは末尾を現在位置とする扱いや安定したキーによる通知が重複する。

根拠は基準コミットの [`Compose.Button.cs`](https://github.com/ikihiki/Lumyte/blob/971647a7c3a0d1287b9c0831bf36a714c4f51583/src/UI/Lumyte.UI.Controls/Compose.Button.cs) の `Compose.Definitions.Button.OnClick` である。

## 決定

末尾を現在位置とする有限の経路をコピーして保持するBreadcrumbを追加する。祖先のButtonはキーを通知するだけとし、画面遷移と新しい経路の決定は利用側に残す。

### 利用者の変更前・変更後

以下はホスト構築を省略した宣言例である。Textの描画には借用するUiTextContext、テキスト入力にはUiEditorTextContextの文字サービスをホストから供給する。

変更前は利用側で操作を分けて組み立てる。

```csharp
using System;
using System.Collections.Generic;
using Lumyte.UI;
using Lumyte.UI.Controls;
using static Lumyte.UI.Compose;

static Widget Before(Action goHome) => Button(onClick: goHome)[Text(value: "Home")];
```

変更後は用途に合わせて次のAPIを使う。

```csharp
using System;
using System.Collections.Generic;
using Lumyte.UI;
using Lumyte.UI.Controls;
using static Lumyte.UI.Compose;

static Widget After(Action<string> navigate) => Breadcrumb(
    items: new[] { new NavigationItem("home", "Home"), new NavigationItem("page", "Page") },
    itemTemplate: item => Text(value: item.Label), onNavigate: navigate);
```

### 値・操作・寿命の契約

Itemsは128件以下、キーとラベルは非空、キーはOrdinalで一意とする。空の経路は許可する。現在位置の末尾Buttonは無効にし、祖先を押したときだけOnNavigateへコピー済みキーを通知する。

```csharp
Breadcrumb(items: Array.Empty<NavigationItem>(), itemTemplate: item => Text(value: item.Label));
```

この例では移動先がない。ItemTemplateは毎回新しいWidgetを返す。省略記号、長経路のスクロール、URL生成を暗黙に行わず、必要なら外側の配置と経路の入力で決める。

宣言や入力リストは利用中に並行変更しない。テンプレートは呼び出しごとに新しいWidgetを返す。子Buttonの外観は継承テーマを使い、独立したテーマ識別子を追加しない。

### API差分

公開する型の主な差分は次のとおりである。部品の宣言は `Lumyte.UI.Controls.Compose.Definitions`、レシピと値型は `Lumyte.UI.Controls` に追加する。

```diff
+public sealed record NavigationItem(string Key, string Label);
+public partial class Breadcrumb : Widget
+{
+    public IReadOnlyList<NavigationItem> Items { get; set; }
+    public Func<NavigationItem, Widget>? ItemTemplate { get; set; } // 必須
+    public Action<string>? OnNavigate { get; set; }
+}
```

## 検討した代替案

- **URLルーターと経路解決を内蔵する案**: 遷移の記述は減るがUIとナビゲーション基盤を結合するため、キーの通知だけとする。
- **利用側で毎回組み合わせる案**: 独自画面には適するが、標準的な配置と操作規則が重複するため、共通の宣言またはレシピを提供する。

## 結果と影響

既存の宣言と標準動作を変えず、新しい用途の宣言を選べる。コピーした経路、末尾の操作抑止、重複キー拒否、祖先キーの通知を検証する。Buttonの通常フォーカスを利用し、OSの専用breadcrumbロールは保証しない。
