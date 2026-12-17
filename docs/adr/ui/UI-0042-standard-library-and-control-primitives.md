# ADR-UI-0042: 標準 UI の集約と外観に依存しない Element 基盤

- 状態: 採用
- 日付: 2026-12-17
- 基準コミット: `bc3748197c1634581ad6462f97db3f1d2a2245b6`
- 変更関係: 一部変更
- 変更元: [UI-0002](UI-0002-widget-tree-and-composition.md#決定)、[UI-0028](UI-0028-selection-controls-and-shared-activation.md#決定)、[UI-0038](UI-0038-typed-template-slots.md#決定)
- 変更対象: プロジェクトの依存方向、標準部品の入口、操作と標準描画の分離、テーマ値の提供
- 継続する判断: 宣言と実体の分離、型と key による保持、一方向レイアウト、通常入力と Automation の共通経路、表示領域の所有権

## 背景

標準の見た目と異なる部品を作る利用者は、入力、capture、フォーカスと Automation を再実装せずに表示だけを定義したい。基準コードでは UI の基盤と Button が同じプロジェクトにあり、選択部品と Slider の共通 Element も標準の色と描画を含むため、外観に依存しない再利用境界が明確ではない。

基準コミットの `src/UI/Lumyte.UI/Lumyte.UI.csproj`、`src/UI/Lumyte.UI/ButtonElement.Input.cs`、`src/UI/Lumyte.UI.Controls/SelectionControlElement.cs`、`src/UI/Lumyte.UI.Controls/SliderElementBase.cs` を比較元とする。

## 決定

`Lumyte.UI` を標準 UI の集約プロジェクトとし、基盤を `Lumyte.UI.Core`、外観に依存しない部品の共通 Element を `Lumyte.UI.ControlPrimitives` に分離する。標準の表示付き部品は Controls などの所有モジュールに置き、独自部品と同じ共通動作を使う。

### 利用者の変更前・変更後

変更前は基本部品と追加部品で構築入口が分かれる。次は基準コードでチェック部品と Button を並べる例である。

```csharp
using Lumyte.UI;
using static Lumyte.UI.Compose;
using static Lumyte.UI.Controls.Compose;

var root = Stack()[Button(onClick: Save), CheckBox()];
```

変更後は集約だけを参照し、標準部品を同じ入口から構築する。`Save` の実装と Surface への接続はアプリが所有し、ここでは省略する。

```csharp
using Lumyte.UI;
using static Lumyte.UI.Compose;

var root = Stack()[Button(onClick: Save), CheckBox()];
```

独自部品は通常の表示付き部品として並べる。操作だけを担当する Widget や Headless の親ノードを UI 定義へ追加しない。

### プロジェクトと型の所有

集約は Core、Controls、Media、TextEditing、Collections と Styling を参照する。環境依存の Window、ブラウザーと GPU ホストは集約へ無条件に含めず、下位モジュールから集約への参照を禁止する。

- `Widget` は Core が所有する通常の `Lumyte.UI.Widget` とする。
- Core の低レベル構築入口は `CoreCompose` とし、標準入口の `Compose` と同名の型を別アセンブリへ重複定義しない。
- 集約の生成器は元の factory delegate と関数へ委譲する。標準部品は `ComposableAttribute.ExtensionsNamespace` で Slot と操作の拡張を `Lumyte.UI` へ一度だけ生成し、集約側には複製しない。返却する宣言型、ジェネリック制約、既定値と呼出位置属性を保持する。
- 宣言型を直接指定する場合は所有モジュールの `Compose.Definitions` または `CoreCompose.Definitions` を使用する。集約内に同名の派生宣言を作らない。

### 外観に依存しない動作

Button、選択部品と Slider の共通 Element は、それぞれの操作、状態と幾何を所有する。標準の色とマーク描画は Controls 側に残し、共通基盤から Styling や Controls を参照しない。

独自 Button の Element は `ButtonElementBase<TWidget>` を継承し、最新宣言の callback、内容 Slot、レイアウトと描画を定義する。共通基盤がポインターとキーの認識、capture と Automation を担当する。実行状態は Element ごとに独立し、共有するのは実装だけである。

表示用の `ButtonVisualState` は読み取り専用の値とする。hover は Surface の通常の hit test から計算し、通常配送と判定結果を共有する。切断された実体の hover 参照を解除し、装飾に別の入力対象や Automation ID を追加しない。hover の利用者フックが失敗しても、取消、解放、フォーカス喪失に必要な capture の解除を実行し、複数の失敗は併記する。

### テーマと個別の外観

`UiTheme` は色トークンと型付きキーによる部品設定を保持する不変のスナップショットとする。登録する独自設定も不変として扱い、Widget、Element、フォントや GPU 資源の所有権を持ち込まない。

以下の変更後の例は、暗いテーマの Button の角丸だけを共通指定する。

```csharp
using Lumyte.UI;
using Lumyte.UI.Controls;
using Lumyte.UI.Styling;
using static Lumyte.UI.Compose;

var theme = StandardThemes.Dark.With(
    ButtonStyle.ThemeKey,
    new ButtonStyle { CornerRadius = 8 });
var root = Theme(theme)[Button(onClick: Save)];
```

`Theme(theme)[content]` は既存 Context に提供値を付加し、表示ノードを追加しない。最も近いテーマを使い、別 Surface には明示的に提供する。標準 Button のテーマ未指定時は標準の明るいテーマを使用する。

Button はテーマの部品設定に個別の `Style` の指定済み値を重ねる。背景 Slot を明示した場合は、空の指定も含めて標準背景を描かない。個別の ButtonStyle を子へコピーしない。文字の表示は明示的な文字 provider を借用する既存契約を維持する。

色と外観値は準備時に検証し、失敗した新しい宣言と設定を部分公開しない。テーマ環境の変更で必要な更新を無効化するが、同じ型と key の Element、フォーカスと成立途中の操作は既存規則に従って保持する。

標準 Button の通常の保持描画は、外観、幾何と状態の変更時に無効化する。相手の宣言だけでは異なる Surface のテーマを照合できないため、標準 Button の Surface 間の遷移 capture 再利用は許可しない。

### 標準表示と寸法

Button の Filled、Outlined、Text は表示だけを変更する。サイズ未指定の Auto は従来の内容寸法を保ち、Small、Medium、Large は標準の余白を付ける。明示的な背景 Slot は既存の配置を維持し、標準の余白を追加しない。

### API 差分

主要な所有境界は以下の追加・移動で表す。

```csharp
// Core が所有する公開基底型。
public abstract partial class Widget { }

// ControlPrimitives が所有し、標準と独自の実装が利用する。
public abstract class ButtonElementBase<TWidget>(TWidget widget) : UiElement<TWidget>(widget)
    where TWidget : Widget { }
public abstract class SelectionElementBase<TWidget>(TWidget widget) : UiElement<TWidget>(widget)
    where TWidget : Widget { }
public abstract class SliderInteractionElementBase<TWidget>(TWidget widget) : UiElement<TWidget>(widget)
    where TWidget : Widget { }
```

この抜粋は型の所有と制約を示し、メンバーを省略する。`ButtonElementBase<TWidget>` の実装側は `Click` と `ContentSlot` を提供する。基盤は表示を固定せず、標準の `ButtonElement` も同じ基底を使用する。

## 検討した代替案

- Headless の Widget に表示を注入する方式は操作実装を共有できるが、機能だけの部品が利用者の UI 定義に現れるため採用しない。
- 標準部品を継承して外観を変更する方式は簡単だが、独自部品が標準の表示構造へ依存するため共通基盤の代わりにはしない。
- 標準表示のソース取り込みは直接編集できるが、標準部品をパッケージとして利用する目的には必要ない。

## 結果と影響

通常のアプリは集約を参照して標準部品を使用し、独自部品の作者だけが低レベルの基盤を意識する。型の所有アセンブリと基底 Widget の完全修飾名が変わるため、既存コードは再コンパイルと型参照の移行が必要である。

既存の入力、レイアウト、共有宣言とテンプレート所有権は維持する。CSS のセレクター、詳細度、任意プロパティの自動継承を導入せず、部品ごとの明示的な外観解決を使う。
