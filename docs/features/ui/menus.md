# UI：メニューとツールチップ

コマンドを選んでもらうなら `Menu`、操作を遮らず補足だけ見せるなら `Tooltip` を使います。

部品別の使い方：[Menu](components/menu.md) ／ [MenuItem](components/menu-item.md) ／ [Tooltip](components/tooltip.md)

## 選んだコマンドを反映する

「拡大」「縮小」を選ぶと、その下の倍率が 10% ずつ変わります。メニューを常に表示して、項目の動作だけを試します。

<!-- lumyte:example id=commands kind=drawing2d -->
```csharp
using Lumyte.Signals;
using static Lumyte.UI.Compose;
using static Lumyte.UI.Controls.Compose;
using static Lumyte.UI.Media.Compose;

var zoom = Signal.Create(100);
return UiPreview.WithText(font => Stack(spacing: 8)[
    Menu()[
        MenuItem(key: "in", onInvoke: () => zoom.Value = Math.Min(200, zoom.Value + 10))[
            Text(value: "拡大", width: 128, height: 32, layoutProvider: font)],
        MenuItem(key: "out", onInvoke: () => zoom.Value = Math.Max(50, zoom.Value - 10))[
            Text(value: "縮小", width: 128, height: 32, layoutProvider: font)]],
    Text(value: $"表示倍率：{zoom.Value}%", layoutProvider: font)
]);
```

<!-- lumyte:verify -->
```csharp
if (example.Record().Count == 0) throw new InvalidOperationException("Missing initial drawing.");
example.MovePointer(new(48, 16));
example.Click();
if (example.Record().Count == 0 || example.Snapshot.Revision != 1) throw new InvalidOperationException("Expected click 1: operation.");
example.MovePointer(new(48, 48));
example.Click();
if (example.Record().Count == 0 || example.Snapshot.Revision != 2) throw new InvalidOperationException("Expected click 2: operation.");
```

`onInvoke` はコマンドの実行先です。選択後にメニューを閉じる場合は、[ポップアップ](popup.md)の表示状態も更新します。
ツールチップは表示する条件とタイミングをアプリ側で決めます。

<!-- docs:from-component menu -->

## 手元での実行と検証

フォントファイルをIDの後へ明示指定してください。フォント・native libraryがなければ失敗し、代替実装へ切り替えません。

## 実行環境と操作

公開Headless UiApplication、明示fontと借用Parley／text backendを使う実行例です。
Menu・MenuItemのcommand、boolチェック、submenu factory、Escape・外側終了、focus復帰を通常の排他的popup入力leaseで確認します。
Tooltipは明示的なIsOpenの変化で開閉し、実際のTextBox接続のfocusとpreeditを維持します。通常のpointer入力も背面のanchorへ届きます。

```sh
dotnet run --project samples/Lumyte.Documentation.Runner -c Release -- --id features/ui/menus.md#workflow tests/Graphics/Lumyte.Graphics.Text.Parley.Tests/Fonts/DejaVuSans.ttf
dotnet run --project build -c Release -- --target Test --suite ui --feature menus
dotnet run --project build -c Release -- --target Test --suite ui --feature menus --aot
```

Menuは既存Popupの通常内容であり、表示のisOpenを変える責務はアプリにあります。
commandとsubmenuの同時指定、チェックとsubmenuの同時指定、MenuItem以外の直属項目は拒否します。Separatorは既存の型を使います。
Tooltipのhover／focus triggerや遅延timerはこのAPIに含めず、明示的な表示モデルへ分離します。
配置は従来の名前付き内容とwith引数で指定し、追加のGridCellやExpanded wrapperを設けません。

診断の実runtimeはschema 1〜9の閉じたsnapshot形状と、新roleによる通常Check入力を生成metadataで確認します。
借用backendは決定的な検証用で、OS IMEではありません。Windows、Browser、物理表示とGPU提示は未検証です。

## 実行コード

<!-- lumyte:example id=workflow lane=integration -->
```csharp
using System.Numerics;
using Lumyte.Graphics.Text.Parley;
using Lumyte.Input.Abstractions;
using Lumyte.Signals;
using Lumyte.UI;
using Lumyte.UI.Application;
using Lumyte.UI.Application.Headless;
using Lumyte.UI.Automation;
using Lumyte.UI.Controls.Windowing;
using Lumyte.UI.Media.Parley;
using Lumyte.UI.Menus.Sample;
using Lumyte.UI.TextEditing.Parley;
using Lumyte.UI.Windowing;
using static Lumyte.UI.Application.Compose;
using static Lumyte.UI.Compose;
using static Lumyte.UI.Controls.Compose;
using static Lumyte.UI.Media.Compose;
using static Lumyte.UI.TextEditing.Compose;
using static Lumyte.UI.Windowing.Compose;
using Widget = Lumyte.UI.Compose.Definitions.Widget;

if (args.Length != 1)
{
    Console.Error.WriteLine("Usage: Lumyte.UI.Menus.Sample <explicit-font.ttf>");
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
var menuOpen = Signal.Create(false);
var tipOpen = Signal.Create(false);
var checkedState = Signal.Create(false);
int changes = 0;
int commands = 0;
int submenus = 0;
int tooltips = 0;
int anchorClicks = 0;
UiApplicationWindowContext? context = null;
var opened = new TaskCompletionSource(TaskCreationOptions.RunContinuationsAsynchronously);
UiApplicationBuilder builder = UiApplication.CreateBuilder([]).UseHeadless(new()
{
    ClientSize = new(480, 400),
    TextInputService = backend,
    TextInputTargets = backend,
}).UseTextInput(_ => editing);
builder.UseWindows(_ => [Window(
    "main",
    "Menus and passive tooltip",
    root: value =>
{
    context = value;
    var host = new MenuPopupHost(value.Popups, () => value.PopupOwner);
    Widget Label(string label) => Text(value: label, layoutProvider: text, width: 160, height: 28);
    Widget Submenu()
    {
        submenus++;
        return Menu(popupHost: host)[MenuItem(key: "execute", testId: "execute", onInvoke: () => commands++)[Label("Execute")]];
    }

    Widget CreateHelp()
    {
        tooltips++;
        return Text(value: "Passive help; clicks pass through", layoutProvider: text, width: 200, height: 80);
    }

    void ChangeChecked(bool nextChecked)
    {
        checkedState.Value = nextChecked;
        changes++;
    }

    Widget menu = Menu(popupHost: host, testId: "menu-content")[
        MenuItem(key: "save", testId: "save", onInvoke: () => commands++)[Label("Save")],
        MenuItem(key: "check", testId: "check", isCheckable: true, isChecked: checkedState, onChanged: ChangeChecked)[Label("Check command")],
        Separator(),
        MenuItem(key: "sub", testId: "sub", createSubmenu: Submenu, popupSize: new Vector2(180, 80))[Label("More")]];
    Widget portal = Popup(key: "menu", anchor: "open", isOpen: menuOpen, onDismiss: _ => menuOpen.Value = false)[menu];
    Widget tooltip = Tooltip(testId: "tip-anchor", popupHost: host, isOpen: tipOpen, popupSize: new Vector2(200, 80), createPopup: CreateHelp)[Button(testId: "behind", onClick: () => anchorClicks++)[Label("Ordinary anchor")]];
    return Stack()[
        Button(key: "open", testId: "open", onClick: () => menuOpen.Value = true)[Label("Open menu")],
        TextBox(text: "retained editor", layoutProvider: editing, testId: "editor", width: 180, height: 40),
        tooltip,
        portal];
},
    onOpened: _ => opened.TrySetResult())]);
await using UiApplication app = builder.Build();
Task running = app.RunAsync();
await opened.Task.WaitAsync(TimeSpan.FromSeconds(15));
var page = new UiAutomationPage(context!.Automation);

// Explicit state changes are app-model updates, never mutations of mounted Widgets.
await page.GetByTestId("editor").FocusAsync();
await context.Automation.NextFrameAsync();
await app.Dispatcher.InvokeAsync(() =>
{
    backend.BeginPreedit();
    tipOpen.Value = true;
});
await Frames();
await app.Dispatcher.InvokeAsync(() =>
{
    if (!backend.HasPreedit || context.View.CurrentSurface!.FocusedElement?.Widget.TestId != "editor"
        || context.Popups.CapturePopups().Count(p => p.State == UiPopupState.Open && p.InputMode == UiPopupInputMode.Passive) != 1 || tooltips != 1)
    {
        throw new InvalidOperationException("Passive tooltip changed editor focus/preedit or failed to open once.");
    }
});
await app.Dispatcher.InvokeAsync(() => tipOpen.Value = false);
await Frames();
await app.Dispatcher.InvokeAsync(() =>
{
    if (!backend.HasPreedit || context.View.CurrentSurface!.FocusedElement?.Widget.TestId != "editor")
    {
        throw new InvalidOperationException("Tooltip closing changed editor focus/preedit.");
    }
});
await app.Dispatcher.InvokeAsync(() => tipOpen.Value = true);
await Frames();
await page.GetByTestId("behind").ClickAsync();
if (anchorClicks != 1)
{
    throw new InvalidOperationException("Passive content consumed ordinary anchor input.");
}

await app.Dispatcher.InvokeAsync(() => tipOpen.Value = false);
await page.GetByTestId("open").ClickAsync();
IUiAutomationHost rootHost = await MenuHost();
await Keys(rootHost, Key.ArrowDown, Key.Enter);
await Frames();
if (changes != 1 || !checkedState.Peek())
{
    throw new InvalidOperationException("Check command was not accepted exactly once through normal input.");
}

await page.GetByTestId("open").ClickAsync();
rootHost = await MenuHost();
await Keys(rootHost, Key.End);
var menuPage = new UiAutomationPage(rootHost);
await menuPage.GetByTestId("sub").ExpandAsync();
await menuPage.GetByTestId("sub").ExpandAsync();
await Frames();
Guid child = await app.Dispatcher.InvokeAsync(() => context.Popups.CapturePopups().Single(p => p.State == UiPopupState.Open && p.ParentPopupId is not null).Id);
IUiAutomationHost childHost = await app.Dispatcher.InvokeAsync(() => context.GetPopupAutomation(child));
await Keys(childHost, Key.Enter);
await Frames();
if (commands != 1 || submenus != 1)
{
    throw new InvalidOperationException("Submenu factory/command was duplicated or failed to execute.");
}

await app.Dispatcher.InvokeAsync(() =>
{
    if (context.Popups.CapturePopups().Any(p => p.InputMode == UiPopupInputMode.Menu) || context.View.CurrentSurface!.FocusedElement?.Widget.TestId != "open")
    {
        throw new InvalidOperationException("Chain close or owner focus restoration failed.");
    }
});
await page.GetByTestId("open").ClickAsync();
await Keys(await MenuHost(), Key.Escape);
await Frames();
await page.GetByTestId("open").ClickAsync();
await MenuHost();
await app.Dispatcher.InvokeAsync(() => context.Popups.NotifyOutsidePress(context.PopupOwner));
await Frames();
await app.Dispatcher.InvokeAsync(() =>
{
    if (context.Popups.CapturePopups().Count != 0)
    {
        throw new InvalidOperationException("Escape/outside cancellation left ghost popups.");
    }
});
MenusDiagnosticsSmoke.Run();
await app.StopAsync();
await running;
Console.WriteLine("C8 menu/check/submenu/chain cleanup and explicit passive tooltip with preserved editor preedit passed.");
return 0;

async Task Frames()
{
    for (int frame = 0; frame < 15; frame++)
    {
        await context.Automation.NextFrameAsync();
    }
}

async Task<IUiAutomationHost> MenuHost()
{
    await Frames();
    Guid id = await app.Dispatcher.InvokeAsync(() => context.Popups.CapturePopups().Single(p => p.State == UiPopupState.Open && p.InputMode == UiPopupInputMode.Menu && p.ParentPopupId is null).Id);
    return await app.Dispatcher.InvokeAsync(() => context.GetPopupAutomation(id));
}

async Task Keys(IUiAutomationHost host, params Key[] keys)
{
    await using IUiAutomationInputLease lease = await host.AcquireInputAsync();
    await host.RunOnUiThreadAsync(surface =>
    {
        foreach (Key key in keys)
        {
            lease.Dispatch(surface, new UiKeyInput(key, true));
            lease.Dispatch(surface, new UiKeyInput(key, true, IsRepeat: true));
            lease.Dispatch(surface, new UiKeyInput(key, false));
        }

        return true;
    });
}
```

## MenusDiagnosticsSmoke

<!-- lumyte:declarations -->
```csharp
using System.Diagnostics;
using System.Text.Json;
using Lumyte.Diagnostics;
using Lumyte.Diagnostics.UI.Automation;
using Lumyte.Diagnostics.UI.Automation.Contracts;
using Lumyte.UI.Controls;
using Lumyte.UI.SampleSupport;
using static Lumyte.UI.Compose;
using static Lumyte.UI.Controls.Compose;

namespace Lumyte.UI.Menus.Sample;

internal static class MenusDiagnosticsSmoke
{
    internal static void Run()
    {
        using var surface = new UiSurface(Stack()[Menu()[MenuItem(key: "check", isCheckable: true, testId: "checked")], Expander(testId: "details")[Expander.Content()[Slider(value: 0.25, testId: "numeric")]]]);
        surface.SetViewport(new(240, 160));
        surface.UpdateLayout();
        var host = new UiSampleAutomationHost(surface, _ =>
        {
            surface.UpdateLayout();
            return ValueTask.CompletedTask;
        });
        using var runtime = new UiAutomationDiagnosticsRuntime(TimeProvider.System, new());
        using UiAutomationDiagnosticRegistration registration = runtime.Register("menus", surface, host, new() { AllowInput = true });
        var operations = new DiagnosticOperationSet(new UiAutomationDiagnostics(runtime));
        var session = Guid.NewGuid();
        long frame = 0;
        Dictionary<string, DiagnosticValue> target = new() { ["target-id"] = DiagnosticValue.From(registration.TargetId.ToString("D")), ["duration-ms"] = DiagnosticValue.From(5000L) };
        var control = Guid.Parse(Call("control-acquire", target)["control-id"].String!);
        var expand = new UiRemotePlan(8, "expand", [new("test-id", Value: "details")]);
        Complete(expand, control, 1);
        Complete(expand, control, 2);
        if (!((ExpanderElement)surface.RootElement.Children[1]).IsExpanded)
        {
            throw new InvalidOperationException("Native diagnostic expansion did not use ordinary input.");
        }

        Complete(new(9, "check", [new("role", Role: "menuitem")]), control, 3);
        for (int version = 1; version <= 9; version++)
        {
            IReadOnlyDictionary<string, DiagnosticValue> state = Complete(new(version, "snapshot", []));
            Dictionary<string, DiagnosticValue> artifact = new()
            {
                ["job-id"] = state["job-id"],
                ["artifact-id"] = state["result-artifact-id"],
                ["offset"] = DiagnosticValue.From(0L),
                ["count"] = DiagnosticValue.From(32768L),
            };
            byte[] bytes = Convert.FromBase64String(Call("artifact-read", artifact)["base64"].String!);
            using var json = JsonDocument.Parse(bytes);
            foreach (JsonElement node in json.RootElement.GetProperty("nodes").EnumerateArray())
            {
                if (node.EnumerateObject().Count() != (version < 4 ? 18 : version < 6 ? 23 : version < 8 ? 24 : 25))
                {
                    throw new InvalidOperationException("Native diagnostic legacy shape changed.");
                }
            }

            if (version >= 8)
            {
                UiRemoteSnapshot snapshot = JsonSerializer.Deserialize(bytes, UiAutomationJsonContext.Default.UiRemoteSnapshot)!;
                if (snapshot.Nodes.Single(node => node.TestId == "checked").Role != (version == 9 ? "menuitem" : "none")
                    || snapshot.Nodes.Single(node => node.TestId == "checked").IsChecked != true)
                {
                    throw new InvalidOperationException("Native schema-nine menu role/check input failed.");
                }

                if (snapshot.Nodes.Single(node => node.TestId == "details").IsExpanded != true || snapshot.Nodes.Single(node => node.TestId == "numeric").Numeric?.Value != 0.25)
                {
                    throw new InvalidOperationException("Native schema-eight generated metadata failed.");
                }
            }
        }

        runtime.BeginStop();
        while (!runtime.IsStopped)
        {
            runtime.Advance(new(frame++, Stopwatch.GetTimestamp()));
        }

        host.DisposeAsync().AsTask().GetAwaiter().GetResult();
        return;

        IReadOnlyDictionary<string, DiagnosticValue> Call(string operation, Dictionary<string, DiagnosticValue> arguments)
        {
            var context = new DiagnosticOperationContext(Guid.NewGuid(), session, new(frame, 0), "native-smoke", null, CancellationToken.None);
            DiagnosticOperationResult result = operations.Invoke(operation, arguments, context, new HashSet<DiagnosticPermission> { DiagnosticPermission.Observe, DiagnosticPermission.OverrideInput });
            return result.Status == "success" ? result.Values! : throw new InvalidOperationException(result.Code);
        }

        IReadOnlyDictionary<string, DiagnosticValue> Complete(UiRemotePlan plan, Guid? lease = null, long sequence = 0)
        {
            Dictionary<string, DiagnosticValue> arguments = new()
            {
                ["target-id"] = DiagnosticValue.From(registration.TargetId.ToString("D")),
                ["plan-json"] = DiagnosticValue.From(UiRemoteSchema.SerializePlan(plan)),
                ["job-timeout-ms"] = DiagnosticValue.From(1000L),
            };
            if (lease is { } id)
            {
                arguments["control-id"] = DiagnosticValue.From(id.ToString("D"));
                arguments["sequence"] = DiagnosticValue.From(sequence);
            }

            IReadOnlyDictionary<string, DiagnosticValue> accepted = Call(lease is null ? "observe-start" : "action-start", arguments);
            Dictionary<string, DiagnosticValue> query = new() { ["job-id"] = accepted["job-id"] };
            for (int attempt = 0; attempt < 1000; attempt++)
            {
                runtime.Advance(new(frame++, Stopwatch.GetTimestamp()));
                surface.UpdateLayout();
                IReadOnlyDictionary<string, DiagnosticValue> state = Call(lease is null ? "observe-get" : "action-get", query);
                if (state["state"].String == "Succeeded")
                {
                    return state;
                }

                if (state["state"].String is "Failed" or "Canceled" or "TimedOut")
                {
                    throw new InvalidOperationException(state["code"].String);
                }

                Thread.Sleep(1);
            }

            throw new InvalidOperationException("Native diagnostic job did not finish.");
        }
    }
}
```

## MenusTextBackend

<!-- lumyte:declarations -->
```csharp
using Lumyte.Platform.TextInput.Abstractions;
using Lumyte.TextEditing;
using Lumyte.UI.Windowing;
using Lumyte.UI.Windowing.TextInput;
using Lumyte.Windowing.Abstractions;

namespace Lumyte.UI.Menus.Sample;

// An explicitly borrowed deterministic backend, not an OS IME implementation.
internal sealed class MenusTextBackend : ITextInputService, ITextInputQuiescence, ITextInputInputGate, IUiTextInputTargetResolver
{
    private Session? _current;
    private int _gates;

    public TextInputFeatures Features => TextInputFeatures.CommittedText | TextInputFeatures.Composition | TextInputFeatures.Geometry;

    public bool IsInputIdle => _current?.Status.IsComposing != true;

    public bool IsCandidateInputIdle => true;

    internal int Acquisitions { get; private set; }

    internal bool HasPreedit => _current?.Document.CaptureSnapshot().Composition is not null;

    public TextInputTarget Resolve(UiWindowId focus, UiWindowId presentation, Guid surface, Guid editor) => new(new WindowId(focus.ManagerId, focus.Value), new WindowId(presentation.ManagerId, presentation.Value), surface, editor);

    public ITextInputSession Begin(TextInputTarget target, TextDocument document, ITextDocumentNavigator navigator) => _current = new(target, document, navigator);

    public void Advance() => _current?.Advance();

    public IReadOnlyList<TextInputKey> DrainKeys() => [];

    public IDisposable AcquireInputGate(bool allowComposition = false)
    {
        _gates++;
        Acquisitions++;
        return new Gate(() => _gates--);
    }

    public void Dispose()
    {
        if (_gates != 0)
        {
            throw new InvalidOperationException("A panel editing lease was leaked.");
        }

        _current?.Dispose();
    }

    internal void BeginPreedit()
    {
        Session session = _current ?? throw new InvalidOperationException("No actual editing session.");
        using TextDocumentTransaction edit = session.Document.BeginEdit(TextEditOrigin.Platform);
        edit.SetComposition(new(Guid.NewGuid(), new(0, 0), []));
        edit.Commit();
    }

    private sealed class Gate(Action release) : IDisposable
    {
        private bool _disposed;

        public void Dispose()
        {
            if (!_disposed)
            {
                _disposed = true;
                release();
            }
        }
    }

    private sealed class Session(TextInputTarget target, TextDocument document, ITextDocumentNavigator navigator) : TextInputSessionBase(target, document, navigator, 1)
    {
        protected override void ReleaseCore()
        {
        }
    }
}
```

<!-- lumyte:arguments -->
```csharp
[global::Lumyte.Documentation.Tests.DocumentationTestAssets.FontFile]
```
