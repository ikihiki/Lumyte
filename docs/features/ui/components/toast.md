# UI：通知（Toast）

保存完了などの結果を知らせます。

## Playground

`Toast.Content()` に通知内容を置きます。`width` で通知の幅を変えます。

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

## テーマ・スタイルのリファレンス

`ControlSurfaceStyle.ToastKey` をTheme／UiStyleへ登録するか、
`Toast(style: new ControlSurfaceStyle { ... })` で個別に上書きします。

| 項目 | 対応・適用先 |
| --- | --- |
| `Background` | 本体の背景領域の通常色。未登録では透明。 |
| `HoverBackground`・`PressedBackground` | Expander／TabItemの見出しの状態色。 |
| `SelectedBackground` | TabItemの選択状態色。 |
| `DisabledBackground` | 無効状態の面色。 |
| `BorderColor`・`BorderWidth` | 本体の背景領域の内側枠。既定の太さは0。 |
| `CornerRadius` | 本体の背景領域の角丸。 |
| 各プロパティの `Token` 接尾辞 | 型付きトークンでThemeの値を参照。 |

解決順はTheme → UiStyle → 直接のstyle引数です。nullの項目だけを外側から継承します。
色は0〜1、寸法は有限・非負です。値だけを保持し、フォントやGPU資源を所有しません。
Themeを明示しなくても `StandardThemes.Light` の配色と4論理単位の角丸が適用されます。`ModernThemes` も同じ共有トークンを参照します。旧外観は `LegacyThemes` で選択できます。
子のスロットはそのまま上に描画され、独自の不透明な背景はテーマ背景を覆います。
テーマの変更は既存Elementの描画へ反映しますが、余白・入力・内容の配置は変更しません。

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
