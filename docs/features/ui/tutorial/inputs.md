# UI：5. 入力部品を追加する

設定画面を作る · 5 / 8

通知と音量をそれぞれ専用の部品に置き換えます。このページだけで試せます。

## 操作と結果

スイッチを押してから、スライダーの右端を押します。通知はオンのまま、音量だけが変わります。

<!-- lumyte:example id=settings-inputs kind=drawing2d -->
```csharp
using Lumyte.Signals;
using Lumyte.UI;
using static Lumyte.UI.Compose;
using static Lumyte.UI.Controls.Compose;
using static Lumyte.UI.Media.Compose;

var notify = Signal.Create(false);
var volume = Signal.Create(65d);

return UiPreview.WithText(font =>
    Stack(spacing: 12, with: [Padding.All(16)])[
        Switch(isOn: notify.Value, height: 32, onChanged: v => notify.Value = v,
            automationName: "通知")[
            Text(value: notify.Value ? "通知：オン" : "通知：オフ", layoutProvider: font)],
        Text(value: $"音量 {volume.Value}%", layoutProvider: font),
        Slider(max: 100, step: 5, value: volume.Value, height: 32, width: 240,
            automationName: "音量", onChanged: v => volume.Value = v)
    ]);
```

<!-- lumyte:verify -->
```csharp
if (example.Record().Count == 0)
{
    throw new InvalidOperationException("Expected a visible initial drawing.");
}
example.MovePointer(new(30, 30));
example.Click();
if (example.Snapshot.Revision == 0 || example.Record().Count == 0)
{
    throw new InvalidOperationException("Expected the control to handle the click and render.");
}
```

## コードの読み方

`onChanged` は新しい値を受け取ります。操作完了時だけ保存するなら [Slider の確定例](../components/slider.md)で `onCommitted` との違いを確認してください。

## 学習を続ける

[前へ：Signalで状態を管理する](state.md) ／ [全8回の目次](../tutorial.md) ／ [次へ：部品を関数に分ける](reuse.md)
