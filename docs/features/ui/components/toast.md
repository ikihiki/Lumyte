# UI：通知（Toast）

保存完了などの結果を知らせます。

## 通知の内容

`Toast.Content()` に通知内容を置きます。

<!-- lumyte:example id=look-toast kind=drawing2d -->
```csharp
using Lumyte.Mathematics.Colors;
using Lumyte.UI;
using Lumyte.UI.Controls;
using static Lumyte.UI.Compose;

return UiPreview.WithLabels((light, dark) =>
    Toast(with: [Align.Center()])[
        Toast.Content()[Lumyte.UI.Media.UiTextContext.Provide(dark, Text(value: "保存しました"))]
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

`width` で通知の幅を変えます。

## テーマ・スタイルのリファレンス

この部品自身に登録できる専用Styleプロパティはありません。

| 項目 | 対応・適用先 |
| --- | --- |
| テーマ経由の設定 | 枠組み本体の専用ThemeKeyなし。 |
| 継承と適用範囲 | 同一Surface上の子が参照するTheme／Styleは継承されますが、本体の装飾を一括変更する登録はありません。 |
| 個別指定・制限 | Header・Content・Actions・Dismissの宣言で外観を指定します。そこに配置した標準ButtonはButtonStyle、Textは文字設定をそれぞれ参照します。 |

[テーマとStyleの解決順序](../styling/theme.md) ／ [文字設定の詳細](../styling/typography.md)

## 主なプロパティ

| 引数 | 既定値 | 役割 |
| --- | --- | --- |
| `onDismissRequested` | null | 閉鎖の要求 |
| `dismissName` | Dismiss notification | 閉じる操作の名前 |

## キーボードとアクセシビリティ

通知で作業中のフォーカスを奪わず、重要な結果には後から読める履歴も用意します。

## 注意点

返事が必要な削除確認には Dialog を使います。

## 関連部品

[保存通知を開閉する](../dialogs.md#example-try-toast) ／ [ToastHost](toast-host.md) ／ [Dialog](dialog.md) ／ [使い方を組み合わせる](../dialogs.md) ／ [部品一覧](../components.md)

[APIリファレンス](../api.md) · [`Lumyte.UI.Controls` の Toast 定義](../../../../src/UI/Lumyte.UI.Controls/Compose.Toast.cs)

<!-- docs:guide-examples -->

## 保存通知を開閉する

青いボタンを押すと通知が現れ、もう一度押すと閉じます。

<!-- lumyte:example id=try-toast kind=drawing2d -->
```csharp
using Lumyte.UI;
using Lumyte.Core.Time;
using Lumyte.Mathematics.Colors;
using Lumyte.UI.Controls;
using static Lumyte.UI.Compose;

var notices = new ToastController(new ManualClock());
ToastId id = default;
void Save()
{
    if (notices.CaptureSnapshot().Count == 0)
        id = notices.Enqueue(() => Toast()[
            Toast.Content()[Rectangle(width: 140, height: 24, fill: SRgba<float>.Green)]
        ], TimeSpan.Zero);
    else
        notices.Dismiss(id);
}

return UiPreview.Show(() => Stack(spacing: 12)[
    Button(width: 112, height: 40, automationName: "保存", onClick: Save)[
        Rectangle(fill: SRgba<float>.Blue)],
    ToastHost(notices, width: 220, height: 96)
], resource: notices);
```

<!-- lumyte:verify -->
```csharp
if (example.Record().Count == 0)
{
    throw new InvalidOperationException("Expected a visible initial drawing.");
}
example.MovePointer(new(45, 22));
example.Click();
if (example.Snapshot.Revision == 0 || example.Record().Count == 0)
{
    throw new InvalidOperationException("Expected the control to handle the click and render.");
}
```

[処理の結果を画面に残す](../components/button.md) — 後からもう一度見たい結果は画面内のラベルにも表示できます。

`Enqueue` の戻り値で閉じる対象を選びます。時間で閉じたい場合は正の表示時間を渡し、時計を進めて `Advance` を呼びます。
