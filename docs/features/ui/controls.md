# UI：選択と切り替え

設定がすぐに有効になるなら `Switch`、複数選べる項目には `CheckBox`、候補から一つだけ選ぶときは `RadioGroup` を使います。

部品の見本：[Switch](components/switch.md) ／ [CheckBox](components/check-box.md) ／ [ToggleButton](components/toggle-button.md) ／ [RadioGroup](components/radio-group.md) ／ [RadioButton](components/radio-button.md)

## スイッチで表示を変える

「省電力」をオンにすると画面の明るさが 50% と表示され、オフで 100% に戻ります。ここで変わるのは表示のみで、端末の設定は変更しません。

<!-- lumyte:example id=power kind=drawing2d -->
```csharp
using Lumyte.Signals;
using Lumyte.UI;
using static Lumyte.UI.Compose;
using static Lumyte.UI.Controls.Compose;
using static Lumyte.UI.Media.Compose;

var enabled = Signal.Create(false);
return UiPreview.WithText(font =>
    Stack(spacing: 16, with: [Padding.All(16)])[
        Switch(isOn: enabled, onChanged: value => enabled.Value = value,
            width: 200, height: 36, automationName: "省電力")[
            Text(value: "省電力", layoutProvider: font)],
        Text(value: enabled.Value ? "明るさ 50%" : "明るさ 100%", layoutProvider: font)
    ]);
```

<!-- lumyte:verify -->
```csharp
example.MovePointer(new(28, 30));
example.Click();
if (example.Snapshot.Revision != 1 || example.Record().Count == 0)
{
    throw new InvalidOperationException("The widget must receive the click and draw its result.");
}
```

`isOn` には現在の値の供給元、`onChanged` には新しい値の保存先を指定します。
通知を受けたときにもう一度反転せず、渡された値をそのまま保存します。
連続した値を選ぶ場合は[数値と範囲](numeric.md)に進んでください。

<!-- docs:from-component switch -->

<!-- docs:from-component check-box -->

<!-- docs:from-component toggle-button -->

<!-- docs:from-component radio-group -->

## 手元での実行と検証

フォントファイルをIDの後へ明示指定してください。フォント・native libraryがなければ失敗し、代替実装へ切り替えません。

## 実行環境と操作

Public Headless application with all five selection controls, explicit-font Media.Text labels and Signal models.

```sh
dotnet run --project samples/Lumyte.Documentation.Runner -- --id features/ui/controls.md#workflow tests/Graphics/Lumyte.Graphics.Text.Parley.Tests/Fonts/DejaVuSans.ttf
```

The sample checks normal automation, idempotent desired states, model writeback, drawing and clean shutdown. Windows, Browser OS input and real GPU execution are not implied by this headless check.

Official gates are `Test --suite ui --feature controls` (after compiling the solution) and `Test --suite ui --feature controls --aot` (strict ILLink/Ilc warnings-as-errors, publish and execute). The launcher exposes `--sample ui-controls --backend headless -- <explicit-font.ttf>`.

### ノブのテンプレート

サンプルは Slider の Thumb Slot にラムダを指定し、受理値が50以上なら「◆」、未満なら「●」を実フォントで描画します。公開自動操作で値を75へ変更し、表示が追従することと、装飾が自動操作対象にならないことを確認します。

```csharp
Slider.Thumb()[
    state => Text(value: state.Value >= 50 ? "◆" : "●", layoutProvider: provider)
]
```

## 実行コード

<!-- lumyte:example id=workflow lane=integration -->
```csharp
using Lumyte.Composition;
using Lumyte.Graphics.Drawing2D;
using Lumyte.Graphics.Text.Parley;
using Lumyte.Signals;
using Lumyte.UI;
using Lumyte.UI.Application;
using Lumyte.UI.Application.Headless;
using Lumyte.UI.Automation;
using Lumyte.UI.Controls;
using Lumyte.UI.Media.Parley;
using static Lumyte.UI.Application.Compose;
using static Lumyte.UI.Compose;
using static Lumyte.UI.Controls.Compose;
using static Lumyte.UI.Media.Compose;

if (args.Length != 1)
{
    Console.Error.WriteLine("Usage: Lumyte.UI.Controls.Sample <explicit-font.ttf>");
    return 2;
}

using var engine = new ParleyTextEngine2D();
using (FileStream font = File.OpenRead(args[0]))
{
    engine.AddFont(font);
}

var provider = new ParleyTextLayoutProvider(engine);
var sound = Signal.Create(false);
var quality = Signal.Create<string?>("balanced");
int changes = 0;
UiApplicationWindowContext? context = null;
var opened = new TaskCompletionSource(TaskCreationOptions.RunContinuationsAsynchronously);
UiApplicationBuilder builder = UiApplication.CreateBuilder([]).UseHeadless();
builder.UseWindows(_ => [Window(
    "main",
    "Settings",
    root: value =>
{
    context = value;
    Lumyte.UI.Controls.Compose.Definitions.Switch soundControl = Switch(
        testId: "sound",
        automationName: "Sound",
        isOn: sound,
        onChanged: enabled =>
        {
            changes++;
            sound.Value = enabled;
        })[Text(value: "Sound", layoutProvider: provider)];
    Lumyte.UI.Controls.Compose.Definitions.RadioGroup qualityControl = RadioGroup(testId: "quality", automationName: "Quality", selectedKey: quality, onChanged: key => quality.Value = key)[
        RadioButton(key: "balanced", automationName: "Balanced")[Text(value: "Balanced", layoutProvider: provider)],
        RadioButton(key: "high", automationName: "High")[Text(value: "High", layoutProvider: provider)]];
    CompositionSlotAssignment<Lumyte.UI.Controls.Compose.Definitions.Slider> thumb = Slider.Thumb()[
        state => Text(value: state.Value >= 50 ? "◆" : "●", layoutProvider: provider, testId: "thumb-visual")];
    Lumyte.UI.Controls.Compose.Definitions.Slider volume = Slider(min: 0, max: 100, step: 1, value: 25, testId: "volume", width: 160, height: 24)[thumb];
    return Stack(spacing: 6, with: [Padding.All(8)])[
        Text(value: "Settings", layoutProvider: provider),
        ToggleButton(testId: "toggle", automationName: "Preview")[Text(value: "Preview", layoutProvider: provider)],
        CheckBox(testId: "check", automationName: "Notifications", threeState: true)[Text(value: "Notifications", layoutProvider: provider)],
        soundControl,
        qualityControl,
        volume];
},
    onOpened: _ => opened.TrySetResult())]);
await using UiApplication app = builder.Build();
Task run = app.RunAsync();
await opened.Task.WaitAsync(TimeSpan.FromSeconds(10));
var page = new UiAutomationPage(context!.Automation);
await page.GetByTestId("sound").CheckAsync();
await page.GetByTestId("sound").CheckAsync();
await page.GetByTestId("check").CheckAsync();
await page.GetByTestId("check").UncheckAsync();
await page.GetByTestId("toggle").ClickAsync();
await page.GetByTestId("quality").SelectOptionAsync("high");
await page.GetByTestId("volume").SetValueAsync(75);
await app.Dispatcher.InvokeAsync(() =>
{
    UiSurface surface = context.View.CurrentSurface!;
    UiAutomationSnapshot snapshot = surface.CaptureAutomationSnapshot();
    if (!sound.Value || changes != 1 || quality.Value != "high"
        || snapshot.Nodes.Single(node => node.TestId == "check").IsChecked != false)
    {
        throw new InvalidOperationException("Settings input, model and semantic state diverged.");
    }

    SliderElement slider = surface.RootElement.Children.OfType<SliderElement>().Single();
    var descendants = new System.Collections.Generic.Stack<UiElement>();
    descendants.Push(slider);
    string? thumbText = null;
    while (descendants.TryPop(out UiElement? child))
    {
        if (child.Widget is Lumyte.UI.Media.Compose.Definitions.Text { TestId: "thumb-visual" } text)
        {
            thumbText = text.Value;
        }

        foreach (UiElement nested in child.Children)
        {
            descendants.Push(nested);
        }
    }

    if (slider.Value != 75 || thumbText != "◆" || snapshot.Nodes.Any(node => node.TestId == "thumb-visual"))
    {
        throw new InvalidOperationException("The decorative thumb must follow accepted values without becoming an automation target.");
    }

    var canvas = new Canvas2D();
    canvas.Begin();
    surface.Record(canvas);
    if (canvas.End().Count == 0)
    {
        throw new InvalidOperationException("The public settings screen did not record.");
    }
});
await app.StopAsync();
await run;
Console.WriteLine("Controls headless settings passed: typed widgets, a live template thumb, explicit font labels, Signal writeback, desired-state idempotence and orderly shutdown.");
return 0;
```

<!-- lumyte:arguments -->
```csharp
[global::Lumyte.Documentation.Tests.DocumentationTestAssets.FontFile]
```
