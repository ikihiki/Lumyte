# UI：スイッチ（Switch）

通知など、切り替えると即座に反映される二択です。まとめて保存する選択には CheckBox が向きます。

## 通知を切り替える

左のスイッチを押し、下の文字とつまみの両方を見てください。

<!-- lumyte:example id=notifications kind=drawing2d -->
```csharp
using Lumyte.Signals;
using Lumyte.UI;
using static Lumyte.UI.Compose;
using static Lumyte.UI.Controls.Compose;
using static Lumyte.UI.Media.Compose;

var notify = Signal.Create(false);

return UiPreview.WithText(font =>
    Stack(spacing: 12, with: [Padding.All(16)])[
        Switch(isOn: notify.Value, onChanged: value => notify.Value = value,
            height: 36, automationName: "通知を有効にする")[
            Text(value: "通知を有効にする", layoutProvider: font)],
        Text(value: notify.Value ? "通知：オン" : "通知：オフ", layoutProvider: font)
    ]);
```

<!-- lumyte:verify -->
```csharp
if (example.Record().Count == 0)
{
    throw new InvalidOperationException("Expected a visible initial drawing.");
}
example.MovePointer(new(33, 34));
example.Click();
if (example.Snapshot.Revision == 0 || example.Record().Count == 0)
{
    throw new InvalidOperationException("Expected the control to handle the click and render.");
}
```

## 利用できない設定を示す

利用条件を満たさないときは、オフのまま理由を添えます。

<!-- lumyte:example id=locked kind=drawing2d -->
```csharp
using Lumyte.UI;
using static Lumyte.UI.Compose;
using static Lumyte.UI.Controls.Compose;
using static Lumyte.UI.Media.Compose;

return UiPreview.WithText(font =>
    Stack(spacing: 12, with: [Padding.All(16)])[
        Switch(isEnabled: false, automationName: "自動同期")[
            Text(value: "自動同期", layoutProvider: font)],
        Text(value: "ログインが必要です", layoutProvider: font)
    ]);
```

<!-- lumyte:verify -->
```csharp
if (example.Record().Count == 0)
{
    throw new InvalidOperationException("Expected a visible initial drawing.");
}
```

## バリエーションを試す

[通知と音量を同じ画面に置く](../tutorial/inputs.md) — 別の項目を変更しても通知の状態を保つ例です。

## 状態とイベント

`isOn` で状態を渡し、`onChanged` で通知された新しい値を保存します。手動で再反転しません。

## 主なプロパティ

| 引数 | 既定値 | 役割 |
| --- | --- | --- |
| `isOn` | false | 有効かどうか |
| `onChanged` | null | 変更後の bool を受け取る |
| `markSize` | 18 | マークの基準寸法 |
| `gap` | 6 | ラベルまでの間隔 |

## キーボードとアクセシビリティ

フォーカスして Space で切り替えます。ラベルは「通知を有効にする」のように固定し、状態を別に読み取れるようにします。

## 注意点

未決定を含む三状態は表せません。三状態には CheckBox を使います。

## 関連項目

[CheckBox](check-box.md) ／ [ToggleButton](toggle-button.md) ／ [Slider](slider.md) ／ [使い方を組み合わせる](../controls.md) ／ [部品一覧](../components.md)

[APIリファレンス](../api.md) · [`Lumyte.UI.Controls` の Switch 定義](../../../../src/UI/Lumyte.UI.Controls/Compose.Switch.cs)
