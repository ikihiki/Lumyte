# ADR-UI-0055: 操作列と常設メッセージを通常Widgetのレシピとして提供する

- 状態: 採用
- 日付: 2026-12-19
- 基準コミット: `971647a7c3a0d1287b9c0831bf36a714c4f51583`

## 背景

画面作成者は操作を並べるToolbarと状態を示すStatusBar、結果を残すAlert／MessageBannerを必要とする。基準時点のFlexとButtonで表現できるため、専用の入力所有を増やす必要はない。

根拠は基準コミットの [`Compose.Flex.cs`](https://github.com/ikihiki/Lumyte/blob/971647a7c3a0d1287b9c0831bf36a714c4f51583/src/UI/Lumyte.UI.Core/Compose.Flex.cs) の `CoreCompose.Definitions.Flex` である。

## 決定

ControlRecipesに通常Widgetを返す関数を追加し、共通の配置と意味を利用側が選べるようにする。表示寿命や操作結果の状態は所有せず、既存Buttonの入力・フォーカス規則をそのまま利用する。

### 利用者の変更前・変更後

以下はホスト構築を省略した宣言例である。Textの描画には借用するUiTextContext、テキスト入力にはUiEditorTextContextの文字サービスをホストから供給する。

変更前は利用側で操作を分けて組み立てる。

```csharp
using System;
using System.Collections.Generic;
using Lumyte.UI;
using Lumyte.UI.Controls;
using static Lumyte.UI.Compose;

static Widget Before(Widget action) => Flex(orientation: UiOrientation.Horizontal, spacing: 8)[action];
```

変更後は用途に合わせて次のAPIを使う。

```csharp
using System;
using System.Collections.Generic;
using Lumyte.UI;
using Lumyte.UI.Controls;
using static Lumyte.UI.Compose;

static Widget After(Widget action, Widget status, Widget message) => Stack(spacing: 8)[
    ControlRecipes.Toolbar(action), ControlRecipes.StatusBar(status),
    ControlRecipes.MessageBanner(message, MessageSeverity.Success)];
```

### 値・操作・寿命の契約

ToolbarとStatusBarは新しい子Widget配列を水平Flexへ置く。MessageBannerは本文と任意のaction／dismiss、severityに応じた色線をGroupへ置き、AlertはWarningの短縮形とする。nullの本文・配列要素、不正severity、非有限または範囲外のアクセント色を拒否する。

```csharp
ControlRecipes.Alert(Text(value: "変更は未保存です"), dismiss: Button(onClick: Close)[Text(value: "閉じる")]);
```

`Close`は利用側で表示状態を変更する処理であり、レシピが自動的に消えるわけではない。タイマー、モーダル化、OS読み上げは行わず、通常のTab移動を用いる。長い本文や操作列の高さ・スクロールも利用側で指定する。

宣言や入力リストは利用中に並行変更しない。テンプレートは呼び出しごとに新しいWidgetを返す。子Buttonの外観は継承テーマを使い、独立したテーマ識別子を追加しない。

### API差分

公開する型の主な差分は次のとおりである。部品の宣言は `Lumyte.UI.Controls.Compose.Definitions`、レシピと値型は `Lumyte.UI.Controls` に追加する。

```diff
+public enum MessageSeverity { Information, Success, Warning, Error }
+public static class ControlRecipes
+{
+    public static Widget Toolbar(params Widget[] actions);
+    public static Widget StatusBar(params Widget[] parts);
+    public static Widget MessageBanner(Widget message, MessageSeverity severity = MessageSeverity.Information,
+        Widget? action = null, Widget? dismiss = null, SRgba<float>? accent = null);
+    public static Widget Alert(Widget message, Widget? action = null, Widget? dismiss = null);
+}
```

## 検討した代替案

- **専用の実行時要素と通知サービスを持つ案**: 自動消去や専用キー操作を提供できるが既存のFlexとButtonで足りる用途に過剰な状態を増やすため、レシピとする。
- **利用側で毎回組み合わせる案**: 独自画面には適するが、標準的な配置と操作規則が重複するため、共通の宣言またはレシピを提供する。

## 結果と影響

既存の宣言と標準動作を変えず、新しい用途の宣言を選べる。通常のキー操作、明示的なdismiss、Signalによる表示切替を検証する。toolbar専用のroving focusやalertのOSロールは含めず、必要なアプリケーションが別途用意する。
