# UI：Alert／MessageBanner：結果を残して伝える

専用の入力処理を増やさず、既存のレイアウトとButtonを組み合わせる公開レシピである。

## 実行例

Signalは画面構築の外で一度作り、再描画でも保持する。プレビューは文字サービスとUIホストを所有し、子Widgetから借用する。

<!-- lumyte:example id=persistent-message kind=drawing2d -->
```csharp
using Lumyte.Signals;
using Lumyte.UI;
using Lumyte.UI.Controls;
using static Lumyte.UI.Compose;

var visible = Signal.Create(true);
return UiPreview.WithText(font =>
    Stack(width: 304, height: 160, spacing: 8)[
        visible.Value
            ? ControlRecipes.MessageBanner(Text(value: "保存しました"), MessageSeverity.Success,
                dismiss: Button(width: 48, height: 28, onClick: () => visible.Value = false)[Text(value: "閉じる")])
            : Text(value: "通知を閉じました", height: 44),
        ControlRecipes.Alert(Text(value: "変更は未保存です")),
        Button(width: 112, height: 28, onClick: () => visible.Value = true)[Text(value: "再表示")]]);
```

<!-- lumyte:verify -->
```csharp
if (example.Record().Count == 0) throw new InvalidOperationException("Expected recipe drawing.");
example.MovePointer(new(264, 20));
example.Click();
if (example.Record().Count == 0 || example.Snapshot.Revision != 1) throw new InvalidOperationException("Expected explicit dismissal.");
```

## 契約と使い分け

`MessageBanner(message, severity, action, dismiss, accent)` は本文、任意のアクション、閉じるWidgetを持つ常設のGroupを作る。`Alert(message, action, dismiss)` はWarningの短縮形である。どちらも新しい子宣言を渡す。

`MessageSeverity` はInformation／Success／Warning／Error。既定のアクセント色はそれぞれ青／緑／黄／赤である。`accent` に0〜1の有限成分を持つ直線アルファsRGB色を渡して上書きできる。不正なseverityと色は拒否する。本文・操作ボタンの外観は既存のText／Buttonの継承テーマで決める。親は全周に8のPaddingと幅4の色線を持つ。

閉じるボタンを渡しても自動的には非表示にしない。上の例のようにSignalを利用側で更新する。時間による自動消去、フォーカスの強制移動、モーダル化、OSのalert／live region読み上げは行わない。重要な意味は色だけに頼らず、本文にも記す。

長い本文の折り返しと必要な高さは利用側で指定する。時間制の報告は[Toast](../components/toast.md)、操作を遮る確認は[Dialog](../components/dialog.md)を使う。

## 関連

- [レシピ集](../recipes.md)
- [状態とイベント](../concepts/state.md)
- [部品カタログ](../components.md)

## ソース

- `src/UI/Lumyte.UI.Controls/ControlRecipes.cs`
