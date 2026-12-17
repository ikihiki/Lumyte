# UI：7. 編集中と保存済みを分ける

設定画面を作る · 7 / 9

通知と二つの音量は編集用です。保存時の三つの値を組にして残すと、途中の変更を一度に取り消せます。

## 操作と結果

音楽を変えて「保存」を押し、もう一度音楽を変えて「取り消す」を押します。最初の 30% ではなく、最後に保存した値に戻ります。

まずは変更がなくても「保存」を押せる版です。

<!-- lumyte:example id=settings-start kind=drawing2d -->
```csharp
using System;
using Lumyte.Mathematics.Colors;
using Lumyte.Signals;
using Lumyte.UI;
using static Lumyte.UI.Compose;
using static Lumyte.UI.Controls.Compose;
using static Lumyte.UI.Media.Compose;
using Widget = Lumyte.UI.Compose.Definitions.Widget;

var notify = Signal.Create(false);
var alert = Signal.Create(65d);
var music = Signal.Create(30d);
var saved = Signal.Create((Notify: false, Alert: 65d, Music: 30d));
return UiPreview.WithText(font =>
{
    var draft = (Notify: notify.Value, Alert: alert.Value, Music: music.Value);
    bool dirty = draft != saved.Value;
    void Cancel() => (notify.Value, alert.Value, music.Value) = saved.Value;
    Widget ActionButton(string caption, Action click, bool enabled = true) =>
        Button(width: 138, height: 32, isEnabled: enabled, onClick: click, automationName: caption)[
            Button.Background()[Rectangle(fill: enabled
                ? new SRgba<float>(0.06f, 0.41f, 0.46f, 1)
                : new SRgba<float>(0.22f, 0.25f, 0.3f, 1))],
            Text(value: caption, layoutProvider: font, with: [Align.Center()])];

    Widget Volume(string name, Signal<double> level) =>
        Stack(orientation: UiOrientation.Horizontal, spacing: 8)[
            Text(value: $"{name} {level.Value}%", width: 124, layoutProvider: font),
            Slider(max: 100, step: 5, width: 156, height: 26, value: level.Value,
                automationName: name, onChanged: v => level.Value = v)];

    return Stack(spacing: 6, with: [Padding.All(10)])[
        Text(value: dirty ? "設定：変更あり" : "設定：保存済み", height: 22, layoutProvider: font),
        Switch(isOn: notify.Value, onChanged: v => notify.Value = v,
            height: 26, width: 208, automationName: "通知")[
            Text(value: notify.Value ? "通知：オン" : "通知：オフ", layoutProvider: font)],
        Volume("通知音", alert),
        Volume("音楽", music),
        Stack(orientation: UiOrientation.Horizontal, spacing: 10)[
            ActionButton("保存", () => saved.Value = draft),
            ActionButton("取り消す", Cancel, dirty)]
    ];
});
```

<!-- lumyte:verify -->
```csharp
if (example.Record().Count == 0) throw new InvalidOperationException("Missing initial drawing.");
foreach (var point in new System.Numerics.Vector2[] { new(50, 149), new(285, 115), new(65, 149), new(148, 115), new(200, 149) })
{
    example.MovePointer(point);
    example.Click();
    if (example.Record().Count == 0) throw new InvalidOperationException("Missing drawing after input.");
}
if (example.Snapshot.Revision != 5) throw new InvalidOperationException("Not all controls responded.");
```

## コードの読み方

編集中の組 `draft` と保存した組 `saved.Value` を比較します。どちらかが変われば画面を組み立て直すので、「変更あり」を別の Signal に保存する必要はありません。

## チャレンジ：変更があるときだけ保存できるようにする

<!-- docs:hint -->

初期値が同じなら無効、元の値に戻したときも無効です。比較は三つの値を含む組に対して行います。

<!-- docs:answer -->

下の解答では `dirty` を `isEnabled` と背景色の両方に使います。無効の見た目だけでなく、押しても処理されないことを確かめます。

<!-- lumyte:example id=settings-draft kind=drawing2d -->
```csharp
using System;
using Lumyte.Mathematics.Colors;
using Lumyte.Signals;
using Lumyte.UI;
using static Lumyte.UI.Compose;
using static Lumyte.UI.Controls.Compose;
using static Lumyte.UI.Media.Compose;
using Widget = Lumyte.UI.Compose.Definitions.Widget;

var notify = Signal.Create(false);
var alert = Signal.Create(65d);
var music = Signal.Create(30d);
var saved = Signal.Create((Notify: false, Alert: 65d, Music: 30d));
return UiPreview.WithText(font =>
{
    var draft = (Notify: notify.Value, Alert: alert.Value, Music: music.Value);
    bool dirty = draft != saved.Value;
    void Cancel() => (notify.Value, alert.Value, music.Value) = saved.Value;
    Widget ActionButton(string caption, Action click, bool enabled = true) =>
        Button(width: 138, height: 32, isEnabled: enabled, onClick: click, automationName: caption)[
            Button.Background()[Rectangle(fill: enabled
                ? new SRgba<float>(0.06f, 0.41f, 0.46f, 1)
                : new SRgba<float>(0.22f, 0.25f, 0.3f, 1))],
            Text(value: caption, layoutProvider: font, with: [Align.Center()])];

    Widget Volume(string name, Signal<double> level) =>
        Stack(orientation: UiOrientation.Horizontal, spacing: 8)[
            Text(value: $"{name} {level.Value}%", width: 124, layoutProvider: font),
            Slider(max: 100, step: 5, width: 156, height: 26, value: level.Value,
                automationName: name, onChanged: v => level.Value = v)];

    return Stack(spacing: 6, with: [Padding.All(10)])[
        Text(value: dirty ? "設定：変更あり" : "設定：保存済み", height: 22, layoutProvider: font),
        Switch(isOn: notify.Value, onChanged: v => notify.Value = v,
            height: 26, width: 208, automationName: "通知")[
            Text(value: notify.Value ? "通知：オン" : "通知：オフ", layoutProvider: font)],
        Volume("通知音", alert),
        Volume("音楽", music),
        Stack(orientation: UiOrientation.Horizontal, spacing: 10)[
            ActionButton("保存", () => saved.Value = draft, dirty),
            ActionButton("取り消す", Cancel, dirty)]
    ];
});
```

<!-- lumyte:verify -->
```csharp
if (example.Record().Count == 0) throw new InvalidOperationException("Missing initial drawing.");
foreach (var point in new System.Numerics.Vector2[] { new(285, 115), new(65, 149), new(148, 115), new(200, 149) })
{
    example.MovePointer(point);
    example.Click();
    if (example.Record().Count == 0) throw new InvalidOperationException("Missing drawing after input.");
}
if (example.Snapshot.Revision != 4) throw new InvalidOperationException("Not all controls responded.");
```

<!-- docs:end -->

## 学習を続ける

[前へ：二つの音量を部品化する](reuse.md) ／ [全9回の目次](../tutorial.md) ／ [次へ：確認してから保存する](navigation.md)
