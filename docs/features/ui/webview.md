# WebViewの内部契約（開発用）

WebViewの起動が終わる前にページ移動を要求した場合、要求はいつ送られるのでしょうか。
ここでは実際のWebページを開かず、送信先をリストに置き換えてセッションの動作だけを観察します。
内部APIを使う開発用の例です。アプリに組み込む場合は[CEFの例](webview-cef.md)を参照してください。

## 準備が終わるまで要求を保留する

開始時に1件の移動を要求済みです。「準備完了」を押すと `Creating` から `Ready` に変わり、送信数が0から1になります。
同じボタンを押し直しても送信数は増えません。ネットワーク接続やWebGPUは不要です。

<!-- lumyte:example id=ready kind=signals -->
```csharp
using Lumyte.UI.WebView;

var sent = new List<WebViewCommand>();
var view = new UiWebViewSession(new("https://example.invalid/"), () => { }, sent.Add);
view.NavigateAsync(new("https://example.invalid/help")).GetAwaiter().GetResult();

preview.Text("状態", () => view.State);
preview.Text("送信数", () => sent.Count);
preview.Button("準備完了", () => view.Update(UiWebViewState.Ready));
```

<!-- lumyte:verify -->
```csharp
if (sent.Count != 0) throw new InvalidOperationException("Request must wait for readiness.");
preview.Invoke("準備完了");
preview.Invoke("準備完了");
if (sent.Count != 1 || sent[0].Sequence != 1)
{
    throw new InvalidOperationException("Ready must deliver a pending request only once.");
}
```

`NavigateAsync` がここで返すのは要求を受け付けた結果で、ページの読み込み完了ではありません。
準備完了を通知すると保留中の要求が取り出されるので、二重に配送されないことも確認できます。

## 手元での実行と検証

状態遷移・コマンドと、描画結果を受け渡すバッファーの寿命を検証します。内部APIにアクセスできるRunner内で実行してください。

```sh
dotnet run --project samples/Lumyte.Documentation.Runner -- --id features/ui/webview.md#workflow --selfcheck
```

<!-- lumyte:example id=workflow lane=integration -->
```csharp
using Lumyte.UI;
using Lumyte.UI.WebView;
using WebViewCompose = Lumyte.UI.WebView.Compose;

if (args.Any(argument => argument != "--selfcheck"))
{
    Console.Error.WriteLine("Usage: Lumyte.UI.WebView.Sample [--selfcheck] (engine-free; no browser, GPU or network)");
    return 1;
}

var commands = new List<WebViewCommand>();
var session = new UiWebViewSession(new("https://example.invalid/help"), () => { }, commands.Add);
await session.NavigateAsync(new("https://example.invalid/next"));
Check(commands.Count == 0, "Creating must defer commands.");
session.Update(UiWebViewState.Ready);
Check(commands.Count == 1 && commands[0].Sequence == 1, "Ready must accept the queued navigation once.");
using (var surface = new UiSurface(WebViewCompose.WebView(session: session, automationName: "Help")))
{
    surface.SetViewport(new(320, 200));
    surface.UpdateLayout();
    UiElement element = surface.RootElement;
    surface.Rebuild(WebViewCompose.WebView(session: session, automationName: "Help rebuilt"));
    surface.UpdateLayout();
    Check(ReferenceEquals(element, surface.RootElement) && commands.Count == 1, "Rebuild must borrow, not navigate.");
}

Check(session.State == UiWebViewState.Ready && !session.ImeAvailable, "Unmount must not close the window-owned session or claim IME.");
var budget = new WebViewPixelBudget(8);
using (var mailbox = new WebViewPixelMailbox(budget))
{
    byte[] callback = [1, 2, 3, 255];
    Check(mailbox.Publish(callback, 1, 1, 0), "First callback must fit.");
    Array.Clear(callback);
    using WebViewPixelMailbox.PixelLease reader = mailbox.Take()!;
    Check(reader.Bytes[0] == 1, "Callback memory must be copied.");
    Check(mailbox.Publish(callback, 1, 1, 0) && budget.Used == 8, "Reader and latest must share the budget.");
    mailbox.Resize(1);
    Check(!mailbox.Publish(callback, 1, 1, 0) && budget.Used == 4, "Resize must reject stale callbacks without retiring readers.");
    mailbox.Dispose();
    Check(reader.Bytes[0] == 1 && budget.Used == 4, "Close must retain leased CPU pixels.");
}

Check(budget.Used == 0, "All CPU pixel leases must retire.");
session.Update(UiWebViewState.Closing);
session.Update(UiWebViewState.Closed);
Console.WriteLine("WebView selfcheck passed: engine-free queue, passive rebuild, borrowed lifetime, callback copy, bounded pixels, resize generation and lease retirement. No browser rendering/input/GPU/IME claim.");
return 0;

static void Check(bool condition, string message)
{
    if (!condition)
    {
        throw new InvalidOperationException(message);
    }
}
```
