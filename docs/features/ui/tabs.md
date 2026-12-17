# UI：タブと折り畳み

同じ場所で内容を切り替えるには `TabView`、今の内容を残したまま詳細を開くには `Expander` を使います。

部品別の使い方：[Expander](components/expander.md) ／ [TabView](components/tab-view.md) ／ [TabItem](components/tab-item.md)

## 見出しと中身を対応させる

左に並ぶ「配送先」と「配送日」を交互に押してください。右側にそれぞれの設定内容が表示されます。

<!-- lumyte:example id=panels kind=drawing2d -->
```csharp
using Lumyte.UI.Controls;
using static Lumyte.UI.Compose;
using static Lumyte.UI.Controls.Compose;
using static Lumyte.UI.Media.Compose;

return UiPreview.WithText(font =>
{
    Lumyte.UI.Controls.Compose.Definitions.TabItem Tab(string key, string title, string value) =>
        TabItem(key: key)[
            TabItem.Header()[Text(value: title, layoutProvider: font)],
            TabItem.Content()[Text(value: value, layoutProvider: font)]
        ];

    return TabView(selectedKey: "address", headerWidth: 112, headerHeight: 40)[
        Tab("address", "配送先", "東京・自宅"),
        Tab("date", "配送日", "明日の午前中")];
});
```

<!-- lumyte:verify -->
```csharp
if (example.Record().Count == 0) throw new InvalidOperationException("Missing initial drawing.");
example.MovePointer(new(48, 62));
example.Click();
if (example.Record().Count == 0 || example.Snapshot.Revision != 1) throw new InvalidOperationException("Expected click 1: operation.");
example.MovePointer(new(48, 20));
example.Click();
if (example.Record().Count == 0 || example.Snapshot.Revision != 2) throw new InvalidOperationException("Expected click 2: operation.");
```

最初に選ぶタブは `selectedKey` で指定します。キーは各タブに一つずつ付け、見出しと内容を同じ `TabItem` に入れます。
画面の履歴を残したい場合は[ページ遷移](navigation.md)を使います。

<!-- docs:from-component expander -->

## 手元での実行と検証

フォントファイルをIDの後へ明示指定してください。フォント・native libraryがなければ失敗し、代替実装へ切り替えません。

## 実行環境と操作

明示したfont、Headless UiApplication、借用text backendを使う実行例。
TabView、TabItem、Expanderを生成named slotで組み立て、通常の排他的入力leaseで操作する。
実際のTextBoxとParley文書がタブ切替・折り畳み後も同一であり、preeditが終了することを確認する。
借用backendはOS IMEではない。Windows、Browser、物理表示の確認を代替しない。

```sh
dotnet run --project samples/Lumyte.Documentation.Runner -c Release -- --id features/ui/tabs.md#workflow tests/Graphics/Lumyte.Graphics.Text.Parley.Tests/Fonts/DejaVuSans.ttf
dotnet run --project build -c Release -- --target Test --suite ui --feature tabs
dotnet run --project build -c Release -- --target Test --suite ui --feature tabs --aot
```

HeaderとContentは各0〜1個。`TabItem(key: "a")[TabItem.Header()[header], TabItem.Content()[content]]`を使う。
配置は`with`引数で指定し、GridCellやExpandedの所有wrapperを追加しない。

## 実行コード

<!-- lumyte:example id=workflow lane=integration -->
```csharp
using Lumyte.Graphics.Text.Parley;
using Lumyte.TextEditing;
using Lumyte.UI;
using Lumyte.UI.Application;
using Lumyte.UI.Application.Headless;
using Lumyte.UI.Automation;
using Lumyte.UI.Controls;
using Lumyte.UI.Tabs.Sample;
using Lumyte.UI.TextEditing;
using Lumyte.UI.TextEditing.Parley;
using static Lumyte.UI.Application.Compose;
using static Lumyte.UI.Compose;
using static Lumyte.UI.Controls.Compose;
using static Lumyte.UI.TextEditing.Compose;
using Widget = Lumyte.UI.Compose.Definitions.Widget;

if (args.Length != 1)
{
    Console.Error.WriteLine("Usage: Lumyte.UI.Tabs.Sample <explicit-font.ttf>");
    return 2;
}

using var engine = new ParleyTextEngine2D();
string family;
using (FileStream font = File.OpenRead(args[0]))
{
    family = engine.AddFont(font);
}

var provider = new ParleyUiTextLayoutProvider(engine, new() { FontFamily = family });
using var backend = new TabsTextBackend();
UiApplicationWindowContext? context = null;
var opened = new TaskCompletionSource(TaskCreationOptions.RunContinuationsAsynchronously);
int selectionChanges = 0;
int expansionChanges = 0;
UiApplicationBuilder builder = UiApplication.CreateBuilder([]).UseHeadless(new()
{
    ClientSize = new(400, 320),
    TextInputService = backend,
    TextInputTargets = backend,
}).UseTextInput(_ => provider);
builder.UseWindows(_ => [Window(
    "main",
    "Retained tabs",
    root: value =>
{
    context = value;
    Widget editorContent = TextBox(text: "retained", layoutProvider: provider, testId: "editor", width: 180, height: 40);
    Widget details = Expander(isExpanded: true, testId: "details", onChanged: _ => expansionChanges++)[Expander.Header()[Rectangle(width: 160, height: 24)], Expander.Content()[editorContent]];
    Widget editTab = TabItem(key: "edit", testId: "edit-tab")[TabItem.Header()[Rectangle(width: 120, height: 24)], TabItem.Content()[details]];
    Widget otherTab = TabItem(key: "other", testId: "other-tab")[TabItem.Header()[Rectangle(width: 120, height: 24)], TabItem.Content()[Rectangle(width: 180, height: 60)]];
    return TabView(selectedKey: "edit", testId: "tabs", onSelectionChanged: _ => selectionChanges++)[editTab, otherTab];
},
    onOpened: _ => opened.TrySetResult())]);
await using UiApplication app = builder.Build();
Task run = app.RunAsync();
await opened.Task.WaitAsync(TimeSpan.FromSeconds(15));
var page = new UiAutomationPage(context!.Automation);
await page.GetByTestId("editor").FillAsync("preserved edit");
TextBoxElement editor = await context.Automation.RunOnUiThreadAsync(surface => (TextBoxElement)surface.FindElement(surface.CaptureAutomationSnapshot().Nodes.Single(node => node.TestId == "editor").Id)!);
TextDocument originalDocument = await context.Automation.RunOnUiThreadAsync(_ => editor.Document);
await page.GetByTestId("editor").FocusAsync();
await context.Automation.NextFrameAsync();
await using (IUiAutomationInputLease lease = await context.Automation.AcquireInputAsync())
{
    await context.Automation.RunOnUiThreadAsync(surface =>
    {
        backend.BeginPreedit();
        UiAutomationNode other = surface.CaptureAutomationSnapshot().Nodes.Single(node => node.TestId == "other-tab");
        var point = new System.Numerics.Vector2(other.ActionableBounds.X + 2, other.ActionableBounds.Y + 2);
        lease.Dispatch(surface, new UiPointerInput(lease.PointerId, UiPointerPhase.Down, point));
        lease.Dispatch(surface, new UiPointerInput(lease.PointerId, UiPointerPhase.Up, point));
        return true;
    });
}

await context.Automation.NextFrameAsync();
await context.Automation.NextFrameAsync();
await page.Expect(page.GetByTestId("editor")).ToBeHiddenAsync();
if (backend.HasPreedit || selectionChanges != 1)
{
    throw new InvalidOperationException("Actual retained editor preedit survived tab deactivation.");
}

await page.GetByTestId("tabs").SelectOptionAsync("edit");
await page.GetByTestId("details").CollapseAsync();
await page.GetByTestId("details").CollapseAsync();
await page.Expect(page.GetByTestId("editor")).ToBeHiddenAsync();
await page.GetByTestId("details").ExpandAsync();
UiAutomationSnapshot snapshot = await page.SnapshotAsync();
if (snapshot.Nodes.Single(node => node.TestId == "details").IsExpanded != true || expansionChanges != 2 || selectionChanges != 2)
{
    throw new InvalidOperationException("Accepted expansion or selection did not match ordinary input.");
}

await app.Dispatcher.InvokeAsync(() =>
{
    UiSurface surface = context.View.CurrentSurface!;
    UiAutomationNode editorNode = surface.CaptureAutomationSnapshot().Nodes.Single(node => node.TestId == "editor");
    if (!ReferenceEquals(editor, surface.FindElement(editorNode.Id)) || !ReferenceEquals(originalDocument, editor.Document)
        || editor.Document.CaptureSnapshot().CommittedText != "preserved edit")
    {
        throw new InvalidOperationException("Retained editor identity changed.");
    }
});
await app.StopAsync();
await run;
TabsDiagnosticsSmoke.Run();
Console.WriteLine("C8 retained TabView/TabItem/Expander with real Parley editing and ordinary leases passed.");
return 0;
```

## TabsDiagnosticsSmoke

<!-- lumyte:declarations -->
```csharp
using System.Diagnostics;
using System.Text.Json;
using Lumyte.Diagnostics;
using Lumyte.Diagnostics.UI.Automation;
using Lumyte.Diagnostics.UI.Automation.Contracts;
using Lumyte.UI.Controls;
using Lumyte.UI.SampleSupport;
using static Lumyte.UI.Controls.Compose;

namespace Lumyte.UI.Tabs.Sample;

internal static class TabsDiagnosticsSmoke
{
    internal static void Run()
    {
        using var surface = new UiSurface(Expander(testId: "details")[Expander.Content()[Slider(value: 0.25, testId: "numeric")]]);
        surface.SetViewport(new(240, 160));
        surface.UpdateLayout();
        var host = new UiSampleAutomationHost(surface, _ =>
        {
            surface.UpdateLayout();
            return ValueTask.CompletedTask;
        });
        using var runtime = new UiAutomationDiagnosticsRuntime(TimeProvider.System, new());
        using UiAutomationDiagnosticRegistration registration = runtime.Register("tabs", surface, host, new() { AllowInput = true });
        var operations = new DiagnosticOperationSet(new UiAutomationDiagnostics(runtime));
        var session = Guid.NewGuid();
        long frame = 0;
        Dictionary<string, DiagnosticValue> target = new() { ["target-id"] = DiagnosticValue.From(registration.TargetId.ToString("D")), ["duration-ms"] = DiagnosticValue.From(5000L) };
        var control = Guid.Parse(Call("control-acquire", target)["control-id"].String!);
        var expand = new UiRemotePlan(8, "expand", [new("test-id", Value: "details")]);
        Complete(expand, control, 1);
        Complete(expand, control, 2);
        if (!((ExpanderElement)surface.RootElement).IsExpanded)
        {
            throw new InvalidOperationException("Native diagnostic expansion did not use ordinary input.");
        }

        for (int version = 1; version <= 8; version++)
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

            if (version == 8)
            {
                UiRemoteSnapshot snapshot = JsonSerializer.Deserialize(bytes, UiAutomationJsonContext.Default.UiRemoteSnapshot)!;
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

## TabsTextBackend

<!-- lumyte:declarations -->
```csharp
using Lumyte.Platform.TextInput.Abstractions;
using Lumyte.TextEditing;
using Lumyte.UI.Windowing;
using Lumyte.UI.Windowing.TextInput;
using Lumyte.Windowing.Abstractions;

namespace Lumyte.UI.Tabs.Sample;

// An explicitly borrowed deterministic backend, not an OS IME implementation.
internal sealed class TabsTextBackend : ITextInputService, ITextInputQuiescence, ITextInputInputGate, IUiTextInputTargetResolver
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
