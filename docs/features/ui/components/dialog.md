# UI：ダイアログ（Dialog）

削除などの操作の前に確認を求めます。

## 確認画面の中身

`DialogContent.Actions()` に操作を並べます。

<!-- lumyte:example id=look-dialog kind=drawing2d -->
```csharp
using Lumyte.Mathematics.Colors;
using Lumyte.UI;
using Lumyte.UI.Controls;
using static Lumyte.UI.Compose;

return UiPreview.WithLabels((light, dark) =>
    DialogContent(width: 230, height: 84, with: [Align.Center()])[
        DialogContent.Header()[Lumyte.UI.Media.UiTextContext.Provide(dark, Text(value: "下書きを削除しますか？"))],
        DialogContent.Content()[Lumyte.UI.Media.UiTextContext.Provide(dark, Text(value: "この操作は元に戻せません。"))],
        DialogContent.Actions()[Stack(orientation: UiOrientation.Horizontal, spacing: 12)[
            Button(width: 92, height: 36)[
                Button.Background()[Rectangle(fill: new SRgba<float>(0.65f, 0.14f, 0.22f, 1))],
                Text(value: "削除", with: [Align.Center()])],
            Button(width: 110, height: 36)[
                Lumyte.UI.Media.UiTextContext.Provide(dark, Text(value: "キャンセル", with: [Align.Center()]))]]]
    ]);
```

<!-- lumyte:verify -->
```csharp
if (example.Record().Count == 0)
{
    throw new InvalidOperationException("Expected a visible control.");
}
```

## Playground

`isOpen` で確認画面を開閉できます。

見本では内容を同じキャンバス内に配置します。ネイティブウィンドウやモーダル入力は扱いません。

## テーマ・スタイルのリファレンス

この部品自身に登録できる専用Styleプロパティはありません。

| 項目 | 対応・適用先 |
| --- | --- |
| テーマ経由の設定 | ホスト環境と内容のTheme／Styleを継承。 |
| 継承と適用範囲 | 独立した内容Surfaceの内部ルートへ、所有元のホスト文字サービス・テーマ・外側Styleを引き継いで作成します。 |
| 個別指定・制限 | 本体専用の背景色・角丸ThemeKeyはありません。内容側のText・Buttonが設定を参照し、子の局所Styleを重ねられます。`presentation` やモーダル等の挙動はテーマとは独立です。開いている内容の動的更新は、通常の宣言更新経路で行います。 |

[テーマとStyleの解決順序](../styling/theme.md) ／ [文字設定の詳細](../styling/typography.md)

## 主なプロパティ

| 引数 | 既定値 | 役割 |
| --- | --- | --- |
| `isOpen` | false | 開く要求 |
| `isModal` | true | 背後の操作を抑止 |
| `closeOnEscape` | true | Escape で閉じる要求を発生 |
| `closeOnOutsidePress` | false | 外側を押したときの閉鎖要求 |

## キーボードとアクセシビリティ

誤操作を避けるためキャンセルに初期フォーカスを置き、閉じたら元の操作へ戻します。

## 注意点

DialogContent 単独はモーダルではありません。[ホスト付きの実装と検証](../dialogs.md)では別の surface を開きます。

## 関連部品

[削除するか確認する](../dialogs.md#example-try-dialog) ／ [DialogContent](dialog-content.md) ／ [Toast](toast.md) ／ [Popup](popup.md) ／ [使い方を組み合わせる](../dialogs.md) ／ [部品一覧](../components.md)

[APIリファレンス](../api.md) · [`Lumyte.UI.Windowing` の Dialog 定義](../../../../src/UI/Lumyte.UI.Windowing/Compose.Dialog.cs)

<!-- docs:guide-examples -->

## 削除するか確認する

「削除」か「キャンセル」を選びます。ここでは DialogContent の中の動作を試します。背後への入力抑止やフォーカス復帰は、下のホスト付きの例で実行します。

<!-- lumyte:example id=try-dialog kind=drawing2d -->
```csharp
using Lumyte.Mathematics.Colors;
using Lumyte.Signals;
using Lumyte.UI.Controls;
using Lumyte.UI;
using static Lumyte.UI.Compose;

var answer = Signal.Create("");

return UiPreview.WithText(font => answer.Value != ""
    ? Text(value: answer.Value)
    : DialogContent()[
        DialogContent.Header()[Text(value: "下書きを削除しますか？")],
        DialogContent.Content()[Text(value: "この操作は元に戻せません。")],
        DialogContent.Actions()[Stack(orientation: UiOrientation.Horizontal, spacing: 12)[
            Button(width: 96, height: 40, onClick: () => answer.Value = "削除しました")[
                Button.Background()[Rectangle(fill: new SRgba<float>(0.65f, 0.14f, 0.22f, 1))],
                Text(value: "削除", with: [Align.Center()])],
            Button(width: 120, height: 40, onClick: () => answer.Value = "下書きを残しました")[
                Text(value: "キャンセル", with: [Align.Center()])]]]
    ]);
```

<!-- lumyte:verify -->
```csharp
if (example.Record().Count == 0)
{
    throw new InvalidOperationException("Expected a visible initial drawing.");
}
```

[通知だけを出す](../components/toast.md) — 回答が必要でない場合は画面を占有せずに結果を伝えます。

実際のアプリでは `Dialog(key: "draft", title: "削除", isOpen: open.Value, onCloseRequested: _ => open.Value = false)[content]` のように宣言します。閉じる要求と終了後の `onClosed` を分けます。
