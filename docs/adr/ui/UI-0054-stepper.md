# ADR-UI-0054: 表示位置と業務の完了条件を分離するStepper

- 状態: 採用
- 日付: 2026-12-19
- 基準コミット: `971647a7c3a0d1287b9c0831bf36a714c4f51583`

## 背景

複数段階の入力では現在の段階と前後の段階を同時に示したい。画面切替Buttonだけでは現在位置の強調と移動禁止の扱いを各画面で繰り返す。

根拠は基準コミットの [`Compose.TabView.cs`](https://github.com/ikihiki/Lumyte/blob/971647a7c3a0d1287b9c0831bf36a714c4f51583/src/UI/Lumyte.UI.Controls/Compose.TabView.cs) の `Compose.Definitions.TabView.SelectedKey` である。

## 決定

Stepperは段階の採用済みインデックスと表示用のStepContextを提供する。業務検証や履歴ではなく現在位置から求めた状態を渡し、画面内容と完了判定は利用側に残す。

### 利用者の変更前・変更後

以下はホスト構築を省略した宣言例である。Textの描画には借用するUiTextContext、テキスト入力にはUiEditorTextContextの文字サービスをホストから供給する。

変更前は利用側で操作を分けて組み立てる。

```csharp
using System;
using System.Collections.Generic;
using Lumyte.UI;
using Lumyte.UI.Controls;
using static Lumyte.UI.Compose;

static Widget Before(Action back) => Button(onClick: back)[Text(value: "戻る")];
```

変更後は用途に合わせて次のAPIを使う。

```csharp
using System;
using System.Collections.Generic;
using Lumyte.UI;
using Lumyte.UI.Controls;
using static Lumyte.UI.Compose;

static Widget After(IReadOnlyList<NavigationItem> steps, Action<int> changed) =>
    Stepper(items: steps, stepIndex: 1, allowFutureNavigation: false,
        stepTemplate: step => Text(value: step.Item.Label), onStepChanged: changed);
```

### 値・操作・寿命の契約

Itemsは128件以下、キーとラベルは非空、キーはOrdinal一意とする。StepIndexは非負で範囲へ丸め、空の採用状態は-1とする。現在段階は操作できず、IsReadOnlyではすべての移動を禁止する。AllowFutureNavigationは既定trueである。

```csharp
Stepper(items: new[] { new NavigationItem("a", "入力"), new NavigationItem("b", "確認") },
    stepTemplate: step => Text(value: step.IsCompleted ? "前：" + step.Item.Label : step.Item.Label),
    allowFutureNavigation: false);
```

初期位置0のこの例では先の確認へ移動できない。IsCompletedは現在位置より前であることだけを表し、検証済みを意味しない。OnStepChangedは操作で位置が変わった後に一度呼び、外部採用では呼ばない。

宣言や入力リストは利用中に並行変更しない。テンプレートは呼び出しごとに新しいWidgetを返す。子Buttonの外観は継承テーマを使い、独立したテーマ識別子を追加しない。

### API差分

公開する型の主な差分は次のとおりである。部品の宣言は `Lumyte.UI.Controls.Compose.Definitions`、レシピと値型は `Lumyte.UI.Controls` に追加する。

```diff
+public readonly record struct StepContext(NavigationItem Item, int Index, bool IsCurrent, bool IsCompleted);
+public partial class Stepper : Widget
+{
+    public IReadOnlyList<NavigationItem> Items { get; set; }
+    public int StepIndex { get; set; }
+    public bool AllowFutureNavigation { get; set; } = true;
+    public bool IsReadOnly { get; set; }
+    public Func<StepContext, Widget>? StepTemplate { get; set; } // 必須
+    public Action<int>? OnStepChanged { get; set; }
+}
```

## 検討した代替案

- **業務状態機械と検証を内蔵する案**: 完了条件をまとめられるが表示部品が業務を所有するため、移動と表示用状態だけを提供する。
- **利用側で毎回組み合わせる案**: 独自画面には適するが、標準的な配置と操作規則が重複するため、共通の宣言またはレシピを提供する。

## 結果と影響

既存の宣言と標準動作を変えず、新しい用途の宣言を選べる。現在・前・未来の表示状態、禁止された移動、キー検証、外部更新を検証する。戻った後の入力保持と未保存確認は利用側が管理する。
