# UI：ダイアログと通知

削除の確認など返事が必要なときは `Dialog`、保存完了のように作業を止めずに伝えるときは `Toast` を使います。

部品別の使い方：[Dialog](components/dialog.md) ／ [DialogContent](components/dialog-content.md) ／ [Toast](components/toast.md) ／ [ToastHost](components/toast-host.md)

## 1件の通知を表示する

「通知を切り替え」を押すと「ダウンロード完了」と表示されます。同じボタンでもう一度押すまで残ります。実際の通信は行いません。

<!-- lumyte:example id=notice kind=drawing2d -->
```csharp
using Lumyte.Core.Time;
using Lumyte.Mathematics.Colors;
using Lumyte.UI.Controls;
using Lumyte.UI;
using static Lumyte.UI.Compose;
using static Lumyte.UI.Controls.Compose;
using static Lumyte.UI.Media.Compose;

var notices = new ToastController(new ManualClock());
ToastId id = default;
return UiPreview.WithLabels((font, _) =>
{
    void Toggle()
    {
        if (notices.CaptureSnapshot().Count == 0)
            id = notices.Enqueue(() => Toast(onDismissRequested: () => notices.Dismiss(id))[
                Toast.Content()[Text(value: "ダウンロード完了", layoutProvider: font)]
            ], TimeSpan.Zero);
        else
            notices.Dismiss(id);
    }

    return Stack(spacing: 8)[
        Button(width: 184, height: 40, onClick: Toggle)[
            Button.Background()[Rectangle(fill: new SRgba<float>(0.03f, 0.43f, 0.4f, 1))],
            Text(value: "通知を切り替え", layoutProvider: font, with: [Align.Center()])],
        ToastHost(notices, width: 264, height: 96)
    ];
}, resource: notices);
```

<!-- lumyte:verify -->
```csharp
if (example.Record().Count == 0) throw new InvalidOperationException("Missing initial drawing.");
example.MovePointer(new(36, 22));
example.Click();
if (example.Record().Count == 0 || example.Snapshot.Revision != 1) throw new InvalidOperationException("Expected click 1: operation.");
example.MovePointer(new(36, 22));
example.Click();
if (example.Record().Count == 0 || example.Snapshot.Revision != 2) throw new InvalidOperationException("Expected click 2: operation.");
```

`TimeSpan.Zero` は自動で閉じない指定です。表示した通知のIDを覚えておくと、ほかの通知に影響せず閉じられます。
ダイアログでは表示の切り替えに加え、閉じたときにフォーカスを戻す先も決めておきます。

<!-- docs:from-component dialog -->

<!-- docs:from-component toast -->

## 手元での実行と検証

フォントファイルをIDの後へ明示指定してください。フォント・native libraryがなければ失敗し、代替実装へ切り替えません。

## 実行環境と操作

通常の UiApplication / UseHeadless / UseDiagnostics と、明示 font の Parley を使います。編集接続は既存サンプルの決定的な backend を明示借用し、OS IME の代用品と混同しません。

```sh
dotnet run --project samples/Lumyte.Documentation.Runner -c Release -- --id features/ui/dialogs.md#workflow tests/Graphics/Lumyte.Graphics.Text.Parley.Tests/Fonts/DejaVuSans.ttf
dotnet run --project build -c Release -- --target TestUiDialogs --configuration Release
dotnet run --project build -c Release -- --target TestUiDialogsAot --configuration Release
```

確認する範囲は、Dialog の Hosted fallback、通常の TextBox と preedit 終了、scope 内の Tab 移動、Escape の要求、モデル閉鎖後の focus 復帰、NativeRequired の事前失敗です。DialogContent は普通の内容部品であり、自分で modal を開始しません。

通知は所有者上で一回作った ToastController、借用した単調時計、通常の ToastHost を使います。二件の FIFO を受け付け、表示中だけの一秒期限と sticky 通知を検査し、通常 Button の input lease で閉じます。通知の admission 自体が編集 focus / preedit を奪わないことも確認します。

既存の診断操作を通して schema 1〜9 の snapshot 形と source-generated JSON metadata を検査します。新しい role / wire field を追加しないので version 10 は導入しません。新しい公開ラベル関係は読み取り用 metadata で、wire snapshot に追加されたと説明しません。

入力 backdrop は透明な遮蔽です。Window の drag / resize 装飾、Native OS の activation・owner 抑止、Browser の実提示、物理 OS IME、GPU と他 RID は別の実環境の受け入れを要します。[UI-0036](../../adr/ui/UI-0036-dialog-toast-and-recipes.md)を契約の正本とします。

## 実行コード

<!-- lumyte:example id=workflow lane=integration -->
```csharp
using Lumyte.Core.Time;
using Lumyte.Graphics.Text.Parley;
using Lumyte.Input.Abstractions;
using Lumyte.Signals;
using Lumyte.UI;
using Lumyte.UI.Application;
using Lumyte.UI.Application.Diagnostics;
using Lumyte.UI.Application.Headless;
using Lumyte.UI.Automation;
using Lumyte.UI.Controls;
using Lumyte.UI.Dialogs.Sample;
using Lumyte.UI.Media.Parley;
using Lumyte.UI.Menus.Sample;
using Lumyte.UI.TextEditing.Parley;
using Lumyte.UI.Windowing;
using static Lumyte.UI.Application.Compose;
using static Lumyte.UI.Compose;
using static Lumyte.UI.Controls.Compose;
using static Lumyte.UI.Controls.Windowing.DialogCompose;
using static Lumyte.UI.Media.Compose;
using static Lumyte.UI.TextEditing.Compose;
using Widget = Lumyte.UI.Compose.Definitions.Widget;

if (args.Length != 1)
{
    Console.Error.WriteLine("Usage: Lumyte.UI.Dialogs.Sample <explicit-font.ttf>");
    return 2;
}

using var engine = new ParleyTextEngine2D();
string family;
using (FileStream font = File.OpenRead(args[0]))
{
    family = engine.AddFont(font);
}

var text = new ParleyTextLayoutProvider(engine);
var editing = new ParleyUiTextLayoutProvider(engine, new() { FontFamily = family });
using var backend = new MenusTextBackend();
var clock = new SampleClock();
var open = Signal.Create(false);
var nativeOpen = Signal.Create(false);
UiApplicationWindowContext? context = null;
ToastController? notifications = null;
var opened = new TaskCompletionSource(TaskCreationOptions.RunContinuationsAsynchronously);
int requests = 0;
int openedDialogs = 0;
int closedDialogs = 0;
int closedToasts = 0;
int nativeFailures = 0;
UiApplicationBuilder builder = UiApplication.CreateBuilder([]).UseHeadless(new()
{
    ClientSize = new(480, 360),
    TextInputService = backend,
    TextInputTargets = backend,
}).UseTextInput(_ => editing);
builder.UseDiagnostics(new() { Target = new() { AllowInput = true } });
builder.UseWindows(_ => [Window(
    "main",
    "Dialogs and notifications",
    root: value =>
{
    context = value;
    notifications ??= new(clock, 2);
    Widget Label(string label) => Text(value: label, layoutProvider: text, width: 160, height: 24);
    Widget dialogContent = DialogContent()[
        DialogContent.Header()[Label("Details")],
        DialogContent.Content()[UiRecipes.PropertyField(Label("Value"), TextBox(key: "dialog-editor", layoutProvider: editing, automationName: "Value", testId: "dialog-editor", width: 180, height: 32))],
        DialogContent.Actions()[UiRecipes.Toolbar([Button(testId: "save", width: 80, height: 28, onClick: () => open.Value = false)[Label("Save")]])],
        DialogContent.Close()[Rectangle(width: 12, height: 12)]];
    Widget details = Dialog(
        "details",
        "Details",
        isOpen: open,
        initialClientSize: new(260, 220),
        initialFocus: "dialog-editor",
        closeOnOutsidePress: true,
        onCloseRequested: _ =>
        {
            requests++;
            open.Value = false;
        },
        onOpened: _ => openedDialogs++,
        onClosed: _ => closedDialogs++)[dialogContent];
    return Panel()[
        Stack()[
            UiRecipes.FormRow(Label("Name"), TextBox(text: "owner", layoutProvider: editing, automationName: "Name", testId: "owner-editor", width: 180, height: 32)),
            UiRecipes.IconButton(Label("Open"), "Open dialog", () => open.Value = true),
            Button(testId: "open", width: 120, height: 28, onClick: () => open.Value = true)[Label("Details")],
            UiRecipes.Card(UiRecipes.EmptyState(Label("Ready"))),
            UiRecipes.StatusBar([Label("Hosted")])],
        ToastHost(notifications, width: 220, height: 96, with: [Align.At(1, 1)]),
        Dialog("native-proof", "Native capability", isOpen: nativeOpen, presentation: DialogPresentation.NativeRequired, onClosed: NativeClosed)[Label("Not presented")],
        details];
},
    onOpened: _ => opened.TrySetResult())]);
await using UiApplication app = builder.Build();
Task running = app.RunAsync();
await opened.Task.WaitAsync(TimeSpan.FromSeconds(15));
var ownerPage = new UiAutomationPage(context!.Automation);
await ownerPage.GetByTestId("owner-editor").FocusAsync();
await Frames();
await app.Dispatcher.InvokeAsync(backend.BeginPreedit);
await app.Dispatcher.InvokeAsync(() => open.Value = true);
await Frames();
IUiAutomationHost dialogHost = await app.Dispatcher.InvokeAsync(() => context.GetDialogAutomation(context.CaptureDialogs().Single().DialogId));
var dialogPage = new UiAutomationPage(dialogHost);
await dialogPage.GetByTestId("dialog-editor").FillAsync("edited");
await app.Dispatcher.InvokeAsync(() =>
{
    if (backend.HasPreedit || openedDialogs != 1 || context.View.CurrentSurface!.FocusedElement is not null)
    {
        throw new InvalidOperationException("Modal opening did not cancel the owner editor exactly once.");
    }
});
await Keys(dialogHost, Key.Tab, Key.Tab);
await Keys(dialogHost, Key.Escape);
await Frames();
await app.Dispatcher.InvokeAsync(() =>
{
    if (requests != 1 || closedDialogs != 1 || context.CaptureDialogs().Count != 0 || context.View.CurrentSurface!.FocusedElement?.Widget.TestId != "owner-editor")
    {
        throw new InvalidOperationException("Controlled closure or after-drain focus restoration failed.");
    }
});
await app.Dispatcher.InvokeAsync(() => nativeOpen.Value = true);
await Frames();
await app.Dispatcher.InvokeAsync(() =>
{
    if (nativeFailures != 1 || context.CaptureDialogs().Count != 0)
    {
        throw new InvalidOperationException("NativeRequired did not fail once before presentation.");
    }

    nativeOpen.Value = false;
});
ToastId second = default;
await app.Dispatcher.InvokeAsync(() =>
{
    ToastId first = default;
    first = notifications!.Enqueue(() => Toast(onDismissRequested: () => notifications.Dismiss(first))[Toast.Content()[Text(value: "First", layoutProvider: text, width: 140, height: 24)]], TimeSpan.FromSeconds(1), _ => closedToasts++);
    second = notifications.Enqueue(() => Toast(onDismissRequested: () => notifications.Dismiss(second), dismissName: "Dismiss second")[Toast.Content()[Text(value: "Second", layoutProvider: text, width: 140, height: 24)]], TimeSpan.Zero, _ => closedToasts++);
    backend.BeginPreedit();
});
await Frames();
await app.Dispatcher.InvokeAsync(() =>
{
    if (!backend.HasPreedit || context.View.CurrentSurface!.FocusedElement?.Widget.TestId != "owner-editor")
    {
        throw new InvalidOperationException("Notification admission stole editing focus or preedit.");
    }

    clock.Now += Duration.FromSeconds(1);
});
await Frames();
await ownerPage.GetByRole(UiRole.Button, "Dismiss second").ClickAsync();
await Frames();
await app.Dispatcher.InvokeAsync(() =>
{
    if (closedToasts != 2 || notifications!.CaptureSnapshot().Count != 0)
    {
        throw new InvalidOperationException("FIFO expiry or ordinary dismissal duplicated callbacks.");
    }

    notifications.Dispose();
});
await app.StopAsync();
await running;
MenusDiagnosticsSmoke.Run();
Console.WriteLine("Hosted controlled dialog, real Parley editing, FIFO notification clock and schema 1-9 AOT metadata passed. Native OS modal activation is not claimed.");
return 0;

void NativeClosed(UiDialogClosed result)
{
    if (result.Reason != UiDialogCloseReason.Failed || result.Code != "native-unavailable" || result.Presentation is not null)
    {
        throw new InvalidOperationException("Unexpected native dialog capability result.");
    }

    nativeFailures++;
}

async Task Frames()
{
    for (int frame = 0; frame < 18; frame++)
    {
        await context.Automation.NextFrameAsync();
    }
}

async Task Keys(IUiAutomationHost host, params Key[] keys)
{
    await using IUiAutomationInputLease lease = await host.AcquireInputAsync();
    await host.RunOnUiThreadAsync(surface =>
    {
        foreach (Key key in keys)
        {
            lease.Dispatch(surface, new UiKeyInput(key, true));
            lease.Dispatch(surface, new UiKeyInput(key, false));
        }

        return true;
    });
}
```

## SampleClock

<!-- lumyte:declarations -->
```csharp
using Lumyte.Core.Time;

namespace Lumyte.UI.Dialogs.Sample;

/// <summary>An explicitly borrowed monotonic clock, advanced only through the application owner dispatcher.</summary>
internal sealed class SampleClock : IMonotonicClock
{
    public TimePoint Now { get; set; }
}
```

<!-- lumyte:arguments -->
```csharp
[global::Lumyte.Documentation.Tests.DocumentationTestAssets.FontFile]
```
