# UI：7. 確認画面に進む

設定画面を作る · 7 / 8

編集画面と確認画面を往復します。このページだけで試せます。

## 操作と結果

通知と音量を変更し、「確認へ」→「設定に戻る」を押します。値はどちらも引き継がれます。

<!-- lumyte:example id=settings-navigation kind=drawing2d -->
```csharp
using Lumyte.Mathematics.Colors;
using Lumyte.Signals;
using Lumyte.UI;
using static Lumyte.UI.Compose;
using static Lumyte.UI.Controls.Compose;
using static Lumyte.UI.Media.Compose;

var notify = Signal.Create(false);
var volume = Signal.Create(65d);

var review = Signal.Create(false);

return UiPreview.WithText(font =>
    Stack(spacing: 8, with: [Padding.All(12)])[
        review.Value
            ? Text(value: $"確認：通知 {(notify.Value ? "オン" : "オフ")} ／ 音量 {volume.Value}%",
                layoutProvider: font)
            : Stack(spacing: 4)[
                Switch(isOn: notify.Value, onChanged: v => notify.Value = v,
                    height: 32, automationName: "通知")[Text(value: "通知", layoutProvider: font)],
                Slider(max: 100, step: 5, width: 224, height: 32, value: volume.Value,
                    automationName: "音量", onChanged: v => volume.Value = v)],
        Button(width: 144, height: 40, onClick: () => review.Value = !review.Value)[
            Button.Background()[Rectangle(fill: new SRgba<float>(0.1f, 0.36f, 0.65f, 1))],
            Text(value: review.Value ? "設定に戻る" : "確認へ",
                layoutProvider: font, with: [Align.Center()])]
    ]);
```

<!-- lumyte:verify -->
```csharp
if (example.Record().Count == 0)
{
    throw new InvalidOperationException("Expected a visible initial drawing.");
}
```

## コードの読み方

この例は同じ画面内の条件分岐です。履歴やページの寿命が必要なら [RequestNavigate を使う実例](../navigation-browser.md)を開き、専用画面で実際のページ遷移と比較してください。状態の共有には[ページ登録](../pages.md)を使います。

## 学習を続ける

[前へ：部品を関数に分ける](reuse.md) ／ [全8回の目次](../tutorial.md) ／ [次へ：DesktopとBrowserで起動する](launch.md)
