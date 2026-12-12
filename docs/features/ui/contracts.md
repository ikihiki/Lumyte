# UI：hostと描画の共有契約

Native／Browserの利用例から共有する入力・描画・Automationの接続です。補助型もこの文書からコンパイルします。

## UiAutomationExercise

## 実行環境と操作

UIサンプル専用の非配布補助です。UI本体の依存を増やさず、Input・Platform・Windowing・Drawing2Dを接続します。

- `UiHostInputRouter`は、加工後のordered sourceと生成元のWindow mapを借用します。両者のStreamIdは一致させます。Window／surfaceの生成・破棄はホストが管理します。
- `Recorded`で記録をqueueへ保存し、InputSystem.Updateが成功して戻った後に取得順でDispatchします。履歴から再開する場合はReadRecordsのHasGap／HasAcquisitionGapで影響するoriginをResetします。
- Attach後、初回と表示更新後のUpdateLayoutを成功させてから通常入力を渡します。layout・入力callbackの例外時は通常入力と描画を停止し、Reset／Detachで所有状態を清掃します。surfaceのDisposeより先にDetachします。
- `UiHostDrawing`は、Hosted原点と祖先clipをNative論理空間で合成します。rootを先に描き、GetHostedOrderの背面から前面へ各surfaceを記録します。入力にDPIを再適用しません。
- `UiHostPresenter`はサンプルのGPU提示を担当します。RGBA16FloatからUNORM表示先へ変換し、毎frameの完了を待ちます。

標準Platformの取得対象はkeyboard/mouseです。touch/penのrouter変換は統合fixtureで検証し、OSの取得能力とは分けて扱います。文字・IME、Popup manager、dragのsurface間移動は後続PRの対象です。

### 親RenderGraphとResources

`UiGraphFrame.AppendAsync`は呼び出し元のgraphへ2D passを追加します。UI用の内側graphは作りません。呼び出し元がtargetを一度だけimportし、同じgraphの`DrawingGraphBindings2D`、`PixelScale=1`のtarget、任意の`ResourceReference<Renderer2DResource>`を渡します。通常の`UiHostDrawing.Record`は`RenderGraphCanvas2D`にも利用できます。

frame ownerはpreparedとrendererだけを所有します。GPU完了後、command、compiled plan、frame owner、Reference、DI所有者の順に返却します。preparedの解放に失敗した場合はrendererを保持し、再度Disposeして解放を試せます。Append失敗時は親graph全体を破棄し、以前に成功したframeは別に返却します。

`UiSampleResources`は既存のAddGraphics2Dと公開pipeline keyを使うDI設定例です。Manager構築前にpipelineを設定し、host所有のdeviceを借用します。Browserではcooperative CPU実行を選び、初期化・取得・終了中のpumpを補助内で処理します。renderer作成時に既存の世代leaseを取得し、frame中の参照を差し替えません。独自のUI resource providerやUI本体の依存は追加しません。

サンプルは毎frame、取消tokenを渡さずにGPU完了を待ちます。並行frameや取消可能なホストでは、Waitの取消を完了と扱わず、実際の完了またはdevice退役までframe・plan・command・外部資源を保持してください。device復旧は既存のIGraphicsDeviceServiceとRebuildRuntimeAsyncを使い、新しいtarget/bindings/rendererを作ります。CPUのUiSurfaceは維持できます。自動復旧を行う常駐coordinatorはこのサンプルに含めません。

[設計と所有権](../../adr/ui/UI-0008-render-graph-and-resource-lifetime.md)／[実行と画素比較](rendering.md)／[Browserの選択方法](browser.md)

### UIの自動操作

`UiSampleAutomationHost`は、一つのsurfaceとframe進行処理を借りる専用モード用の例です。自動操作中は外部入力をsurfaceへ転送せず、中立の入力をleaseで予約します。leaseのDispatchは送信前にpointer/keyを追跡し、途中例外でも自分のCancel／KeyCancel→Upを配送して予約を返します。surface終了時もhost側の予約を残しません。通常ホストに組み込む場合は物理入力の中立待ちと保留、UI dispatcherを実装してください。

`UiAutomationExercise`は同じ保存Buttonをrole/nameで検索し、Click→indicator表示のExpect→Enter→focusのExpectを実行します。`UiSavedIndicator`は受動的な設定で、保存時に新しい宣言を構築します。Elementは維持され、設定差分からlayout/inputを無効化します。

`UiSampleScreenshotHost`は実readbackができる場合だけPNG取得を提供します。`UiSampleScreenshot`は新しいsurface描画をoffscreenで完了し、RGBA8の実画素をPNGへ符号化します。取消はGPU使用前または完了待機後に確認し、使用中の資源を早期返却しません。他のHosted surfaceやWindow装飾は含みません。

## 実行コード

<!-- lumyte:declarations -->
```csharp
using Lumyte.Input.Abstractions;
using Lumyte.Mathematics.Colors;
using Lumyte.UI.Automation;
using static Lumyte.UI.Compose;

namespace Lumyte.UI.SampleSupport;

internal static class UiAutomationExercise
{
    internal static UiSurface CreateSurface(Action? clicked = null)
    {
        bool saved = false;
        UiSurface? surface = null;
        surface = new(Build());
        return surface;

        Definitions.Widget Build() => Panel()[Stack(spacing: 8)[Button(testId: "save", automationName: "保存", width: 160, height: 80, onClick: Save)[Rectangle(width: 160, height: 80, fill: new SRgba<float>(0.2f, 0.5f, 0.9f, 1))], new UiSavedIndicator { IsVisible = saved }]];

        void Save()
        {
            saved = true;
            surface!.Rebuild(Build());
            clicked?.Invoke();
        }
    }

    internal static async Task RunAsync(IUiAutomationHost host)
    {
        var page = new UiAutomationPage(host, new() { Timeout = TimeSpan.FromSeconds(30) });
        UiLocator save = page.GetByRole(UiRole.Button, name: "保存");
        await save.ClickAsync();
        await page.Expect(page.GetByTestId("saved-indicator")).ToBeVisibleAsync();
        await save.PressAsync(Key.Enter);
        await page.Expect(save).ToBeFocusedAsync();
        Console.WriteLine("UI automation passed: Save click, visible indicator and Enter activation.");
    }
}
```

## UiCaptureDiagnostics

<!-- lumyte:declarations -->
```csharp
using System.Diagnostics;
using System.Diagnostics.Tracing;
using System.Text;
using System.Text.Json;

namespace Lumyte.UI.SampleSupport;

/// <summary>Explicitly enabled, bounded sample-only capture observations.</summary>
internal sealed class UiCaptureDiagnostics : EventListener
{
    private const int TerminalArchiveBytes = 16384;
    private static UiCaptureDiagnostics? _instance;
    private readonly object _gate = new();
    private readonly Queue<string> _events = new();
    private readonly Dictionary<long, string> _requests = new();
    private readonly HashSet<long> _terminal = [];
    private readonly Dictionary<long, string[]> _terminalFrames = new();
    private readonly Dictionary<(Guid Run, long Frame), Dictionary<long, string>> _open = new();
    private readonly Dictionary<(Guid Run, long Frame), string> _last = new();
    private readonly Dictionary<long, HashSet<(Guid Run, long Frame)>> _relations = new();
    private readonly Action<string>? _sink;
    private long _dropped;
    private long _streamed;

    internal UiCaptureDiagnostics(Action<string>? sink = null)
    {
        _sink = sink;
    }

    internal static void Enable(Action<string>? sink = null)
    {
        try
        {
            _instance ??= new(sink);
        }
        catch (Exception)
        {
            // Unsupported diagnostic runtimes keep the application path unchanged.
        }
    }

    internal static string GetSnapshot()
    {
        try
        {
            return _instance?.Snapshot() ?? "{\"enabled\":false}";
        }
        catch (Exception)
        {
            return "{\"enabled\":true,\"observerError\":true}";
        }
    }

    internal string Snapshot()
    {
        lock (_gate)
        {
            using var output = new MemoryStream();
            using (var writer = new Utf8JsonWriter(output))
            {
                writer.WriteStartObject();
                writer.WriteBoolean("enabled", true);
                writer.WriteNumber("dropped", _dropped);
                writer.WriteNumber("streamed", _streamed);
                writer.WriteStartArray("events");
                foreach (string item in _events)
                {
                    writer.WriteRawValue(item);
                }

                writer.WriteEndArray();
                writer.WriteStartArray("requests");
                foreach (string item in _requests.Values)
                {
                    writer.WriteRawValue(item);
                }

                writer.WriteEndArray();
                writer.WriteStartArray("relations");
                foreach ((long request, HashSet<(Guid Run, long Frame)> frames) in _relations)
                {
                    foreach ((Guid run, long frame) in frames)
                    {
                        writer.WriteStartObject();
                        writer.WriteNumber("requestId", request);
                        writer.WriteString("profileRunId", run);
                        writer.WriteNumber("frameId", frame);
                        writer.WriteEndObject();
                    }
                }

                writer.WriteEndArray();
                writer.WriteStartArray("terminalFrames");
                foreach (string[] frames in _terminalFrames.Values)
                {
                    foreach (string frame in frames)
                    {
                        writer.WriteRawValue(frame);
                    }
                }

                writer.WriteEndArray();
                writer.WriteStartArray("lastStages");
                foreach (string item in _last.Values)
                {
                    writer.WriteRawValue(item);
                }

                writer.WriteEndArray();
                writer.WriteStartArray("openStages");
                foreach (Dictionary<long, string> stages in _open.Values)
                {
                    foreach (string item in stages.Values)
                    {
                        writer.WriteRawValue(item);
                    }
                }

                writer.WriteEndArray();
                writer.WriteEndObject();
            }

            return Encoding.UTF8.GetString(output.ToArray());
        }
    }

    protected override void OnEventSourceCreated(EventSource eventSource)
    {
        if (eventSource.Name == "Lumyte-UI-Application-Profiling")
        {
            EnableEvents(eventSource, EventLevel.Informational, (EventKeywords)19);
        }
    }

    protected override void OnEventWritten(EventWrittenEventArgs eventData)
    {
        try
        {
            Observe(eventData);
        }
        catch (Exception)
        {
            // Sample diagnostics cannot affect application work, exceptions or deadlines.
        }
    }

    private static string Record(EventWrittenEventArgs item)
    {
        using var output = new MemoryStream();
        using (var writer = new Utf8JsonWriter(output))
        {
            writer.WriteStartObject();
            writer.WriteNumber("eventId", item.EventId);
            writer.WriteString("name", item.EventName);
            writer.WriteNumber("ticks", Stopwatch.GetTimestamp());
            writer.WriteNumber("frequency", Stopwatch.Frequency);
            writer.WriteStartObject("data");
            for (int i = 0; i < item.Payload!.Count; i++)
            {
                string name = item.PayloadNames![i];
                switch (item.Payload![i])
                {
                    case Guid value:
                        writer.WriteString(name, value);
                        break;
                    case long value:
                        writer.WriteNumber(name, value);
                        break;
                    case int value:
                        writer.WriteNumber(name, value);
                        break;
                    case bool value:
                        writer.WriteBoolean(name, value);
                        break;
                    default:
                        writer.WriteNull(name);
                        break;
                }
            }

            writer.WriteEndObject();
            writer.WriteEndObject();
        }

        return Encoding.UTF8.GetString(output.ToArray());
    }

    private string TerminalFrame(long request, (Guid Run, long Frame) frame)
    {
        using var output = new MemoryStream();
        using (var writer = new Utf8JsonWriter(output))
        {
            writer.WriteStartObject();
            writer.WriteNumber("requestId", request);
            writer.WriteString("profileRunId", frame.Run);
            writer.WriteNumber("frameId", frame.Frame);
            writer.WriteString("observation", "atTerminal");
            writer.WriteStartArray("openStages");
            if (_open.TryGetValue(frame, out Dictionary<long, string>? stages))
            {
                foreach (string stage in stages.Values)
                {
                    writer.WriteRawValue(stage);
                }
            }

            writer.WriteEndArray();
            writer.WritePropertyName("lastStage");
            if (_last.TryGetValue(frame, out string? last))
            {
                writer.WriteRawValue(last);
            }
            else
            {
                writer.WriteNullValue();
            }

            writer.WriteEndObject();
        }

        return Encoding.UTF8.GetString(output.ToArray());
    }

    private void Observe(EventWrittenEventArgs item)
    {
        if (item.EventId is not (1 or 2 or 5 or 7 or 12) || item.Payload is null)
        {
            return;
        }

        lock (_gate)
        {
            if (item.EventId == 12)
            {
                CaptureRecord(item);
                return;
            }

            ObserveFrame(item);
        }
    }

    private void CaptureRecord(EventWrittenEventArgs item)
    {
        string record = Record(item);
        long request = (long)item.Payload![0]!;
        int phase = (int)item.Payload![4]!;
        bool terminal = phase is 8 or 9 or 10;
        if (!_requests.ContainsKey(request) && _requests.Count >= 16)
        {
            long evicted = _requests.Keys.First();
            _requests.Remove(evicted);
            _terminal.Remove(evicted);
            _terminalFrames.Remove(evicted);
            _dropped++;
        }

        if (!_terminal.Contains(request) || terminal)
        {
            _requests[request] = record;
        }

        if (!_relations.TryGetValue(request, out HashSet<(Guid Run, long Frame)>? frames))
        {
            if (_relations.Count >= 16)
            {
                _relations.Remove(_relations.Keys.First());
                _dropped++;
            }

            _relations[request] = frames = [];
        }

        var key = ((Guid)item.Payload![1]!, (long)item.Payload![2]!);
        if (key.Item2 != 0)
        {
            if (frames.Count >= 4)
            {
                frames.Clear();
                _dropped++;
            }

            frames.Add(key);
        }

        Add(record, terminal);
        if (phase == 3 && _open.TryGetValue(key, out Dictionary<long, string>? stages))
        {
            foreach (string stage in stages.Values)
            {
                Add(stage, false);
            }
        }

        if (terminal && _terminal.Add(request))
        {
            string[] archive = frames.Select(frame => TerminalFrame(request, frame)).ToArray();
            while (_terminalFrames.Count != 0 && _terminalFrames.Values.Sum(items => items.Sum(value => value.Length)) + archive.Sum(value => value.Length) > TerminalArchiveBytes)
            {
                _terminalFrames.Remove(_terminalFrames.Keys.First());
                _dropped++;
            }

            if (archive.Sum(value => value.Length) <= TerminalArchiveBytes)
            {
                _terminalFrames[request] = archive;
            }
            else
            {
                _dropped++;
            }
        }

        if (_terminal.Contains(request))
        {
            _relations.Remove(request);
        }
    }

    private void ObserveFrame(EventWrittenEventArgs item)
    {
        var frame = ((Guid)item.Payload![0]!, (long)item.Payload![1]!);
        if (frame.Item2 == 0)
        {
            return;
        }

        if (item.EventId is 5 or 7)
        {
            if (_relations.Values.Any(frames => frames.Contains(frame)))
            {
                Add(Record(item), false);
            }

            return;
        }

        string record = Record(item);
        if (!_last.ContainsKey(frame) && _last.Count >= 4)
        {
            (Guid Run, long Frame) evicted = _last.Keys.FirstOrDefault(key => !_relations.Values.Any(frames => frames.Contains(key)));
            if (evicted == default)
            {
                _dropped++;
                return;
            }

            _last.Remove(evicted);
        }

        _last[frame] = record;
        long span = (long)item.Payload![2]!;
        if (!_open.TryGetValue(frame, out Dictionary<long, string>? open))
        {
            if (_open.Count >= 4)
            {
                (Guid Run, long Frame) evicted = _open.Keys.FirstOrDefault(key => !_relations.Values.Any(frames => frames.Contains(key)));
                if (evicted == default)
                {
                    _dropped++;
                    return;
                }

                _open.Remove(evicted);
                _dropped++;
            }

            _open[frame] = open = [];
        }

        if (item.EventId == 1)
        {
            if (open.Count >= 8)
            {
                open.Remove(open.Keys.First());
                _dropped++;
            }

            open[span] = record;
        }
        else
        {
            open.Remove(span);
            if (open.Count == 0)
            {
                _open.Remove(frame);
            }
        }

        if (_relations.Values.Any(frames => frames.Contains(frame)))
        {
            Add(record, false);
        }
    }

    private void Add(string record, bool terminal)
    {
        if (_events.Count >= 64)
        {
            _events.Dequeue();
            _dropped++;
        }

        _events.Enqueue(record);
        if (_sink is not null)
        {
            if (_streamed < 2048 || terminal)
            {
                _streamed++;
                try
                {
                    _sink("UI Capture trace: " + record);
                }
                catch (Exception)
                {
                    // A diagnostic transport failure must not interrupt state retention or application work.
                }
            }
            else
            {
                _dropped++;
            }
        }
    }
}
```

## UiGraphExercise

<!-- lumyte:declarations -->
```csharp
using Lumyte.Graphics.Abstractions;
using Lumyte.Graphics.Drawing2D;
using Lumyte.Graphics.Drawing2D.RenderGraph;
using Lumyte.Graphics.Pipelines;
using Lumyte.Mathematics.Colors;
using Lumyte.Resources;
using Lumyte.Resources.Graphics.Drawing2D;
using static Lumyte.UI.Compose;
using Graph = Lumyte.Graphics.Pipelines.GraphicsPipelineBuilder;

namespace Lumyte.UI.SampleSupport;

internal static class UiGraphExercise
{
    internal static async Task RunAsync(IGraphicDevice device, bool resources)
    {
        await using UiSampleResources? configuration = resources ? await UiSampleResources.CreateAsync(device) : null;
        ResourceReference<Renderer2DResource>? reference = configuration?.Reference;
        if (reference is not null)
        {
            using ResourceLease<Renderer2DResource> lease = reference.Pin();
            if (lease.Value.Resources.Pipeline.Desc.Label != "ui-sample-configured-pipeline")
            {
                throw new InvalidOperationException("The configured resource pipeline was not selected.");
            }
        }

        foreach (bool load in new[] { false, true })
        {
            var description = new TextureDesc { Width = 96, Height = 64, Format = TextureFormat.Rgba8Srgb, Usage = TextureUsage.RenderAttachment | TextureUsage.CopySource };
            using IGraphicsTexture directTarget = device.CreateTexture(description);
            using IGraphicsTexture graphTarget = device.CreateTexture(description);
            byte[] blue = [0, 0, 255, 255];
            byte[]? first = null;
            for (int frame = 0; frame < 3; frame++)
            {
                Definitions.Widget root = frame == 2 ? Panel() : Panel()[Stack(orientation: UiOrientation.Horizontal)[Rectangle(width: frame == 0 ? 8 : 28, height: 12), Rectangle(width: 16, height: 12, fill: new SRgba<float>(1, 0, 0, 0.5f))]];
                using var surface = new UiSurface(root);
                surface.SetViewport(new(64, 32));
                surface.UpdateLayout();
                var direct = new Canvas2D();
                direct.Begin();
                direct.Scale(new(1.5f, 2));
                surface.Record(direct);
                var layered = new RenderGraphCanvas2D();
                layered.Begin();
                layered.Scale(new(1.5f, 2));
                surface.Record(layered);
                byte[] expected = await DrawAsync(device, directTarget, description, frame != 0, direct.End(), null, reference, load);
                byte[] actual = await DrawAsync(device, graphTarget, description, frame != 0, null, layered.End(), reference, load);
                if (!expected.AsSpan().SequenceEqual(actual))
                {
                    throw new InvalidOperationException($"Direct/graph UI pixels differ: frame {frame}, Load={load}.");
                }

                if (first is not null && actual.AsSpan().SequenceEqual(first))
                {
                    throw new InvalidOperationException("Moving/removing the widget did not replace the previous frame.");
                }

                first ??= actual;
                if (frame == 2)
                {
                    for (int i = 0; i < actual.Length; i += 4)
                    {
                        if (!actual.AsSpan(i, 4).SequenceEqual(blue))
                        {
                            throw new InvalidOperationException("Removed UI left stale pixels in the background.");
                        }
                    }
                }
            }
        }

        Console.WriteLine($"UI {(resources ? "Resources + parent graph" : "parent graph")} passed: exact direct/graph pixels, DPI (1.5, 2), Clear/Load, moved/removed UI and background restoration.");
    }

    internal static async Task<byte[]> DrawAsync(IGraphicDevice device, IGraphicsTexture texture, TextureDesc description, bool reused, DrawList2D? direct, RenderGraphDrawList2D? layered, ResourceReference<Renderer2DResource>? reference, bool load, SRgba<float>? clearColor = null)
    {
        uint width = description.Width;
        uint height = description.Height;
        using IGraphicsTextureView view = texture.CreateView();
        uint alignment = device.GetTextureCopyLayout(description.Format).BytesPerRowAlignment;
        uint pitch = (((width * 4) + alignment - 1) / alignment) * alignment;
        using IGraphicsBuffer<byte> readback = device.CreateBuffer<byte>(new() { Count = pitch * height, Usage = BufferUsage.CopyDestination, Memory = MemoryPreference.Readback });
        await using var session = new GraphicsPipelineSession(device, new GraphicsSessionLayoutBuilder().Build(), new());
        using Graph graph = session.CreateBuilder();
        GraphicsPipelineTexture target = Lumyte.Graphics.RenderGraph.RenderGraphInputImports.Texture(graph, texture, reused ? TextureState.CopySource : TextureState.Undefined, reused ? new(PipelineStage.Copy, ResourceAccess.CopyRead) : default);
        var color = new BarrierScope(PipelineStage.ColorOutput, ResourceAccess.ColorWrite);
        var copy = new BarrierScope(PipelineStage.Copy, ResourceAccess.CopyRead);
        var host = new BarrierScope(PipelineStage.Host, ResourceAccess.HostRead);
        if (layered is not null && load)
        {
            Lumyte.Graphics.RenderGraph.RenderGraphInputImports.ClearTexture(graph, target, new(0, 0, 1, 1), "scene.display-linear-background");
        }

        using UiGraphFrame? ui = layered is null ? null : await UiGraphFrame.AppendAsync(session, graph, layered, new() { Texture = target, Description = description, PixelScale = 1, LoadOp = load ? AttachmentLoadOp.Load : AttachmentLoadOp.Clear, ClearColor = clearColor ?? new(0, 0, 1, 1) }, new(graph), DrawingCommandRenderers2D.CreateDefault(), reference, frameTarget: new(texture, reused ? TextureState.CopySource : TextureState.Undefined, reused ? new(PipelineStage.Copy, ResourceAccess.CopyRead) : default));
        if (layered is not null)
        {
            Lumyte.Graphics.RenderGraph.RenderGraphInputImports.ReadbackTexture(graph, target, readback, width, height, pitch, "ui.readback");
        }

        using Renderer2D? renderer = direct is null ? null : reference?.CreateRenderer() ?? new(device, DrawingCommandRenderers2D.CreateDefault());
        using PreparedDraw2D? prepared = direct is null ? null : await renderer!.PrepareAsync(direct, new() { View = view, PixelScale = 1, LoadOp = load ? AttachmentLoadOp.Load : AttachmentLoadOp.Clear, ClearColor = clearColor ?? new(0, 0, 1, 1) });
        using CompiledGraphicsPipeline? plan = layered is null ? null : graph.Compile();
        if (plan is not null && (plan.PassNames[^1] != "ui.readback" || (load && plan.PassNames[0] != "scene.display-linear-background")))
        {
            throw new InvalidOperationException("UI and surrounding passes escaped the parent graph order.");
        }

        if (plan is not null)
        {
            await plan.ExecuteAsync();
        }
        else
        {
            using IGraphicsCommandBuffer commands = device.CreateCommandBuffer(new());
            commands.Barrier(new TextureBarrierDesc { Texture = texture, Range = new(0, 1, 0, 1), Before = reused ? copy : default, BeforeState = reused ? TextureState.CopySource : TextureState.Undefined, AfterState = TextureState.ColorAttachment, After = color });
            if (load)
            {
                Clear(commands, view);
            }

            prepared!.Record(commands);
            commands.Barrier(new TextureBarrierDesc { Texture = texture, Range = new(0, 1, 0, 1), BeforeState = TextureState.ColorAttachment, AfterState = TextureState.CopySource, Before = color, After = copy });
            Copy(commands);
            commands.Barrier(new BufferBarrierDesc<byte> { Buffer = readback.SliceElements(0, readback.Count), Before = new(PipelineStage.Copy, ResourceAccess.CopyWrite), After = host });
            commands.Finish();
            using IGraphicsSubmission submission = device.Queue.Submit([commands]);
            await submission.WaitAsync();
        }

        await readback.MapAsync();
        byte[] bytes = new byte[checked((int)readback.Count)];
        readback.CopyTo(bytes);
        readback.Unmap();
        byte[] pixels = new byte[width * height * 4];
        for (int y = 0; y < height; y++)
        {
            bytes.AsSpan(checked((int)(y * pitch)), (int)width * 4).CopyTo(pixels.AsSpan(y * (int)width * 4));
        }

        return pixels;

        void Copy(IGraphicsCommandBuffer buffer) => buffer.CopyTextureToBuffer(new() { Texture = texture, Width = width, Height = height }, new() { Buffer = readback.SliceElements(0, readback.Count), BytesPerRow = pitch, RowsPerImage = height });
    }

    private static void Clear(IGraphicsCommandBuffer commands, IGraphicsTextureView view)
    {
        IRenderEncoder pass = commands.BeginRenderPass(new() { ColorAttachments = [new() { View = view, LoadOp = AttachmentLoadOp.Clear, StoreOp = AttachmentStoreOp.Store, ClearValue = new(0, 0, 1, 1) }] });
        pass.End();
    }
}
```

## UiGraphFrame

<!-- lumyte:declarations -->
```csharp
using Lumyte.Graphics.Abstractions;
using Lumyte.Graphics.Drawing2D;
using Lumyte.Graphics.Drawing2D.RenderGraph;
using Lumyte.Graphics.Pipelines;
using Lumyte.Resources;
using Lumyte.Resources.Graphics.Drawing2D;
using Lumyte.Resources.Graphics.Drawing2D.RenderGraph;
using Graph = Lumyte.Graphics.Pipelines.GraphicsPipelineBuilder;

namespace Lumyte.UI.SampleSupport;

internal sealed class UiGraphFrame : IDisposable
{
    private readonly IDisposable _prepared;
    private readonly IDisposable _renderer;
    private bool _preparedReturned;
    private bool _rendererReturned;

    internal UiGraphFrame(IDisposable prepared, IDisposable renderer)
    {
        _prepared = prepared;
        _renderer = renderer;
    }

    public void Dispose()
    {
        if (!_preparedReturned)
        {
            _prepared.Dispose();
            _preparedReturned = true;
        }

        if (!_rendererReturned)
        {
            _renderer.Dispose();
            _rendererReturned = true;
        }
    }

    internal static async ValueTask<UiGraphFrame> AppendAsync(GraphicsPipelineSession? session, Graph graph, RenderGraphDrawList2D list, RenderTargetBinding2D target, DrawingGraphBindings2D bindings, DrawingCommandRenderers2D renderers, ResourceReference<Renderer2DResource>? reference = null, CancellationToken cancellationToken = default, DrawingTextureInput2D? frameTarget = null)
    {
        ArgumentNullException.ThrowIfNull(graph);
        if (reference is null && renderers.IsBuiltin && !list.HasCallbackEffects && frameTarget is { } nativeTarget)
        {
            ArgumentNullException.ThrowIfNull(session);
            IGraphicDevice device = graph.Device ?? throw new InvalidOperationException("Drawing templates require a device.");
            DrawingRenderer2D standard = new StandardDrawingPipelineBuilder2D().Build(session);
            var resources = new DrawingPipelineResources2D(device);
            try
            {
                standard.AppendTo(
                    graph,
                    list,
                    new DrawingTarget2D
                    {
                        Image = nativeTarget,
                        Description = target.Description,
                        PixelScale = target.PixelScale,
                        PixelOrigin = target.PixelOrigin,
                        LoadOp = target.LoadOp,
                        ClearColor = target.ClearColor,
                    },
                    resources,
                    cancellationToken: cancellationToken);
                return new(standard, resources);
            }
            catch
            {
                standard.Dispose();
                resources.Dispose();
                throw;
            }
        }

        // Explicit resource-manager/custom-strategy or arbitrary-callback compatibility adapter.
        RenderGraphRenderer2D renderer = reference is null
            ? new(renderers, list, target, bindings)
            : reference.CreateRenderGraphRenderer(renderers, list, target, bindings);
        try
        {
            PreparedDrawingPasses2D prepared = await graph.Append2D(renderer, cancellationToken);
            return new(prepared, renderer);
        }
        catch (Exception failure)
        {
            try
            {
                renderer.Dispose();
            }
            catch (Exception cleanup)
            {
                throw new AggregateException(failure, cleanup);
            }

            throw;
        }
    }
}
```

## UiHostDrawing

<!-- lumyte:declarations -->
```csharp
using System.Numerics;
using Lumyte.Graphics.Drawing2D;
using Lumyte.Windowing;
using Lumyte.Windowing.Abstractions;

namespace Lumyte.UI.SampleSupport;

internal static class UiHostDrawing
{
    internal static void Record(DrawingCanvas2D canvas, IWindow window, UiSurface surface)
    {
        if (!Drawable(window.State))
        {
            return;
        }

        ValidateScale(window.State.Scale);
        surface.SetViewport(window.State.ClientSize);
        surface.UpdateLayout();
        canvas.Save();
        try
        {
            canvas.Scale(window.State.Scale);
            canvas.ClipRect(new(0, 0, window.State.ClientSize.X, window.State.ClientSize.Y));
            surface.Record(canvas);
        }
        finally
        {
            canvas.Restore();
        }
    }

    internal static void Record(DrawingCanvas2D canvas, WindowNode node, UiSurface surface)
    {
        if (!node.IsEffectivelyVisible || node.Lifetime != WindowLifetime.Open || !Drawable(node.PresentationRoot.NativeWindow.State))
        {
            return;
        }

        ValidateScale(node.Scale);
        surface.SetViewport(node.ClientSize);
        surface.UpdateLayout();
        (Vector2 origin, Rect2D clip) = Geometry(node);
        canvas.Save();
        try
        {
            canvas.Scale(node.Scale);
            canvas.ClipRect(clip);
            canvas.Translate(origin);
            surface.Record(canvas);
        }
        finally
        {
            canvas.Restore();
        }
    }

    internal static (Vector2 Origin, Rect2D Clip) Geometry(WindowNode node)
    {
        var path = new Stack<WindowNode>();
        for (WindowNode current = node; current != node.PresentationRoot; current = current.Parent ?? throw new InvalidOperationException("A hosted node lost its presentation root."))
        {
            path.Push(current);
        }

        Vector2 size = node.PresentationRoot.ClientSize;
        Vector2 origin = default;
        var clip = new Rect2D(0, 0, size.X, size.Y);
        while (path.TryPop(out WindowNode? current))
        {
            origin += new Vector2(current.Bounds.X, current.Bounds.Y);
            float left = Math.Max(clip.X, origin.X);
            float top = Math.Max(clip.Y, origin.Y);
            float right = Math.Min(clip.X + clip.Width, origin.X + current.ClientSize.X);
            float bottom = Math.Min(clip.Y + clip.Height, origin.Y + current.ClientSize.Y);
            clip = new(left, top, Math.Max(0, right - left), Math.Max(0, bottom - top));
        }

        return (origin, clip);
    }

    internal static bool Drawable(WindowState state) => state.IsVisible && state.Lifetime == WindowLifetime.Open && state.PixelSize.Width > 0 && state.PixelSize.Height > 0;

    private static void ValidateScale(Vector2 scale)
    {
        if (!float.IsFinite(scale.X) || !float.IsFinite(scale.Y) || scale.X <= 0 || scale.Y <= 0)
        {
            throw new InvalidOperationException("The observed window scale must be finite and positive.");
        }
    }
}
```

## UiHostInputRouter

<!-- lumyte:declarations -->
```csharp
using System.Numerics;
using Lumyte.Input;
using Lumyte.Input.Abstractions;
using Lumyte.Platform.Abstractions;
using Lumyte.Windowing;
using Lumyte.Windowing.Abstractions;

namespace Lumyte.UI.SampleSupport;

internal sealed class UiHostInputRouter
{
    private readonly IWindowInputSource _map;
    private readonly Func<InputWindowId, InputDeviceId?, UiInput, bool>? _dispatch;
    private readonly Dictionary<UiSurface, Target> _targets = [];
    private readonly Dictionary<InputWindowId, Target> _keyboardTargets = [];

    private readonly Dictionary<(InputDeviceId Device, int Kind, ulong Contact), Pointer> _pointers = [];

    private readonly Dictionary<(InputDeviceId Device, Key Key), KeyOwner> _keys = [];

    private readonly Dictionary<(InputDeviceId Device, InputWindowId Origin), (Vector2 Position, InputCaptureStamp? Capture, ulong Sequence)> _positions = [];

    private readonly Dictionary<InputWindowId, HashSet<(InputDeviceId Device, Key Key)>> _modifiers = [];
    private readonly Dictionary<InputDeviceId, HashSet<MouseButton>> _mouseButtons = [];
    private long _nextPointer;
    private ulong _sequence;
    private InputDeviceId? _currentDevice;

    internal UiHostInputRouter(IOrderedInputSource source, IWindowInputSource windowMap, Func<InputWindowId, InputDeviceId?, UiInput, bool>? dispatch = null)
    {
        ArgumentNullException.ThrowIfNull(source);
        ArgumentNullException.ThrowIfNull(windowMap);
        if (source.StreamId == Guid.Empty || source.StreamId != windowMap.StreamId)
        {
            throw new ArgumentException("The ordered source and presentation map must share a stream.");
        }

        Source = source;
        _map = windowMap;
        _dispatch = dispatch;
    }

    internal IOrderedInputSource Source { get; }

    internal void Attach(IWindow window, UiSurface surface) => AttachCore(window, null, surface);

    internal void Attach(WindowNode node, UiSurface surface) => AttachCore(node.PresentationRoot.NativeWindow, node, surface);

    internal void Detach(UiSurface surface)
    {
        if (_targets.Remove(surface, out Target? target))
        {
            CancelTarget(target);
        }
    }

    internal void Reset(InputWindowId origin)
    {
        _positions.Keys.Where(key => key.Origin == origin).ToList().ForEach(key => _positions.Remove(key));
        _modifiers.Remove(origin);
        Target[] targets = _targets.Values.Where(target => target.Origin == origin).ToArray();
        var errors = new List<Exception>();
        foreach (Target target in targets)
        {
            try
            {
                CancelTarget(target);
            }
            catch (Exception error)
            {
                errors.Add(error);
            }
        }

        if (errors.Count != 0)
        {
            throw new AggregateException(errors);
        }
    }

    internal bool Dispatch(InputRecord input)
    {
        if (input.Sequence == _sequence)
        {
            return false;
        }

        if (input.Sequence < _sequence)
        {
            throw new InvalidOperationException("UI input records must retain their system order.");
        }

        _sequence = input.Sequence;
        _currentDevice = input.DeviceId;
        if (input.Data is DeviceDisconnectedData)
        {
            return Disconnect(input.DeviceId);
        }

        if (input.Capture is InputCaptureStamp cause && cause.StreamId != Source.StreamId)
        {
            throw new ArgumentException("The record belongs to another acquisition stream.", nameof(input));
        }

        if (input.Data is FocusData { IsFocused: false } or WindowInputClosedData)
        {
            if (input.StateWindowId is InputWindowId scope)
            {
                Reset(scope);
            }

            return false;
        }

        if (input.Data is KeyCanceledData keyCanceled)
        {
            (InputDeviceId DeviceId, Key Key) identity = (input.DeviceId, keyCanceled.Key);
            foreach (HashSet<(InputDeviceId Device, Key Key)> modifiers in _modifiers.Values)
            {
                modifiers.Remove(identity);
            }

            if (_keys.Remove(identity, out KeyOwner? owner) && owner.Target is Target target)
            {
                Deliver(target, new UiKeyCancelInput(keyCanceled.Key));
                return true;
            }

            return false;
        }

        InputWindowId? origin = input.WindowId;
        if (input.Data is MouseMoveData move && origin is InputWindowId positionOrigin)
        {
            _positions[(input.DeviceId, positionOrigin)] = (move.Position, input.Capture, input.Sequence);
            return PointerEvent(input, 0, 0, UiPointerPhase.Move, move.Position);
        }

        if (input.Data is MouseWheelData wheel && origin is InputWindowId wheelOrigin
            && _positions.TryGetValue((input.DeviceId, wheelOrigin), out (Vector2 Position, InputCaptureStamp? Capture, ulong Sequence) wheelPosition))
        {
            Target? target = Select(wheelOrigin, wheelPosition.Position);
            if (target is not null)
            {
                (Vector2 local, bool inside) = Local(target, wheelPosition.Position);
                Vector2 delta = new(
                    (float)Math.Clamp(-(double)wheel.Delta.X * 40, -float.MaxValue, float.MaxValue),
                    (float)Math.Clamp(-(double)wheel.Delta.Y * 40, -float.MaxValue, float.MaxValue));
                return inside && Deliver(target, new UiWheelInput(local, delta));
            }
        }

        if (input.Data is MouseButtonData mouse)
        {
            HashSet<MouseButton> buttons = _mouseButtons.GetValueOrDefault(input.DeviceId) ?? [];
            _mouseButtons[input.DeviceId] = buttons;
            if (mouse.IsDown)
            {
                buttons.Add(mouse.Button);
            }
            else
            {
                buttons.Remove(mouse.Button);
            }

            if (mouse.Button != MouseButton.Left)
            {
                bool consumed = _pointers.TryGetValue((input.DeviceId, 0, 0), out Pointer? series) && series.Consumed;
                if (buttons.Count == 0 && series is not null)
                {
                    series.Consumed = false;
                    series.Target = null;
                }

                return consumed;
            }

            if (mouse.IsDown && buttons.Count > 1 && (!_pointers.TryGetValue((input.DeviceId, 0, 0), out Pointer? previous) || !previous.Consumed))
            {
                // A mouse series already passed to the game cannot be acquired halfway through.
                return false;
            }

            bool positionKnown = origin is InputWindowId id && _positions.TryGetValue((input.DeviceId, id), out (Vector2 Position, InputCaptureStamp? Capture, ulong Sequence) position) && position.Capture == input.Capture && input.Capture is not null && input.Sequence - position.Sequence == 1;
            Vector2 point = positionKnown ? _positions[(input.DeviceId, origin!.Value)].Position : default;
            return PointerEvent(input, 0, 0, !positionKnown ? UiPointerPhase.Cancel : mouse.IsDown ? UiPointerPhase.Down : UiPointerPhase.Up, point, buttons.Count != 0);
        }

        if (input.Data is MouseButtonCanceledData canceled)
        {
            HashSet<MouseButton> buttons = _mouseButtons.GetValueOrDefault(input.DeviceId) ?? [];
            buttons.Remove(canceled.Button);
            if (canceled.Button == MouseButton.Left)
            {
                return PointerEvent(input, 0, 0, UiPointerPhase.Cancel, default, buttons.Count != 0);
            }

            bool consumed = _pointers.TryGetValue((input.DeviceId, 0, 0), out Pointer? series) && series.Consumed;
            if (buttons.Count == 0 && series is not null)
            {
                series.Consumed = false;
                series.Target = null;
            }

            return consumed;
        }

        if (input.Data is TouchData touch)
        {
            UiPointerPhase phase = touch.Phase switch
            {
                TouchPhase.Began => UiPointerPhase.Down,
                TouchPhase.Moved => UiPointerPhase.Move,
                TouchPhase.Ended => UiPointerPhase.Up,
                _ => UiPointerPhase.Cancel,
            };
            return PointerEvent(input, 1, touch.ContactId.Value, phase, touch.Position);
        }

        if (input.Data is PenData pen && (pen.IsInContact || pen.Phase is PenPhase.Up or PenPhase.Canceled or PenPhase.Left))
        {
            UiPointerPhase phase = pen.Phase switch
            {
                PenPhase.Down => UiPointerPhase.Down,
                PenPhase.Moved => UiPointerPhase.Move,
                PenPhase.Up => UiPointerPhase.Up,
                _ => UiPointerPhase.Cancel,
            };
            return PointerEvent(input, 2, pen.PointerId.Value, phase, pen.Position);
        }

        return input.Data is KeyData key && key.Key != Key.Unknown && KeyEvent(input, key);
    }

    private static (Vector2 Local, bool Inside) Local(Target target, Vector2 point)
    {
        if (target.Node is null)
        {
            return (point, point.X >= 0 && point.Y >= 0 && point.X < target.Window.State.ClientSize.X && point.Y < target.Window.State.ClientSize.Y);
        }

        (Vector2 origin, Lumyte.Graphics.Drawing2D.Rect2D clip) = UiHostDrawing.Geometry(target.Node);
        return (point - origin, point.X >= clip.X && point.Y >= clip.Y && point.X < clip.X + clip.Width && point.Y < clip.Y + clip.Height);
    }

    private bool Live(Target target) => UiHostDrawing.Drawable(target.Window.State) && _map.TryGetInputWindowId(target.Window.Id, out InputWindowId id) && id == target.Origin && (target.Node is null || (target.Node.IsEffectivelyVisible && target.Node.Lifetime == WindowLifetime.Open));

    private void AttachCore(IWindow window, WindowNode? node, UiSurface surface)
    {
        ArgumentNullException.ThrowIfNull(window);
        ArgumentNullException.ThrowIfNull(surface);
        if (!_map.TryGetInputWindowId(window.Id, out InputWindowId origin) || _targets.ContainsKey(surface) || _targets.Values.Any(target => ReferenceEquals(target.Window, window) && ReferenceEquals(target.Node, node)))
        {
            throw new ArgumentException("The window must be live and each presentation target/surface registered only once.");
        }

        if (_targets.Values.Any(target => target.Origin == origin && (target.Node is null || node is null || target.Node.PresentationRoot != node.PresentationRoot)))
        {
            throw new ArgumentException("An origin cannot belong to different presentation roots.");
        }

        _targets.Add(surface, new(window, node, surface, origin));
    }

    private bool Deliver(Target target, UiInput input) => _dispatch is null ? target.Surface.Dispatch(input) : _dispatch(target.Origin, _currentDevice, input);

    private bool PointerEvent(InputRecord input, int kind, ulong contact, UiPointerPhase phase, Vector2 position, bool keepMouseSeries = false)
    {
        (InputDeviceId Device, int Kind, ulong Contact) identity = (input.DeviceId, kind, contact);
        if (!_pointers.TryGetValue(identity, out Pointer? pointer))
        {
            pointer = new(checked(++_nextPointer));
            _pointers.Add(identity, pointer);
        }

        bool terminal = phase is UiPointerPhase.Up or UiPointerPhase.Cancel;
        if (pointer.Consumed)
        {
            Target? owner = pointer.Target;
            if (terminal && !keepMouseSeries)
            {
                pointer.Target = null;
                pointer.Consumed = false;
            }

            try
            {
                if (owner is not null)
                {
                    if (!Live(owner) || input.WindowId != owner.Origin)
                    {
                        pointer.Target = null;
                        Deliver(owner, new UiPointerInput(pointer.Id, UiPointerPhase.Cancel, default));
                    }
                    else
                    {
                        (Vector2 local, bool visible) = Local(owner, position);
                        UiPointerPhase delivered = phase == UiPointerPhase.Up && !visible ? UiPointerPhase.Cancel : phase;
                        Deliver(owner, new UiPointerInput(pointer.Id, delivered, visible ? local : new(-1, -1)) { Device = kind == 1 ? UiPointerDevice.Touch : kind == 2 ? UiPointerDevice.Pen : UiPointerDevice.Mouse });
                    }
                }
            }
            catch
            {
                pointer.Target = null;
                throw;
            }
            finally
            {
                if (terminal && kind != 0)
                {
                    _pointers.Remove(identity);
                }
            }

            return true;
        }

        if (phase is not (UiPointerPhase.Down or UiPointerPhase.Move) || input.WindowId is not InputWindowId origin)
        {
            if (terminal && kind != 0)
            {
                _pointers.Remove(identity);
            }

            return false;
        }

        Target? selected = Select(origin, position);
        if (selected is null)
        {
            return false;
        }

        (Vector2 point, bool inside) = Local(selected, position);
        if (!inside)
        {
            return false;
        }

        if (phase == UiPointerPhase.Down)
        {
            SetKeyboardTarget(selected);
        }

        bool consumed;
        try
        {
            consumed = Deliver(selected, new UiPointerInput(pointer.Id, phase, point) { Device = kind == 1 ? UiPointerDevice.Touch : kind == 2 ? UiPointerDevice.Pen : UiPointerDevice.Mouse });
        }
        catch
        {
            pointer.Consumed = phase == UiPointerPhase.Down;
            throw;
        }

        if (consumed && phase == UiPointerPhase.Down)
        {
            pointer.Consumed = true;
            pointer.Target = ReferenceEquals(_targets.GetValueOrDefault(selected.Surface), selected) && Live(selected) ? selected : null;
        }

        return consumed;
    }

    private bool KeyEvent(InputRecord input, KeyData key)
    {
        (InputDeviceId DeviceId, Key Key) identity = (input.DeviceId, key.Key);
        InputWindowId? stateOrigin = input.StateWindowId;
        if (stateOrigin is InputWindowId scope)
        {
            HashSet<(InputDeviceId Device, Key Key)> modifiers = _modifiers.GetValueOrDefault(scope) ?? [];
            _modifiers[scope] = modifiers;
            if (key.IsDown)
            {
                modifiers.Add(identity);
            }
            else
            {
                modifiers.Remove(identity);
            }
        }

        if (_keys.TryGetValue(identity, out KeyOwner? owned))
        {
            if (!key.IsDown)
            {
                _keys.Remove(identity);
            }

            bool knownOrigin = input.WindowId is InputWindowId acquired && _targets.Values.Any(target => target.Origin == acquired && _map.TryGetInputWindowId(target.Window.Id, out InputWindowId live) && live == acquired);
            if (knownOrigin && owned.Target is Target target && Live(target))
            {
                Deliver(target, new UiKeyInput(key.Key, key.IsDown, key.IsRepeat, Modifiers(owned.Origin)));
            }
            else if (owned.Target is Target lost)
            {
                owned.Target = null;
                Deliver(lost, new UiKeyCancelInput(key.Key));
            }

            return true;
        }

        if (!key.IsDown || key.IsRepeat || input.WindowId is not InputWindowId origin)
        {
            return false;
        }

        Target? selected = _keyboardTargets.GetValueOrDefault(origin) ?? _targets.Values.FirstOrDefault(target => target.Origin == origin && (target.Node is null || target.Node == target.Node.PresentationRoot));
        if (selected is null || !Live(selected))
        {
            return false;
        }

        try
        {
            if (!Deliver(selected, new UiKeyInput(key.Key, true, false, Modifiers(origin))))
            {
                return false;
            }

            _keys.Add(identity, new(origin, ReferenceEquals(_targets.GetValueOrDefault(selected.Surface), selected) ? selected : null));
            return true;
        }
        catch
        {
            _keys.TryAdd(identity, new(origin, null));
            throw;
        }
    }

    private UiModifiers Modifiers(InputWindowId origin)
    {
        UiModifiers result = UiModifiers.None;
        if (_modifiers.TryGetValue(origin, out HashSet<(InputDeviceId Device, Key Key)>? keys))
        {
            foreach ((InputDeviceId Device, Key Key) identity in keys)
            {
                result |= identity.Key switch
                {
                    Key.LeftShift or Key.RightShift => UiModifiers.Shift,
                    Key.LeftControl or Key.RightControl => UiModifiers.Control,
                    Key.LeftAlt or Key.RightAlt => UiModifiers.Alt,
                    Key.LeftMeta or Key.RightMeta => UiModifiers.Meta,
                    _ => UiModifiers.None,
                };
            }
        }

        return result;
    }

    private Target? Select(InputWindowId origin, Vector2 point)
    {
        Target? root = _targets.Values.FirstOrDefault(target => target.Origin == origin && UiHostDrawing.Drawable(target.Window.State));
        if (root is null)
        {
            return null;
        }

        if (root.Node is null)
        {
            return root;
        }

        WindowNode? selected = root.Node.PresentationRoot.HitTest(point);
        return _targets.Values.FirstOrDefault(target => target.Node == selected && Live(target));
    }

    private void SetKeyboardTarget(Target target)
    {
        Target? previous = _keyboardTargets.GetValueOrDefault(target.Origin);
        if (previous == target)
        {
            return;
        }

        _keyboardTargets[target.Origin] = target;
        if (previous is not null)
        {
            CancelTarget(previous, removeKeyboard: false);
        }
    }

    private void CancelTarget(Target target, bool removeKeyboard = true)
    {
        foreach (Pointer pointer in _pointers.Values)
        {
            if (pointer.Target == target)
            {
                pointer.Target = null;
            }
        }

        foreach (KeyOwner owner in _keys.Values)
        {
            if (owner.Target == target)
            {
                owner.Target = null;
            }
        }

        if (removeKeyboard && _keyboardTargets.GetValueOrDefault(target.Origin) == target)
        {
            _keyboardTargets.Remove(target.Origin);
        }

        Deliver(target, new UiFocusLostInput());
    }

    private bool Disconnect(InputDeviceId device)
    {
        Pointer[] pointers = _pointers.Where(pair => pair.Key.Device == device).Select(pair => pair.Value).ToArray();
        KeyValuePair<(InputDeviceId Device, Key Key), KeyOwner>[] keys = _keys.Where(pair => pair.Key.Device == device).ToArray();
        foreach ((InputDeviceId Device, int Kind, ulong Contact) identity in _pointers.Keys.Where(identity => identity.Device == device).ToArray())
        {
            _pointers.Remove(identity);
        }

        foreach (KeyValuePair<(InputDeviceId Device, Key Key), KeyOwner> pair in keys)
        {
            _keys.Remove(pair.Key);
        }

        foreach (HashSet<(InputDeviceId Device, Key Key)> scope in _modifiers.Values)
        {
            scope.RemoveWhere(identity => identity.Device == device);
        }

        var errors = new List<Exception>();
        foreach (Pointer pointer in pointers)
        {
            try
            {
                if (pointer.Target is { } target)
                {
                    Deliver(target, new UiPointerInput(pointer.Id, UiPointerPhase.Cancel, default));
                }
            }
            catch (Exception error)
            {
                errors.Add(error);
            }
        }

        foreach (KeyValuePair<(InputDeviceId Device, Key Key), KeyOwner> pair in keys)
        {
            try
            {
                if (pair.Value.Target is { } target)
                {
                    Deliver(target, new UiKeyCancelInput(pair.Key.Key));
                }
            }
            catch (Exception error)
            {
                errors.Add(error);
            }
        }

        if (errors.Count != 0)
        {
            throw new AggregateException(errors);
        }

        return pointers.Any(pointer => pointer.Consumed) || keys.Length != 0;
    }

    private sealed record Target(IWindow Window, WindowNode? Node, UiSurface Surface, InputWindowId Origin);

    private sealed class Pointer(long id)
    {
        internal long Id { get; } = id;

        internal bool Consumed { get; set; }

        internal Target? Target { get; set; }
    }

    private sealed class KeyOwner(InputWindowId origin, Target? target)
    {
        internal InputWindowId Origin { get; } = origin;

        internal Target? Target { get; set; } = target;
    }
}
```

## UiHostPresenter

<!-- lumyte:declarations -->
```csharp
using Lumyte.Graphics.Abstractions;
using Lumyte.Graphics.Drawing2D;
using Lumyte.Graphics.Drawing2D.RenderGraph;
using Lumyte.Graphics.Pipelines;
using Lumyte.Resources;
using Lumyte.Resources.Graphics.Drawing2D;
using Graph = Lumyte.Graphics.Pipelines.GraphicsPipelineBuilder;

namespace Lumyte.UI.SampleSupport;

internal sealed class UiHostPresenter : IDisposable
{
    private readonly IGraphicDevice _device;
    private readonly Renderer2D _renderer;
    private readonly IGraphicsShader _vertex;
    private readonly IGraphicsShader _fragment;
    private readonly IGraphicsPipeline _pipeline;
    private readonly IGraphicsSampler _sampler;

    internal UiHostPresenter(IGraphicDevice device)
    {
        _device = device;
        _renderer = new(device, DrawingCommandRenderers2D.CreateDefault());
        _vertex = device.CreateShader(ShaderArtifact.LoadEmbedded(typeof(UiHostPresenter).Assembly, "Lumyte.UI.Sample.present-vertex.lshader"));
        _fragment = device.CreateShader(ShaderArtifact.LoadEmbedded(typeof(UiHostPresenter).Assembly, "Lumyte.UI.Sample.present-fragment.lshader"));
        _pipeline = device.CreateGraphicsPipeline(new() { VertexShader = _vertex, FragmentShader = _fragment });
        _sampler = device.CreateSampler(new());
    }

    public void Dispose()
    {
        _sampler.Dispose();
        _pipeline.Dispose();
        _fragment.Dispose();
        _vertex.Dispose();
        _renderer.Dispose();
    }

    internal static SwapchainDesc Configuration(IGraphicsSurface surface, int width, int height)
    {
        SurfaceCapabilities caps = surface.GetCapabilities();
        TextureFormat format = caps.Formats.Contains(TextureFormat.Bgra8Unorm) ? TextureFormat.Bgra8Unorm : TextureFormat.Rgba8Unorm;
        if (!caps.Formats.Contains(format))
        {
            throw new NotSupportedException("The sample presenter requires an unorm swapchain.");
        }

        return new() { Width = checked((uint)width), Height = checked((uint)height), Format = format };
    }

    internal Task DrawAsync(IGraphicsSwapchain swapchain, DrawList2D list) => DrawAsync(swapchain, list, null, null);

    internal Task DrawGraphAsync(IGraphicsSwapchain swapchain, RenderGraphDrawList2D list, ResourceReference<Renderer2DResource>? reference = null) => DrawAsync(swapchain, null, list, reference);

    private async Task DrawAsync(IGraphicsSwapchain swapchain, DrawList2D? list, RenderGraphDrawList2D? layered, ResourceReference<Renderer2DResource>? reference)
    {
        using IGraphicsSemaphore acquired = _device.CreateSemaphore();
        using IGraphicsSemaphore rendered = _device.CreateSemaphore();
        SurfaceAcquireResult result = await swapchain.AcquireNextFrameAsync(acquired);
        if (result.Frame is not IGraphicsSurfaceFrame frame)
        {
            if (result.Status is SurfaceStatus.Timeout or SurfaceStatus.Outdated)
            {
                return;
            }

            throw new InvalidOperationException($"Cannot acquire a UI frame: {result.Status}.");
        }

        bool released = false;
        try
        {
            var description = new TextureDesc { Width = frame.Texture.Width, Height = frame.Texture.Height, Format = TextureFormat.Rgba16Float, Usage = TextureUsage.RenderAttachment | TextureUsage.Sampled };
            using IGraphicsTexture target = _device.CreateTexture(description);
            using IGraphicsTextureView targetView = target.CreateView();
            await using var session = new GraphicsPipelineSession(_device, new GraphicsSessionLayoutBuilder().Build(), new());
            using Graph graph = session.CreateBuilder();
            GraphicsPipelineTexture imported = Lumyte.Graphics.RenderGraph.RenderGraphInputImports.Texture(graph, target, TextureState.Undefined, default);
            using UiGraphFrame? ui = layered is null ? null : await UiGraphFrame.AppendAsync(session, graph, layered, new() { Texture = imported, Description = description, PixelScale = 1, LoadOp = AttachmentLoadOp.Clear, ClearColor = new(0.04f, 0.04f, 0.06f, 1) }, new(graph), DrawingCommandRenderers2D.CreateDefault(), reference, frameTarget: new(target, TextureState.Undefined, default));
            Lumyte.Graphics.RenderGraph.RenderGraphInputImports.ExportTexture(graph, imported, TextureState.Sampled, new(PipelineStage.FragmentShader, ResourceAccess.ShaderRead));
            using PreparedDraw2D? prepared = list is null ? null : await _renderer.PrepareAsync(list, new() { View = targetView, PixelScale = 1, LoadOp = AttachmentLoadOp.Clear, ClearColor = new(0.04f, 0.04f, 0.06f, 1) });
            using CompiledGraphicsPipeline? plan = layered is null ? null : graph.Compile();
            using IArgumentTable table = _device.CreateArgumentTable(new() { TextureCapacity = 1, SamplerCapacity = 1 });
            var arguments = new UiPresentArguments(table.WriteTexture(0, targetView), table.WriteSampler(0, _sampler), new(target.Width, target.Height));
            using IGraphicsTextureView display = frame.Texture.CreateView();
            using IGraphicsCommandBuffer commands = _device.CreateCommandBuffer(new());
            var color = new BarrierScope(PipelineStage.ColorOutput, ResourceAccess.ColorWrite);
            var sample = new BarrierScope(PipelineStage.FragmentShader, ResourceAccess.ShaderRead);
            try
            {
                if (plan is not null)
                {
                    await plan.ExecuteAsync();
                }
                else
                {
                    commands.Barrier(new TextureBarrierDesc { Texture = target, Range = new(0, 1, 0, 1), BeforeState = TextureState.Undefined, AfterState = TextureState.ColorAttachment, Before = default, After = color });
                    prepared!.Record(commands);
                    commands.Barrier(new TextureBarrierDesc { Texture = target, Range = new(0, 1, 0, 1), BeforeState = TextureState.ColorAttachment, AfterState = TextureState.Sampled, Before = color, After = sample });
                }

                commands.Barrier(new TextureBarrierDesc { Texture = frame.Texture, Range = new(0, 1, 0, 1), BeforeState = TextureState.Undefined, AfterState = TextureState.ColorAttachment, Before = default, After = color });
                IRenderEncoder render = commands.BeginRenderPass(new() { ColorAttachments = [new() { View = display, LoadOp = AttachmentLoadOp.Clear, StoreOp = AttachmentStoreOp.Store }] });
                try
                {
                    render.SetPipeline(_pipeline);
                    render.SetArgumentTable(table);
                    render.SetRenderState(new() { ColorTargets = [new()], Rasterization = new() { Cull = CullMode.None } });
                    render.SetViewport(new(0, 0, target.Width, target.Height, 0, 1));
                    render.SetScissor(new(0, 0, target.Width, target.Height));
                    render.SetBlendConstant(default);
                    render.SetStencilReference(0);
                    render.SetArguments(in arguments);
                    render.Draw(3);
                }
                finally
                {
                    render.End();
                }

                commands.Barrier(new TextureBarrierDesc { Texture = frame.Texture, Range = new(0, 1, 0, 1), BeforeState = TextureState.ColorAttachment, AfterState = TextureState.Present, Before = color, After = default });
                commands.Finish();
                using IGraphicsSubmission submission = _device.Queue.Submit(new QueueSubmitDesc { CommandBuffers = [commands], WaitSemaphores = [new() { Semaphore = acquired, Stages = PipelineStage.AllCommands }], SignalSemaphores = [rendered] });
                try
                {
                    SurfaceStatus status = frame.Present([rendered]);
                    if (status is not (SurfaceStatus.Success or SurfaceStatus.Suboptimal))
                    {
                        throw new InvalidOperationException($"UI presentation failed: {status}.");
                    }
                }
                finally
                {
                    await submission.WaitAsync();
                }
            }
            finally
            {
                // Keep the acquired image and every referenced resource alive through release.
                await frame.WaitForReleaseAsync();
                commands.Dispose();
                display.Dispose();
                frame.Dispose();
                released = true;
            }
        }
        finally
        {
            if (!released)
            {
                await frame.WaitForReleaseAsync();
                frame.Dispose();
            }
        }
    }
}
```

## UiHostedDrawingSource

<!-- lumyte:declarations -->
```csharp
using System.Numerics;
using Lumyte.Graphics.Drawing2D;
using Lumyte.UI.Windowing;

namespace Lumyte.UI.SampleSupport;

/// <summary>Sample-only compositor. The host serializes frames and calls CompleteFrame only after GPU completion/retirement.</summary>
internal sealed class UiHostedDrawingSource(Func<UiWindowSourceSnapshot> capture) : IUiWindowSource
{
    private readonly List<Presentation> _presentations = [];

    private readonly Dictionary<Presentation, UiWindowPresentationView> _recorded = [];

    private TaskCompletionSource? _frame;

    public Guid SourceId { get; } = Guid.NewGuid();

    public UiWindowSourceSnapshot CaptureState() => capture();

    public ValueTask<IUiWindowPresentation> PreparePresentationAsync(UiWindowPresentationView view, UiSurface surface, CancellationToken token)
    {
        token.ThrowIfCancellationRequested();
        var presentation = new Presentation(this, surface, view);
        _presentations.Add(presentation);
        return ValueTask.FromResult<IUiWindowPresentation>(presentation);
    }

    public bool TryTransformPoint(IUiWindowSource destination, Vector2 position, out Vector2 transformed)
    {
        transformed = position;
        return ReferenceEquals(destination, this);
    }

    internal void Record(DrawingCanvas2D canvas)
    {
        if (_frame is not null)
        {
            throw new InvalidOperationException("Finish the previous frame before recording another.");
        }

        _frame = new();
        _recorded.Clear();
        foreach (Presentation presentation in _presentations.Where(p => !p.Closing).OrderBy(p => p.View.Role == UiWindowRole.ImeCandidates ? 2 : p.View.Role is UiWindowRole.Popup or UiWindowRole.ContextMenu ? 1 : 0).ThenBy(p => p.View.StackingOrder == 0 ? p.View.Window.Value : p.View.StackingOrder).ToArray())
        {
            UiWindowPresentationView view = presentation.View;
            _recorded.Add(presentation, view);
            if (!view.IsVisible)
            {
                continue;
            }

            canvas.Save();
            try
            {
                canvas.Scale(view.Scale);
                canvas.ClipRect(view.ClipInPresentation);
                canvas.Translate(new(view.BoundsInPresentation.X, view.BoundsInPresentation.Y));
                presentation.Surface.Record(canvas);
            }
            finally
            {
                canvas.Restore();
            }
        }
    }

    internal void CompleteFrame(bool presented = true)
    {
        if (_frame is not { } frame)
        {
            return;
        }

        if (presented)
        {
            foreach ((Presentation token, UiWindowPresentationView view) in _recorded)
            {
                token.Presented = view;
                token.PresentedGeometryRevision = view.GeometryRevision;
            }
        }

        _frame = null;
        _recorded.Clear();
        frame.TrySetResult();
    }

    internal UiWindowPresentationView Presented(UiWindowId window) => _presentations.Single(p => p.View.Window == window).Presented ?? throw new InvalidOperationException("No frame has been presented.");

    private sealed class Presentation(UiHostedDrawingSource source, UiSurface surface, UiWindowPresentationView view) : IUiWindowPresentation
    {
        private Task? _retirement;

        public ulong PresentedGeometryRevision { get; set; }

        internal UiSurface Surface { get; } = surface;

        internal UiWindowPresentationView View { get; private set; } = view;

        internal UiWindowPresentationView? Presented { get; set; }

        internal bool Closing { get; private set; }

        public void Update(UiWindowPresentationView next) => View = next;

        public ValueTask DisposeAsync()
        {
            Closing = true;
            _retirement ??= RetireAsync();
            return new(_retirement);
        }

        private async Task RetireAsync()
        {
            if (source._frame is { } frame)
            {
                await frame.Task;
            }

            source._presentations.Remove(this);
        }
    }
}
```

## UiPopupExercise

<!-- lumyte:declarations -->
```csharp
using Lumyte.Graphics.Abstractions;
using Lumyte.Graphics.Drawing2D;
using Lumyte.Input.Abstractions;
using Lumyte.Mathematics.Colors;
using Lumyte.UI.Windowing;
using static Lumyte.UI.Compose;

namespace Lumyte.UI.SampleSupport;

internal sealed class UiPopupExercise : IAsyncDisposable
{
    private readonly UiSurface _surface;

    private readonly UiElement _anchor;

    private readonly Task<UiWindowBinding> _bindingTask;

    private UiWindowBinding? _binding;

    private UiPopupOwner? _owner;

    private bool _closed;

    internal UiPopupExercise(UiSurface surface, UiElement anchor, Func<UiWindowSourceSnapshot> capture, string nativeUnavailableCode = "native-unavailable")
    {
        _surface = surface;
        _anchor = anchor;
        Source = new(capture);
        Windows = new(nativeUnavailableCode: nativeUnavailableCode);
        Registration = Windows.Register(Source);
        Popups = new(Windows);
        _bindingTask = Windows.BindPresentationAsync(Registration.Window, surface).AsTask();
    }

    internal UiHostedDrawingSource Source { get; }

    internal HostedUiWindowManager Windows { get; }

    internal UiWindowRegistration Registration { get; }

    internal UiPopupManager Popups { get; }

    internal UiPopupHandle? Current { get; private set; }

    internal int Clicks { get; private set; }

    internal bool Ready => _owner is not null;

    public async ValueTask DisposeAsync()
    {
        Popups.BeginStop();
        while (!Popups.IsStopped)
        {
            Advance();
            await Task.Yield();
        }

        Popups.Dispose();
        _closed = true;
        if (_binding is not null)
        {
            Task retiring = _binding.DisposeAsync().AsTask();
            while (!retiring.IsCompleted)
            {
                Windows.Advance();
                await Task.Yield();
            }

            await retiring;
        }

        Registration.Dispose();
        while (!Registration.IsReleased)
        {
            Windows.Advance();
            await Task.Yield();
        }

        Windows.BeginStop();
        Windows.Advance();
        Windows.Dispose();
    }

    internal void Advance()
    {
        Windows.Advance();
        if (_owner is null && _bindingTask.IsCompletedSuccessfully)
        {
            _binding = _bindingTask.Result;
            _owner = Popups.RegisterOwner(Registration.Window, _surface);
        }

        Popups.Advance();
    }

    internal void Open(bool contextMenu = false)
    {
        if (_closed || _owner is null)
        {
            return;
        }

        UiPopupHandle? handle = null;
        void Save()
        {
            Clicks++;
            Console.WriteLine($"Popup clicks: {Clicks}");
        }

        Definitions.Widget BuildChild() => Button(width: 90, height: 30, testId: "child-save", onClick: Save)[Rectangle(width: 90, height: 30, fill: new SRgba<float>(1, 0, 0, 1))];

        void OpenChild()
        {
            if (handle is not null && Popups.TryGetSurface(handle.Id, out UiSurface? surface))
            {
                Popups.RequestOpen(handle, new(surface!.FocusedElement!, new(100, 40), BuildChild, side: UiWindowPlacementSide.Right));
            }
        }

        Definitions.Widget BuildMenu() => Stack(orientation: UiOrientation.Vertical)[
            Button(width: 160, height: 32, testId: "popup-save", automationName: "Popup save", onClick: Save)[Rectangle(width: 160, height: 32, fill: new SRgba<float>(0, 1, 0, 1))],
            Button(width: 160, height: 32, testId: "submenu", onClick: OpenChild)[Rectangle(width: 160, height: 32, fill: new SRgba<float>(0.8f, 0.4f, 0, 1))]];

        handle = Popups.RequestOpen(_owner, new(_anchor, new(180, 100), BuildMenu, policy: UiWindowPolicy.PreferNative, role: contextMenu ? UiWindowRole.ContextMenu : UiWindowRole.Popup));
        Current = handle;
    }

    internal bool Dispatch(InputWindowId origin, InputDeviceId? device, UiInput input) => Popups.Dispatch(new(origin, input, device));

    internal async ValueTask<byte[]> CapturePngAsync(IGraphicDevice device, UiWindowId window, CancellationToken token)
    {
        token.ThrowIfCancellationRequested();
        UiWindowSourceSnapshot state = Source.CaptureState();
        var description = new TextureDesc
        {
            Width = (uint)Math.Ceiling(state.ClientSize.X * state.Scale.X),
            Height = (uint)Math.Ceiling(state.ClientSize.Y * state.Scale.Y),
            Format = TextureFormat.Rgba8Srgb,
            Usage = TextureUsage.RenderAttachment | TextureUsage.CopySource,
        };
        using IGraphicsTexture target = device.CreateTexture(description);
        var canvas = new Canvas2D();
        canvas.Begin();
        byte[] pixels;
        try
        {
            Source.Record(canvas);
            pixels = await UiGraphExercise.DrawAsync(device, target, description, false, canvas.End(), null, null, false, new(0.04f, 0.04f, 0.06f, 1));
            Source.CompleteFrame();
        }
        catch
        {
            Source.CompleteFrame(false);
            throw;
        }

        token.ThrowIfCancellationRequested();
        UiWindowPresentationView view = Source.Presented(window);
        int left = (int)Math.Floor(view.BoundsInPresentation.X * view.Scale.X), top = (int)Math.Floor(view.BoundsInPresentation.Y * view.Scale.Y);
        int width = Math.Min((int)description.Width - left, (int)Math.Ceiling(view.BoundsInPresentation.Width * view.Scale.X));
        int height = Math.Min((int)description.Height - top, (int)Math.Ceiling(view.BoundsInPresentation.Height * view.Scale.Y));
        byte[] crop = new byte[checked(width * height * 4)];
        for (int row = 0; row < height; row++)
        {
            pixels.AsSpan(checked((((top + row) * (int)description.Width) + left) * 4), width * 4).CopyTo(crop.AsSpan(row * width * 4));
        }

        return UiSampleScreenshot.Encode((uint)width, (uint)height, crop);
    }

    internal void OutsidePress()
    {
        if (_owner is not null)
        {
            Popups.NotifyOutsidePress(_owner);
        }
    }
}
```

## UiPresentArguments

<!-- lumyte:declarations -->
```csharp
using System.Numerics;
using Lumyte.Graphics.Abstractions;

namespace Lumyte.UI.SampleSupport;

internal partial record struct UiPresentArguments : IShaderArguments
{
    private TransferData _data;

    /// <summary>Initializes a new instance of the <see cref="UiPresentArguments"/> structure.</summary>
    public UiPresentArguments(IGpuRef<IGraphicsTextureView> image, IGpuRef<IGraphicsSampler> sampler, Vector2 size)
    {
        _data = new()
        {
            Size = size,
        };

        Image = image;
        Sampler = sampler;
    }

    /// <summary>Gets or sets the shader Image value.</summary>
    public IGpuRef<IGraphicsTextureView> Image { get; set; }

    /// <summary>Gets or sets the shader Sampler value.</summary>
    public IGpuRef<IGraphicsSampler> Sampler { get; set; }

    /// <summary>Gets or sets the shader Size value.</summary>
    public partial Vector2 Size { get; set; }

    // This declaration is the wire ABI. Keep shader declarations in exactly this order.
    [System.Runtime.InteropServices.StructLayout(System.Runtime.InteropServices.LayoutKind.Sequential, Pack = 4)]
    private struct TransferData
    {
        public ShaderReferenceSlot Image;
        public ShaderReferenceSlot Sampler;
        public Vector2 Size;
    }
}
```

## UiQueuedAutomationHost

<!-- lumyte:declarations -->
```csharp
using System.Collections.Concurrent;
using Lumyte.UI.Automation;

namespace Lumyte.UI.SampleSupport;

// Dedicated diagnostic sample: external UI input is not forwarded while automation is enabled.
internal sealed class UiQueuedAutomationHost : IUiAutomationHost, IAsyncDisposable
{
    private readonly UiSurface _surface;
    private readonly UiSampleAutomationHost _input;
    private readonly int _owner = Environment.CurrentManagedThreadId;
    private readonly ConcurrentQueue<Action> _queue = new();
    private readonly List<TaskCompletionSource> _frames = [];
    private int _pending;
    private bool _closed;

    internal UiQueuedAutomationHost(UiSurface surface, TimeProvider? clock = null)
    {
        _surface = surface;
        TimeProvider = clock ?? TimeProvider.System;
        _input = new(surface, static _ => ValueTask.CompletedTask, TimeProvider);
    }

    public TimeProvider TimeProvider { get; }

    public ValueTask<T> RunOnUiThreadAsync<T>(Func<UiSurface, T> action, CancellationToken cancellationToken = default)
    {
        cancellationToken.ThrowIfCancellationRequested();
        ObjectDisposedException.ThrowIf(_closed, this);
        if (Environment.CurrentManagedThreadId == _owner)
        {
            return ValueTask.FromResult(action(_surface));
        }

        if (Interlocked.Increment(ref _pending) > 256)
        {
            Interlocked.Decrement(ref _pending);
            throw new InvalidOperationException("The bounded UI queue is full.");
        }

        var completion = new TaskCompletionSource<T>(TaskCreationOptions.RunContinuationsAsynchronously);
        _queue.Enqueue(() =>
        {
            Interlocked.Decrement(ref _pending);
            try
            {
                cancellationToken.ThrowIfCancellationRequested();
                ObjectDisposedException.ThrowIf(_closed, this);
                completion.SetResult(action(_surface));
            }
            catch (Exception failure)
            {
                completion.SetException(failure);
            }
        });
        return new(completion.Task);
    }

    public async ValueTask NextFrameAsync(CancellationToken cancellationToken = default)
    {
        Task frame = await RunOnUiThreadAsync(
            _ =>
            {
                var completion = new TaskCompletionSource(TaskCreationOptions.RunContinuationsAsynchronously);
                _frames.Add(completion);
                return completion.Task;
            },
            cancellationToken);
        await frame.WaitAsync(cancellationToken);
    }

    public async ValueTask<IUiAutomationInputLease> AcquireInputAsync(CancellationToken cancellationToken = default)
    {
        ValueTask<IUiAutomationInputLease> acquisition = await RunOnUiThreadAsync(_ => _input.AcquireInputAsync(cancellationToken), cancellationToken);
        return new Lease(this, await acquisition);
    }

    public ValueTask DisposeAsync()
    {
        if (Environment.CurrentManagedThreadId != _owner)
        {
            throw new InvalidOperationException("Dispose the sample host on its owner after diagnostics IsStopped.");
        }

        _closed = true;
        while (_queue.TryDequeue(out Action? work))
        {
            work();
        }

        foreach (TaskCompletionSource frame in _frames)
        {
            frame.TrySetCanceled();
        }

        _frames.Clear();
        return _input.DisposeAsync();
    }

    internal void AdvanceFrame()
    {
        if (Environment.CurrentManagedThreadId != _owner)
        {
            throw new InvalidOperationException("Advance the sample UI on its owner.");
        }

        TaskCompletionSource[] previous = _frames.ToArray();
        _frames.Clear();
        for (int budget = 0; budget < 64 && _queue.TryDequeue(out Action? work); budget++)
        {
            work();
        }

        _surface.UpdateLayout();
        foreach (TaskCompletionSource frame in previous)
        {
            frame.TrySetResult();
        }
    }

    private sealed class Lease(UiQueuedAutomationHost host, IUiAutomationInputLease inner) : IUiAutomationInputLease
    {
        public long PointerId => inner.PointerId;

        public bool Dispatch(UiSurface surface, UiInput input)
        {
            if (Environment.CurrentManagedThreadId != host._owner)
            {
                throw new InvalidOperationException("Dispatch synthetic input on the UI owner.");
            }

            return inner.Dispatch(surface, input);
        }

        public async ValueTask DisposeAsync()
        {
            ValueTask cleanup = await host.RunOnUiThreadAsync(_ => inner.DisposeAsync());
            await cleanup;
        }
    }
}
```

## UiSampleAutomationHost

<!-- lumyte:declarations -->
```csharp
using Lumyte.Input.Abstractions;
using Lumyte.UI.Automation;

namespace Lumyte.UI.SampleSupport;

/// <summary>The dedicated automation sample forwards no external input. Call from its single UI execution loop.</summary>
internal sealed class UiSampleAutomationHost(UiSurface surface, Func<CancellationToken, ValueTask> nextFrame, TimeProvider? clock = null, SemaphoreSlim? inputDomain = null) : IUiAutomationHost, IAsyncDisposable
{
    private static long _identity;
    private readonly UiSurface _surface = surface;

    private readonly SemaphoreSlim _input = inputDomain ?? new(1, 1);
    private Lease? _lease;
    private bool _closed;

    public TimeProvider TimeProvider { get; } = clock ?? TimeProvider.System;

    internal List<UiInput> Sent { get; } = [];

    public ValueTask<T> RunOnUiThreadAsync<T>(Func<UiSurface, T> action, CancellationToken cancellationToken = default)
    {
        cancellationToken.ThrowIfCancellationRequested();
        ObjectDisposedException.ThrowIf(_closed, this);
        return ValueTask.FromResult(action(_surface));
    }

    public ValueTask NextFrameAsync(CancellationToken cancellationToken = default)
    {
        cancellationToken.ThrowIfCancellationRequested();
        ObjectDisposedException.ThrowIf(_closed, this);
        return nextFrame(cancellationToken);
    }

    public async ValueTask<IUiAutomationInputLease> AcquireInputAsync(CancellationToken cancellationToken = default)
    {
        ObjectDisposedException.ThrowIf(_closed, this);
        await _input.WaitAsync(cancellationToken);
        if (_closed)
        {
            _input.Release();
            throw new ObjectDisposedException(nameof(UiSampleAutomationHost));
        }

        _lease = new(this, Interlocked.Increment(ref _identity));
        return _lease;
    }

    public async ValueTask DisposeAsync()
    {
        _closed = true;
        if (_lease is not null)
        {
            await _lease.DisposeAsync();
        }
    }

    private sealed class Lease(UiSampleAutomationHost host, long pointerId) : IUiAutomationInputLease
    {
        private readonly List<Key> _keys = [];
        private bool _pointerDown;
        private bool _disposed;

        public long PointerId { get; } = pointerId;

        public bool Dispatch(UiSurface target, UiInput input)
        {
            ObjectDisposedException.ThrowIf(_disposed || host._closed, this);
            if (!ReferenceEquals(target, host._surface))
            {
                throw new ArgumentException("The lease belongs to another surface.", nameof(target));
            }

            if (input is UiPointerInput pointer)
            {
                if (pointer.PointerId != PointerId)
                {
                    throw new ArgumentException("The pointer is not reserved by this lease.", nameof(input));
                }

                if (pointer.Phase == UiPointerPhase.Down)
                {
                    _pointerDown = true;
                }
            }
            else if (input is UiKeyInput { IsDown: true } key && !_keys.Contains(key.Key))
            {
                _keys.Add(key.Key);
            }
            else if (input is not (UiKeyInput or UiCheckInput or UiExpandInput or UiSetNumericInput or UiBringItemInput or UiWheelInput))
            {
                throw new ArgumentException("Only pointer, key, wheel and checked-state input belong to an input lease.", nameof(input));
            }

            host.Sent.Add(input);
            bool consumed = host._surface.Dispatch(input);
            if (input is UiPointerInput { Phase: UiPointerPhase.Up or UiPointerPhase.Cancel })
            {
                _pointerDown = false;
            }
            else if (input is UiKeyInput { IsDown: false } released)
            {
                _keys.Remove(released.Key);
            }

            return consumed;
        }

        public ValueTask DisposeAsync()
        {
            if (_disposed)
            {
                return ValueTask.CompletedTask;
            }

            _disposed = true;
            List<Exception>? failures = null;
            try
            {
                if (_pointerDown)
                {
                    Cleanup(new UiPointerInput(PointerId, UiPointerPhase.Cancel, default));
                }

                for (int i = _keys.Count - 1; i >= 0; i--)
                {
                    Cleanup(new UiKeyCancelInput(_keys[i]));
                    Cleanup(new UiKeyInput(_keys[i], false));
                }
            }
            finally
            {
                _keys.Clear();
                _pointerDown = false;
                host._lease = null;
                host._input.Release();
            }

            return failures is null ? ValueTask.CompletedTask : ValueTask.FromException(new AggregateException("Input cleanup failed.", failures));

            void Cleanup(UiInput input)
            {
                try
                {
                    host.Sent.Add(input);
                    host._surface.Dispatch(input);
                }
                catch (ObjectDisposedException)
                {
                    // Surface shutdown already cancelled its ownership. Return the host reservation.
                }
                catch (Exception error)
                {
                    (failures ??= []).Add(error);
                }
            }
        }
    }
}
```

## UiSampleResources

<!-- lumyte:declarations -->
```csharp
using Lumyte.Execution;
using Lumyte.Graphics.Abstractions;
using Lumyte.Graphics.Hosting;
using Lumyte.Memory.DependencyInjection;
using Lumyte.Resources;
using Lumyte.Resources.DependencyInjection;
using Lumyte.Resources.Graphics;
using Lumyte.Resources.Graphics.Drawing2D;
using Microsoft.Extensions.DependencyInjection;

namespace Lumyte.UI.SampleSupport;

internal sealed class UiSampleResources(ServiceProvider services, ExecutionRuntime execution, ResourceReference<Renderer2DResource> reference) : IAsyncDisposable
{
    internal ResourceReference<Renderer2DResource> Reference { get; } = reference;

    internal ResourceManager Manager => services.GetRequiredService<ResourceManager>();

    public async ValueTask DisposeAsync()
    {
        Reference.Dispose();
        await CompleteAsync(execution, Manager.DisposeAsync().AsTask());
        await CompleteAsync(execution, execution.StopAsync().AsTask());
        await services.DisposeAsync();
    }

    internal static async ValueTask<UiSampleResources> CreateAsync(IGraphicDevice device)
    {
        var collection = new ServiceCollection();
        collection.AddMemoryManagement();
        collection.AddGraphicsDevice<BorrowedFactory>(ServiceLifetime.Singleton);
        collection.AddSingleton(new BorrowedFactory(device));
        collection.AddSingleton(new UnusedSource());
        collection.AddResources(builder => builder.UseSource<UnusedSource>().AddGraphics2D());
        collection.AddResourceGraphics();

        // An application definition is configured before ResourceManager is constructed.
        collection.AddGraphicsResource(DrawingGraphicsResources2D.Pipeline, new GraphicsPipelineDefinition
        {
            VertexShader = DrawingGraphicsResources2D.VertexShader,
            FragmentShader = DrawingGraphicsResources2D.FragmentShader,
            Label = "ui-sample-configured-pipeline",
            Optimization = PipelineOptimizationMode.PreferReuse,
        });
        ServiceProvider services = collection.BuildServiceProvider();
        ExecutionRuntime execution = services.GetRequiredService<ExecutionRuntime>();
        execution.PrepareOnCurrentHost(OwnerPlacement.Host, OperatingSystem.IsBrowser() ? CpuExecutionMode.Cooperative : CpuExecutionMode.ThreadPool, 1, new ExecutionOptions());
        try
        {
            await CompleteAsync(execution, execution.StartAsync().AsTask());
            await services.GetRequiredService<IGraphicsDeviceService>().InitializeAsync();
            Task<ResourceReference<Renderer2DResource>> acquisition = services.GetRequiredService<ResourceManager>().AcquireRenderer2DAsync().AsTask();
            await CompleteAsync(execution, acquisition);
            ResourceReference<Renderer2DResource> reference = await acquisition;
            return new(services, execution, reference);
        }
        catch
        {
            await CompleteAsync(execution, services.GetRequiredService<ResourceManager>().DisposeAsync().AsTask());
            await CompleteAsync(execution, execution.StopAsync().AsTask());
            await services.DisposeAsync();
            throw;
        }
    }

    private static async Task CompleteAsync(ExecutionRuntime execution, Task operation)
    {
        while (OperatingSystem.IsBrowser() && !operation.IsCompleted)
        {
            execution.PumpHostLifecycle(64, TimeSpan.FromMilliseconds(2));
            execution.PumpJobs(64, TimeSpan.FromMilliseconds(2));
            await Task.Delay(1);
        }

        await operation;
    }

    private sealed class BorrowedFactory(IGraphicDevice device) : IGraphicsDeviceFactory
    {
        public ValueTask<IGraphicsDeviceOwner> CreateAsync(CancellationToken cancellationToken = default)
        {
            cancellationToken.ThrowIfCancellationRequested();
            return ValueTask.FromResult<IGraphicsDeviceOwner>(new BorrowedOwner(device));
        }
    }

    private sealed class BorrowedOwner(IGraphicDevice device) : IGraphicsDeviceOwner
    {
        public IGraphicDevice Device { get; } = device;

        public ValueTask DisposeAsync() => ValueTask.CompletedTask;
    }

    private sealed class UnusedSource : IResourceSource
    {
        public ValueTask<ResourceSourceSnapshot> OpenSnapshotAsync(ResourceId id, CancellationToken cancellationToken = default) => throw new InvalidOperationException("Embedded defaults must not read the sample source.");

        public ValueTask<string?> GetRevisionAsync(ResourceId id, CancellationToken cancellationToken = default) => new((string?)null);
    }
}
```

## UiSampleScreenshot

<!-- lumyte:declarations -->
```csharp
using System.Buffers.Binary;
using System.IO.Compression;
using System.Numerics;
using Lumyte.Graphics.Abstractions;
using Lumyte.Graphics.Drawing2D;

namespace Lumyte.UI.SampleSupport;

internal static class UiSampleScreenshot
{
    internal static async ValueTask<byte[]> CaptureAsync(IGraphicDevice device, UiSurface surface, Vector2 scale, CancellationToken cancellationToken)
    {
        cancellationToken.ThrowIfCancellationRequested();
        surface.UpdateLayout();
        var description = new TextureDesc
        {
            Width = checked((uint)Math.Ceiling(surface.RootElement.Size.X * scale.X)),
            Height = checked((uint)Math.Ceiling(surface.RootElement.Size.Y * scale.Y)),
            Format = TextureFormat.Rgba8Srgb,
            Usage = TextureUsage.RenderAttachment | TextureUsage.CopySource,
        };
        using IGraphicsTexture target = device.CreateTexture(description);
        var canvas = new Canvas2D();
        canvas.Begin();
        canvas.Scale(scale);
        surface.Record(canvas);

        // Once GPU use begins, finish its uncancellable wait before observing request cancellation.
        byte[] pixels = await UiGraphExercise.DrawAsync(device, target, description, false, canvas.End(), null, null, false, new(0.04f, 0.04f, 0.06f, 1));
        cancellationToken.ThrowIfCancellationRequested();
        return Encode(description.Width, description.Height, pixels);
    }

    internal static byte[] Encode(uint width, uint height, byte[] pixels)
    {
        using var output = new MemoryStream();
        output.Write(new byte[] { 137, 80, 78, 71, 13, 10, 26, 10 });
        Span<byte> header = stackalloc byte[13];
        header.Clear();
        BinaryPrimitives.WriteUInt32BigEndian(header, width);
        BinaryPrimitives.WriteUInt32BigEndian(header[4..], height);
        header[8] = 8;
        header[9] = 6;
        Chunk(output, "IHDR"u8, header);
        using var compressed = new MemoryStream();
        using (var zlib = new ZLibStream(compressed, CompressionLevel.Fastest, leaveOpen: true))
        {
            for (int row = 0; row < height; row++)
            {
                zlib.WriteByte(0);
                zlib.Write(pixels.AsSpan(checked(row * (int)width * 4), checked((int)width * 4)));
            }
        }

        Chunk(output, "IDAT"u8, compressed.ToArray());
        Chunk(output, "IEND"u8, []);
        return output.ToArray();
    }

    private static void Chunk(Stream output, ReadOnlySpan<byte> type, ReadOnlySpan<byte> content)
    {
        Span<byte> number = stackalloc byte[4];
        BinaryPrimitives.WriteUInt32BigEndian(number, checked((uint)content.Length));
        output.Write(number);
        output.Write(type);
        output.Write(content);
        uint crc = Update(uint.MaxValue, type);
        crc = Update(crc, content);
        BinaryPrimitives.WriteUInt32BigEndian(number, ~crc);
        output.Write(number);

        static uint Update(uint crc, ReadOnlySpan<byte> bytes)
        {
            foreach (byte value in bytes)
            {
                crc ^= value;
                for (int bit = 0; bit < 8; bit++)
                {
                    crc = (crc >> 1) ^ ((crc & 1) == 0 ? 0 : 0xedb88320);
                }
            }

            return crc;
        }
    }
}
```

## UiSampleScreenshotHost

<!-- lumyte:declarations -->
```csharp
using Lumyte.UI.Automation;

namespace Lumyte.UI.SampleSupport;

internal sealed class UiSampleScreenshotHost(IUiAutomationHost host, Func<CancellationToken, ValueTask<byte[]>> capture) : IUiAutomationHost, IUiAutomationScreenshotHost
{
    public TimeProvider TimeProvider => host.TimeProvider;

    public ValueTask<T> RunOnUiThreadAsync<T>(Func<UiSurface, T> action, CancellationToken cancellationToken = default) => host.RunOnUiThreadAsync(action, cancellationToken);

    public ValueTask NextFrameAsync(CancellationToken cancellationToken = default) => host.NextFrameAsync(cancellationToken);

    public ValueTask<IUiAutomationInputLease> AcquireInputAsync(CancellationToken cancellationToken = default) => host.AcquireInputAsync(cancellationToken);

    public ValueTask<byte[]> CapturePngAsync(CancellationToken cancellationToken = default) => capture(cancellationToken);
}
```

## UiSavedIndicator

<!-- lumyte:declarations -->
```csharp
using Lumyte.Mathematics.Colors;

namespace Lumyte.UI.SampleSupport;

// Passive indicator configuration; callers rebuild the declaration when visibility changes.
internal sealed class UiSavedIndicator : Compose.Definitions.Rectangle
{
    internal UiSavedIndicator()
    {
        TestId = "saved-indicator";
        Width = 8;
        Height = 8;
        Fill = new SRgba<float>(0, 1, 0, 1);
        IsVisible = false;
    }
}
```
