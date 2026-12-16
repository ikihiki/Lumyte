# UI：階層一覧

フォルダーのように親子関係がある場合は `TreeView` を使います。親に子があるかどうかと、実際の子の取得は分けて指定できます。

部品別の使い方：[TreeView](components/tree-view.md)

## 1段だけ展開する

青い親行の左端にある開閉部分を押してみましょう。オレンジと緑の子が1行ずつ現れます。

<!-- lumyte:example id=branches kind=drawing2d -->
```csharp
using Lumyte.Mathematics.Colors;
using Lumyte.UI.Collections;
using static Lumyte.UI.Collections.Compose;
using static Lumyte.UI.Compose;

return UiPreview.Show(() =>
    TreeView<string>(roots: new[] { "root" }, keySelector: key => key,
        hasChildren: key => key == "root",
        childrenSelector: _ => new[] { "a", "b" }, height: 144)[
        TreeViewFactory<string>().Item()[
            (key, _) => Rectangle(width: 144, height: 32,
                fill: key switch {
                    "root" => SRgba<float>.Blue,
                    "a" => SRgba<float>.Orange,
                    _ => SRgba<float>.Green
                })]
    ]);
```

<!-- lumyte:verify -->
```csharp
if (example.Record().Count == 0)
{
    throw new InvalidOperationException("The preview must draw its initial state.");
}
```

子を持たない行には `hasChildren` で `false` を返します。
閉じた枝の奥の項目まで直接移動したい場合は、下の例のように `keyPathSelector` で根からの経路も渡します。

## 手元での実行と検証

フォントファイルをIDの後へ明示指定してください。フォント・native libraryがなければ失敗し、代替実装へ切り替えません。

<!-- lumyte:example id=workflow lane=integration -->
```csharp
using System.Text.Json;
using Lumyte.Diagnostics.UI.Automation.Contracts;
using Lumyte.Graphics.Text.Parley;
using Lumyte.UI;
using Lumyte.UI.Application;
using Lumyte.UI.Application.Diagnostics;
using Lumyte.UI.Application.Headless;
using Lumyte.UI.Automation;
using Lumyte.UI.Collections;
using Lumyte.UI.Media.Parley;
using static Lumyte.UI.Application.Compose;
using static Lumyte.UI.Collections.Compose;
using static Lumyte.UI.Media.Compose;

if (args.Length != 1)
{
    Console.Error.WriteLine("Usage: Lumyte.UI.TreeView.Sample <explicit-font.ttf>");
    return 2;
}

var wire = new UiRemotePlan(11, "count", [new("role", Role: "tree")]);
byte[] encoded = JsonSerializer.SerializeToUtf8Bytes(wire, UiAutomationJsonContext.Default.UiRemotePlan);
if (UiRemoteSchema.ParsePlan(System.Text.Encoding.UTF8.GetString(encoded)).SchemaVersion != 11)
{
    throw new InvalidOperationException("The closed schema-eleven source-generated metadata failed.");
}

using var engine = new ParleyTextEngine2D();
string family;
using (FileStream font = File.OpenRead(args[0]))
{
    family = engine.AddFont(font);
}

var provider = new ParleyTextLayoutProvider(engine, new() { FontFamily = family });
UiApplicationWindowContext? context = null;
var opened = new TaskCompletionSource(TaskCreationOptions.RunContinuationsAsynchronously);
int templates = 0;
UiApplicationBuilder builder = UiApplication.CreateBuilder([]);
builder.UseHeadless(new() { ClientSize = new(400, 240) });
builder.UseDiagnostics(new() { Target = new() { AllowInput = true } });
builder.UseWindows(_ => [Window(
    "main",
    "TreeView",
    root: value =>
    {
        context = value;
        Lumyte.UI.Compose.Definitions.Widget Render(string key, Lumyte.UI.Collections.Compose.Definitions.TreeView<string> owner)
        {
            templates++;
            return Text(value: key, layoutProvider: provider, height: 24);
        }

        return TreeView<string>(
            roots: new[] { "root" },
            keySelector: key => key,
            hasChildren: key => key == "root",
            childrenSelector: _ => Enumerable.Range(0, 1000).Select(index => "child" + index).ToArray(),
            keyPathSelector: key => key == "root" ? new[] { "root" } : new[] { "root", key },
            virtualization: new UiItemVirtualization(24, 2),
            testId: "tree",
            height: 240)[
            TreeViewFactory<string>().Item()[Render]];
    },
    initialClientSize: new(400, 240),
    onOpened: _ => opened.TrySetResult())]);
await using UiApplication app = builder.Build();
Task running = app.RunAsync();
await opened.Task.WaitAsync(TimeSpan.FromSeconds(15));
var page = new UiAutomationPage(context!.Automation);
await page.GetByTestId("tree").GetByItemKey("child999").BringIntoViewAsync();
await page.GetByTestId("tree").SelectOptionAsync("child999");
await context.Automation.RunOnUiThreadAsync(surface =>
{
    var tree = (TreeViewElement<string>)surface.RootElement;
    UiAutomationNode child = surface.CaptureAutomationSnapshot().Nodes.Single(node => node.OptionKey == "child999");
    if (tree.SelectedKey != "child999" || child.TreeItem != new UiTreeItemState(1, "root") || templates > 40)
    {
        throw new InvalidOperationException("Tree path reveal, hierarchy metadata or bounded realization failed.");
    }

    tree.SetExpanded("root", false);
    surface.UpdateLayout();
    if (tree.VisibleKeys.Count != 1 || tree.SelectedKey != "child999")
    {
        throw new InvalidOperationException("Collapse did not retain logical selection.");
    }

    return true;
});
await app.StopAsync();
await running;
Console.WriteLine("Lazy TreeView path reveal and bounded selection passed.");
return 0;
```

<!-- lumyte:arguments -->
```csharp
[global::Lumyte.Documentation.Tests.DocumentationTestAssets.FontFile]
```
