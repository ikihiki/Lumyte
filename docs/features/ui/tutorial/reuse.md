# UI：6. 二つの音量を部品化する

設定画面を作る · 6 / 9

音楽にも同じスライダーを使うため、前回の行を `Volume` 関数に切り出します。

## 操作と結果

通知音を上げて音楽を下げます。通知スイッチも両方の値も独立しています。

<!-- lumyte:example id=settings-reuse kind=drawing2d -->
```csharp
using Lumyte.Signals;
using Lumyte.UI;
using static Lumyte.UI.Compose;
using static Lumyte.UI.Controls.Compose;
using static Lumyte.UI.Media.Compose;
using Widget = Lumyte.UI.Compose.Definitions.Widget;

var notify = Signal.Create(false);
var alert = Signal.Create(65d);
var music = Signal.Create(30d);
return UiPreview.WithText(font =>
{
    Widget Volume(string name, Signal<double> level) =>
        Stack(orientation: UiOrientation.Horizontal, spacing: 8)[
            Text(value: $"{name} {level.Value}%", width: 124, layoutProvider: font),
            Slider(max: 100, step: 5, width: 156, height: 26, value: level.Value,
                automationName: name, onChanged: v => level.Value = v)];

    return Stack(spacing: 6, with: [Padding.All(10)])[
        Text(value: notify.Value ? "設定" : "設定（通知オフ）", height: 22, layoutProvider: font),
        Switch(isOn: notify.Value, onChanged: v => notify.Value = v,
            height: 26, width: 208, automationName: "通知")[
            Text(value: notify.Value ? "通知：オン" : "通知：オフ", layoutProvider: font)],
        Volume("通知音", alert),
        Volume("音楽", music)];
});
```

<!-- lumyte:verify -->
```csharp
if (example.Record().Count == 0) throw new InvalidOperationException("Missing initial drawing.");
foreach (var point in new System.Numerics.Vector2[] { new(285, 83), new(148, 115) })
{
    example.MovePointer(point);
    example.Click();
    if (example.Record().Count == 0) throw new InvalidOperationException("Missing drawing after input.");
}
if (example.Snapshot.Revision != 2) throw new InvalidOperationException("Not all controls responded.");
```

## コードの読み方

共通なのは行の作り方、別々なのは `alert` と `music` です。ここでは親が両方を保存するので、普通の C# 関数で十分です。部品自身が値を覚える例は [UseSignal と key](../concepts/lifecycle.md) にあります。

## チャレンジ：二つのつまみを連動させるには？

<!-- docs:hint -->

呼び出し側で二つ目の引数を見比べます。

<!-- docs:answer -->

両方に `alert` を渡せば連動します。[独立と共有を切り替える](../concepts/sharing.md)と、違いを操作して確かめられます。

<!-- docs:end -->

## 学習を続ける

[前へ：音量を調整する](inputs.md) ／ [全9回の目次](../tutorial.md) ／ [次へ：編集中と保存済みを分ける](draft.md)
