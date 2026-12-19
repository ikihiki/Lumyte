# UI：Toolbar／StatusBar：操作と状態を並べる

専用の入力処理を増やさず、既存のレイアウトとButtonを組み合わせる公開レシピである。

## 実行例

Signalは画面構築の外で一度作り、再描画でも保持する。プレビューは文字サービスとUIホストを所有し、子Widgetから借用する。

<!-- lumyte:example id=toolbar-status kind=drawing2d -->
```csharp
using Lumyte.Signals;
using Lumyte.UI;
using Lumyte.UI.Controls;
using static Lumyte.UI.Compose;

var count = Signal.Create(0);
return UiPreview.WithText(font =>
    Stack(width: 304, height: 120, spacing: 12)[
        ControlRecipes.Toolbar(
            Button(width: 96, height: 32, onClick: () => count.Value++)[Text(value: "追加")],
            Button(width: 96, height: 32, onClick: () => count.Value = 0)[Text(value: "リセット")]),
        ControlRecipes.StatusBar(Text(value: $"件数：{count.Value}", height: 28))]);
```

<!-- lumyte:verify -->
```csharp
if (example.Record().Count == 0) throw new InvalidOperationException("Expected recipe drawing.");
example.MovePointer(new(40, 16));
example.Click();
if (example.Record().Count == 0 || example.Snapshot.Revision != 1) throw new InvalidOperationException("Expected toolbar command.");
```

## 契約と使い分け

`ControlRecipes.Toolbar(params Widget[])` は操作Widgetを、`StatusBar(params Widget[])` は状態Widgetを、間隔8の水平Flexへ並べる。子は呼び出しごとに新しい宣言を渡す。空の配列も許可するがnull要素は拒否する。

操作の結果は利用側のSignalに保存する。レシピはデータ取得・保存・タイマーを実行しない。長い内容の折り返しやスクロールは外側のレイアウトで決める。

通常のButtonによるTab移動とEnter操作を使う。親はGroupであり、OSのtoolbar専用ロールや左右矢印のroving focusは保証しない。状態変更のOS読み上げも自動実行しない。

## 関連

- [レシピ集](../recipes.md)
- [状態とイベント](../concepts/state.md)
- [部品カタログ](../components.md)

## ソース

- `src/UI/Lumyte.UI.Controls/ControlRecipes.cs`
