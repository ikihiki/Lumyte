# リモート診断

このコードはIDを指定して実行します。必要なOS・native library・接続先がなければ失敗し、別の実装へ切り替えません。接続先と認証情報は実行時に明示してください。トークンを文書へ埋め込まないでください。

## 実行環境と操作

[診断サーバー](../../../src/Diagnostics/Lumyte.Diagnostics.Server/README.md) を別端末で起動し、同じ LUMYTE_DIAGNOSTICS_GAME_TOKEN を設定して実行する。

```sh
dotnet run --project samples/Lumyte.Documentation.Runner -c Release -- --id features/diagnostics/remote.md#workflow magiconion http://127.0.0.1:5001 60
## HTTP も同じサブシステム・Agent・ゲームループで動く。
dotnet run --project samples/Lumyte.Documentation.Runner -c Release -- --id features/diagnostics/remote.md#workflow http http://127.0.0.1:5000 60
```

引数は通信方式、接続先、実行秒数。接続後は SessionId を表示し、最大 60 秒のゲームループで BeforeInputProcessing の Pump を呼ぶ。Game は待ち受けポートを開かない。

InputDiagnostics と InputOverrideService は既存ローカルサンプルをそのまま共有する。Operation の opt-in 属性一つからスキーマと private メソッドへの配送が生成される。通信方式によってサブシステムを変更しない。

```csharp
services.AddDiagnosticExecutionPoint<BeforeInputProcessing>("input.before-processing");
services.AddDiagnosticSubsystem<InputDiagnostics, BeforeInputProcessing>(new("input", "Input", 1));
services.AddDiagnosticAgent<BeforeInputProcessing>();
```

所有スレッドで Activate → ConnectAsync → RunAsync → Pump の順に実行する。ネットワーク callback は bounded queue への投入だけを行い、所有スレッドで Input を更新する。操作時には `Input state: Jump=True`、終了時には `Disconnected: Jump=False` と表示する。

Counter / ActivitySource / ILogger を使って Metrics / Trace / Log を生成し、共通 Agent がサーバーへ送る。最初の Counter には 2^53 より大きい整数を記録し、実通信で精度を保持することを確認できる。

終了時は Agent を停止してから所有スレッドで ReleaseSession と Deactivate を呼び、その後に DI スコープを DisposeAsync で解放する。切断後の自動再接続は行わない。Input は小さなドメインモデルであり、既存デバイス入力の InputSystem への統合はまだ含まない。

[サーバー側の操作方法](../../../src/Diagnostics/Lumyte.Diagnostics.Server/README.md)、[自動で別プロセス起動する再現スクリプト](../../diagnostics/communication-verification.md) を参照する。

### 設定診断

絶対パスの `LUMYTE_DIAGNOSTICS_SETTINGS_PATH` を指定すると、音声設定を同じ実行ポイントで公開します。

```sh
export LUMYTE_DIAGNOSTICS_SETTINGS_PATH=/tmp/lumyte-audio-settings.json
dotnet run --project samples/Lumyte.Documentation.Runner -c Release -- --id features/diagnostics/remote.md#workflow http http://127.0.0.1:5000 60
```

サーバーのSettingsページで`settings.audio`の`read`、`save`、`save-result`を操作します。
volumeとmutedを編集でき、deviceは読み取り専用です。保存にはreadで取得したRevisionが必要です。
saveのjob-idでsave-resultを実行し、Savedを確認してください。保存ファイルはサンプル終了後も保持します。
設定診断APIの詳細は[Lumyte.Diagnostics.Settings](../../../src/Diagnostics/Lumyte.Diagnostics.Settings/README.md)を参照してください。

### アニメーション診断

`LUMYTE_DIAGNOSTICS_ANIMATION=1`を指定すると、`animation`を同じ実行ポイントに登録します。

```sh
export LUMYTE_DIAGNOSTICS_ANIMATION=1
dotnet run --project samples/Lumyte.Documentation.Runner -c Release -- --id features/diagnostics/remote.md#workflow http http://127.0.0.1:5000 120
```

`sample.playback`と`sample.motion`を公開し、所有スレッドのゲームループで更新します。AnimationページではPlaybackの再生、Pause、Stop、Seek、速度変更と、状態機械の`action` Triggerを確認できます。環境変数を省略した通常実行にはAnimation対象を追加しません。

診断APIと公開範囲の詳細は[Lumyte.Diagnostics.Animation](../../../src/Diagnostics/Lumyte.Diagnostics.Animation/README.md)を参照してください。

### レンダーグラフ診断

`LUMYTE_DIAGNOSTICS_RENDER_GRAPH=1` を指定すると、`graphics.render-graph` を同じ実行ポイントに登録します。

```sh
export LUMYTE_DIAGNOSTICS_RENDER_GRAPH=1
dotnet run --project samples/Lumyte.Documentation.Runner -c Release -- --id features/diagnostics/remote.md#workflow http http://127.0.0.1:5000 120
```

`sample-frame` グラフを所有スレッドで約 16 ms ごとに Compile し、同じスレッドの Pump で診断要求を処理します。
描画を模した宣言から本物の render graph compiler が依存関係・culling・barrier・resource lifetime を計算します。
GPU コマンドの Record と実行は行わず、GPU や native graphics library は不要です。
capture の状態は `compiled`、Record 件数は 0 になります。FrameId は Compile ごとに増加します。

19 個の宣言 pass のうち 17 個が保持され、13 個の temporary resource を含みます。
`obsolete-scene-upload` は次の `upload-scene` が全面上書きするため除去され、`unused-debug` は未使用のため除去されます。
depth、shadow、lighting、bloom、UI、最終 copy の依存関係に加え、`frame-marker` は明示的な副作用として保持されます。
サーバーの Render graph ページで graph 名に `sample-frame` を指定して capture を要求すると、後続 Compile の構造を同じ capture ID で参照できます。
要求しない期間は軽量集計だけを行い、詳細 snapshot を生成しません。

HTTP と MagicOnion の両方で利用できます。環境変数を省略した通常実行にはグラフを追加しません。
診断 API と保持予算の詳細は [Lumyte.Diagnostics.RenderGraph](../../../src/Diagnostics/Lumyte.Diagnostics.RenderGraph/README.md) を参照してください。

## 実行コード

<!-- lumyte:example id=workflow lane=integration -->
```csharp
using System.Diagnostics;
using System.Diagnostics.Metrics;
using System.Globalization;
using Lumyte.Animation;
using Lumyte.Core.Time;
using Lumyte.Diagnostics;
using Lumyte.Diagnostics.Animation;
using Lumyte.Diagnostics.Remote.Sample;
using Lumyte.Diagnostics.RenderGraph;
using Lumyte.Diagnostics.Sample;
using Lumyte.Diagnostics.Settings;
using Lumyte.Diagnostics.Transport;
using Lumyte.Diagnostics.Transport.Http;
using Lumyte.Diagnostics.Transport.MagicOnion;
using Lumyte.Graphics.Pipelines;
using Lumyte.Settings;
using Lumyte.StateMachines;
using Microsoft.Extensions.Configuration;
using Microsoft.Extensions.DependencyInjection;
using Microsoft.Extensions.Logging;

string transport = args.Length > 0 ? args[0] : "magiconion";
var address = new Uri(args.Length > 1 ? args[1] : transport == "http" ? "http://127.0.0.1:5000" : "http://127.0.0.1:5001");
int seconds = int.Parse(args.Length > 2 ? args[2] : "60", CultureInfo.InvariantCulture);
string token = Environment.GetEnvironmentVariable("LUMYTE_DIAGNOSTICS_GAME_TOKEN") ?? throw new InvalidOperationException("Set LUMYTE_DIAGNOSTICS_GAME_TOKEN.");
bool renderGraphEnabled = Environment.GetEnvironmentVariable("LUMYTE_DIAGNOSTICS_RENDER_GRAPH") == "1";
bool animationEnabled = Environment.GetEnvironmentVariable("LUMYTE_DIAGNOSTICS_ANIMATION") == "1";
var services = new ServiceCollection();
services.AddLumyteDiagnostics(options =>
{
    options.Enabled = true;
    options.AllowedMeterNames = ["Lumyte.Remote.Sample", SettingsTelemetry.MeterName];
    options.AllowedActivitySourceNames = ["Lumyte.Remote.Sample", SettingsTelemetry.ActivitySourceName];
    options.AllowedLogCategoryPrefixes = ["Lumyte.Remote.Sample", SettingsTelemetry.LogCategoryName];
    if (renderGraphEnabled)
    {
        options.AllowedMeterNames = [.. options.AllowedMeterNames, RenderGraphDiagnostics.TelemetryName];
        options.AllowedActivitySourceNames = [.. options.AllowedActivitySourceNames, RenderGraphDiagnostics.TelemetryName];
        options.AllowedLogCategoryPrefixes = [.. options.AllowedLogCategoryPrefixes, RenderGraphDiagnostics.TelemetryName];
    }

    options.TraceSampleRatio = 1;
});
services.AddScoped<InputOverrideService>();
services.AddDiagnosticExecutionPoint<BeforeInputProcessing>("input.before-processing");
services.AddDiagnosticSubsystem<InputDiagnostics, BeforeInputProcessing>(new("input", "Input", 1));
services.AddDiagnosticAgent<BeforeInputProcessing>();
if (renderGraphEnabled)
{
    services.AddRenderGraphDiagnostics<BeforeInputProcessing>();
}

if (animationEnabled)
{
    services.AddAnimationDiagnostics<BeforeInputProcessing>();
}

string? settingsPath = Environment.GetEnvironmentVariable("LUMYTE_DIAGNOSTICS_SETTINGS_PATH");
using IDisposable? configuration = settingsPath == null ? null : RegisterSettings(services, settingsPath);
if (transport == "http")
{
    services.AddHttpDiagnosticTransport(options =>
    {
        options.BaseAddress = address;
        options.GameToken = token;
    });
}
else if (transport == "magiconion")
{
    services.AddMagicOnionDiagnosticTransport(options =>
    {
        options.Endpoint = address;
        options.GameToken = token;
    });
}
else
{
    throw new ArgumentException("Choose http or magiconion.");
}

using ServiceProvider provider = services.BuildServiceProvider(new ServiceProviderOptions { ValidateScopes = true, ValidateOnBuild = true });
AsyncServiceScope scope = provider.CreateAsyncScope();
try
{
    IServiceProvider game = scope.ServiceProvider;
    InputOverrideService input = game.GetRequiredService<InputOverrideService>();
    game.GetRequiredService<DiagnosticTelemetry>().Start();
    IDiagnosticPump<BeforeInputProcessing> pump = game.GetRequiredService<IDiagnosticPump<BeforeInputProcessing>>();
    DiagnosticAgent<BeforeInputProcessing> agent = game.GetRequiredService<DiagnosticAgent<BeforeInputProcessing>>();
    var animationClock = new ManualClock();
    AnimationPlayback? playback = null;
    AnimationStateMachine<SampleMotion, string>? animationMachine = null;
    AnimationOutput? animationOutput = null;
    List<AnimationEventOccurrence>? animationEvents = null;
    List<AnimationStateEvent<SampleMotion>>? stateEvents = null;
    List<AnimationStateTransition<SampleMotion>>? stateTransitions = null;
    AnimationDiagnosticRegistration? playbackRegistration = null;
    AnimationDiagnosticRegistration? machineRegistration = null;
    if (animationEnabled)
    {
        AnimationTimeline playbackTimeline = ComposeAnimation.Timeline()[ComposeAnimation.Delay(Duration.FromSeconds(120))].Build();
        playback = new AnimationPlayback(animationClock, playbackTimeline);
        playback.Play();
        var action = StateMachineTrigger.Create();
        var builder = new AnimationStateMachineBuilder<SampleMotion, string>();
        builder.AddState(SampleMotion.Idle, ComposeAnimation.Timeline()[ComposeAnimation.Delay(Duration.FromSeconds(120))].Build());
        builder.AddState(SampleMotion.Action, ComposeAnimation.Timeline()[ComposeAnimation.Delay(Duration.FromSeconds(120))].Build());
        builder.AddTransition(SampleMotion.Idle, SampleMotion.Action, trigger: action);
        animationMachine = builder.Build(animationClock, SampleMotion.Idle, "sample");
        animationOutput = new AnimationOutput();
        animationEvents = [];
        stateEvents = [];
        stateTransitions = [];
        AnimationDiagnosticRegistry registry = game.GetRequiredService<AnimationDiagnosticRegistry>();
        playbackRegistration = registry.Register("sample.playback", playback);
        machineRegistration = registry.Register(
            "sample.motion",
            animationMachine,
            static state => state.ToString(),
            new Dictionary<string, StateMachineTrigger> { ["action"] = action });
    }

    pump.Activate();
    try
    {
        using var timeout = new CancellationTokenSource(TimeSpan.FromSeconds(10));
        agent.ConnectAsync(timeout.Token).GetAwaiter().GetResult();
        Console.WriteLine($"Connected: {transport}, session={agent.SessionId}");
        Task run = agent.RunAsync();
        IGameExecutionIdentity identity = game.GetRequiredService<IGameExecutionIdentity>();
        Meter meter = game.GetRequiredService<IMeterFactory>().Create(new MeterOptions("Lumyte.Remote.Sample"));
        Counter<long> counter = meter.CreateCounter<long>("remote.frames");
        var tag = new KeyValuePair<string, object?>("lumyte.instance.id", identity.InstanceId.ToString("D"));
        using var source = new ActivitySource("Lumyte.Remote.Sample");
        ILogger logger = game.GetRequiredService<ILoggerFactory>().CreateLogger("Lumyte.Remote.Sample");
        using (logger.BeginScope(new Dictionary<string, object?> { [tag.Key] = tag.Value }))
        using (source.StartActivity("remote.start", ActivityKind.Internal, default(ActivityContext), [tag]))
        {
            counter.Add(9007199254740993L, tag);
            logger.LogInformation("Game instance connected");
        }

        long started = Stopwatch.GetTimestamp();
        long frame = 0;
        long graphFrame = 0;
        long lastGraphCompile = 0;
        RenderGraphSample.CaptureSource? graph = renderGraphEnabled ? RenderGraphSample.Create(game.GetRequiredService<RenderGraphDiagnostics>()) : null;
        bool previous = false;
        if (graph is not null)
        {
            Console.WriteLine("Render graph: sample-frame (compile-only; no GPU commands or allocations)");
        }

        Console.WriteLine("Input state: Jump=False");
        while (!run.IsCompleted && Stopwatch.GetElapsedTime(started).TotalSeconds < seconds)
        {
            pump.Pump(new(frame++, Stopwatch.GetTimestamp()), new(TimeSpan.FromMilliseconds(2), 8));
            if (playback is not null && animationMachine is not null)
            {
                animationClock.Advance(Duration.FromTimeSpan(TimeSpan.FromMilliseconds(5)));
                animationOutput!.Clear();
                animationEvents!.Clear();
                playback.Update(animationOutput, animationEvents);
                animationOutput.Clear();
                stateEvents!.Clear();
                stateTransitions!.Clear();
                animationMachine.Update("sample", animationOutput, stateEvents, stateTransitions);
            }

            if (graph is not null && (lastGraphCompile == 0 || Stopwatch.GetElapsedTime(lastGraphCompile).TotalMilliseconds >= 16))
            {
                lastGraphCompile = Stopwatch.GetTimestamp();
                using CompiledGraphicsPipeline plan = graph.Compile(frameId: ++graphFrame);
            }

            bool pressed = input.Read("Jump", false);
            if (pressed != previous)
            {
                Console.WriteLine($"Input state: Jump={pressed}");
                previous = pressed;
            }

            if (frame % 100 == 0)
            {
                counter.Add(1, tag);
            }

            Thread.Sleep(5);
        }
    }
    finally
    {
        try
        {
            agent.DisposeAsync().AsTask().GetAwaiter().GetResult();
        }
        finally
        {
            machineRegistration?.Dispose();
            playbackRegistration?.Dispose();
            input.ReleaseSession(agent.SessionId);
            pump.Deactivate();
            Console.WriteLine($"Disconnected: Jump={input.Read("Jump", false)}");
        }
    }
}
finally
{
    scope.DisposeAsync().AsTask().GetAwaiter().GetResult();
}

static IDisposable RegisterSettings(IServiceCollection services, string path)
{
    var source = new PersistedJsonFileSource(path);
    IConfigurationRoot configuration = new ConfigurationBuilder().AddPersistedJsonFile(source).Build();
    services.AddSettings(source);
    services.AddPersistedOptions<AudioSettings>("audio")
        .Validate(value => value.Volume is >= 0 and <= 1, "Volume must be between zero and one.")
        .UseJsonTypeInfo(AudioSettingsJsonContext.Default.AudioSettings);
    services.AddSettingsDiagnostics<AudioSettings, BeforeInputProcessing>("audio", fields => fields
        .Double("volume", value => value.Volume, (value, volume) => value.Volume = volume)
        .Boolean("muted", value => value.Muted, (value, muted) => value.Muted = muted)
        .String("device", value => value.Device));
    return (IDisposable)configuration;
}
```

## 補助コード 1

<!-- lumyte:declarations -->
```csharp
namespace Lumyte.Diagnostics.Remote.Sample;

internal sealed class AudioBusSettings
{
    public string Name { get; set; } = string.Empty;

    public double Gain { get; set; }
}
```

## 補助コード 2

<!-- lumyte:declarations -->
```csharp
namespace Lumyte.Diagnostics.Remote.Sample;

internal sealed class AudioSettings
{
    public double Volume { get; set; } = 0.5;

    public bool Muted { get; set; }

    public string Device { get; set; } = "default";

    public OutputSettings Output { get; set; } = new();

    public List<AudioBusSettings> Buses { get; set; } =
    [
        new() { Name = "マスター", Gain = 1 },
        new() { Name = "効果音", Gain = 0.8 },
        new() { Name = "音楽", Gain = 0.65 },
    ];

    public Dictionary<string, string> Labels { get; set; } = new()
    {
        ["profile"] = "標準",
        ["locale"] = "日本語",
    };
}
```

## 補助コード 3

<!-- lumyte:declarations -->
```csharp
using System.Text.Json.Serialization;

namespace Lumyte.Diagnostics.Remote.Sample;

[JsonSerializable(typeof(AudioSettings))]
[JsonSourceGenerationOptions(PropertyNamingPolicy = JsonKnownNamingPolicy.CamelCase)]
internal partial class AudioSettingsJsonContext : JsonSerializerContext;
```

## 補助コード 4

<!-- lumyte:declarations -->
```csharp
using Lumyte.Graphics.Abstractions;

namespace Lumyte.Diagnostics.Remote.Sample;

// Graph compilation uses declarations only. Every backend operation fails deliberately,
// so the remote diagnostic sample cannot silently pretend to record or execute GPU work.
internal sealed class CompileOnlyDevice : IGraphicDevice
{
    public event EventHandler<GraphicsDeviceLostEventArgs>? DeviceLost
    {
        add => throw Unsupported();
        remove => throw Unsupported();
    }

    public GraphicsDeviceStatus Status => throw Unsupported();

    public GraphicsDeviceLoss? Loss => throw Unsupported();

    public DeviceCaps Caps => throw Unsupported();

    public IGraphicsQueue Queue => throw Unsupported();

    public ValueTask WaitForRetirementAsync(CancellationToken cancellationToken = default) => throw Unsupported();

    public BufferLayout<T> GetBufferLayout<T>()
        where T : unmanaged => throw Unsupported();

    public IGraphicsBuffer<T> CreateBuffer<T>(BufferDesc<T> desc)
        where T : unmanaged => throw Unsupported();

    public IGraphicsTexture CreateTexture(TextureDesc desc) => throw Unsupported();

    public IGraphicsSampler CreateSampler(SamplerDesc desc) => throw Unsupported();

    public IArgumentTable CreateArgumentTable(ArgumentTableDesc desc) => throw Unsupported();

    public IGraphicsShader CreateShader(ShaderArtifact artifact) => throw Unsupported();

    public IGraphicsSemaphore CreateSemaphore() => throw Unsupported();

    public IGraphicsCommandBuffer CreateCommandBuffer(CommandBufferDesc desc) => throw Unsupported();

    public TextureCopyLayout GetTextureCopyLayout(TextureFormat format) => throw Unsupported();

    public IMeshPipeline CreateMeshPipeline(MeshPipelineDesc desc) => throw new NotSupportedException();

    public IGraphicsPipeline CreateGraphicsPipeline(GraphicsPipelineDesc desc) => throw Unsupported();

    public IGraphicsComputePipeline CreateComputePipeline(ComputePipelineDesc desc) => throw Unsupported();

    public IGraphicsShaderDataBuffer<T> CreateShaderDataBuffer<T>(ShaderArtifact artifact, ulong count, MemoryPreference memory = MemoryPreference.Automatic)
        where T : struct, IShaderArguments => throw Unsupported();

    private static NotSupportedException Unsupported() => new("This diagnostic sample only compiles render graphs; GPU operations are unavailable.");
}
```

## 補助コード 5

<!-- lumyte:declarations -->
```csharp
namespace Lumyte.Diagnostics.Remote.Sample;

internal sealed class OutputSettings
{
    public string Backend { get; set; } = "WASAPI";

    public long SampleRate { get; set; } = 48000;

    public bool SpatialAudio { get; set; } = true;
}
```

## 補助コード 6

<!-- lumyte:declarations -->
```csharp
using Lumyte.Diagnostics.RenderGraph;
using Lumyte.Graphics.Abstractions;
using Lumyte.Graphics.Pipelines;
using Lumyte.Graphics.RenderGraph;
using Graph = Lumyte.Graphics.RenderGraph.RenderGraph;

namespace Lumyte.Diagnostics.Remote.Sample;

internal static class RenderGraphSample
{
    internal static CaptureSource Create(RenderGraphDiagnostics observer) => new(observer);

    private static GraphicsBoundPipelineTemplate BuildTemplate(IGraphicDevice device)
    {
        var graph = new Graph(device);
        var copyWrite = new BarrierScope(PipelineStage.Copy, ResourceAccess.CopyWrite);
        var copyRead = new BarrierScope(PipelineStage.Copy, ResourceAccess.CopyRead);
        var computeRead = new BarrierScope(PipelineStage.ComputeShader, ResourceAccess.ShaderRead);
        var computeWrite = new BarrierScope(PipelineStage.ComputeShader, ResourceAccess.ShaderWrite);
        var vertexRead = new BarrierScope(PipelineStage.VertexShader, ResourceAccess.ShaderRead);
        var sampledRead = new BarrierScope(PipelineStage.FragmentShader, ResourceAccess.ShaderRead);
        var colorWrite = new BarrierScope(PipelineStage.ColorOutput, ResourceAccess.ColorWrite);
        var colorReadWrite = new BarrierScope(PipelineStage.ColorOutput, ResourceAccess.ColorRead | ResourceAccess.ColorWrite);
        var depthWrite = new BarrierScope(PipelineStage.DepthStencil, ResourceAccess.DepthStencilWrite);
        var depthRead = new BarrierScope(PipelineStage.DepthStencil, ResourceAccess.DepthStencilRead);

        RenderGraphBuffer<uint> scene = graph.CreateBuffer(new BufferDesc<uint> { Count = 1024, Usage = BufferUsage.CopyDestination | BufferUsage.ShaderRead }, "scene-data");
        RenderGraphBuffer<uint> visible = graph.CreateBuffer(new BufferDesc<uint> { Count = 256, Usage = BufferUsage.ShaderRead | BufferUsage.ShaderWrite }, "visible-instances");
        RenderGraphTexture depth = CreateTexture(graph, "depth", TextureFormat.Depth32Float);
        RenderGraphTexture shadow = CreateTexture(graph, "shadow-depth", TextureFormat.Depth32Float);
        RenderGraphTexture gbuffer = CreateTexture(graph, "gbuffer");
        RenderGraphTexture hdr = CreateTexture(graph, "hdr-color");
        RenderGraphTexture bloomA = CreateTexture(graph, "bloom-a");
        RenderGraphTexture bloomB = CreateTexture(graph, "bloom-b");
        RenderGraphTexture post = CreateTexture(graph, "post-color");
        RenderGraphTexture grade = CreateTexture(graph, "graded-color");
        RenderGraphTexture ui = CreateTexture(graph, "ui-color");
        RenderGraphTexture output = CreateTexture(graph, "frame-output");
        RenderGraphBuffer<uint> debug = graph.CreateBuffer(new BufferDesc<uint> { Count = 16, Usage = BufferUsage.ShaderWrite }, "unused-debug-data");

        graph.AddPass("obsolete-scene-upload", UnsupportedRecording).UseBuffer(scene, copyWrite);
        graph.AddPass("upload-scene", UnsupportedRecording).UseBuffer(scene, copyWrite, discard: true);
        graph.AddPass("cull-instances", UnsupportedRecording).UseBuffer(scene, computeRead).UseBuffer(visible, computeWrite, discard: true);
        graph.AddPass("depth-prepass", UnsupportedRecording).UseBuffer(visible, vertexRead).UseTexture(depth, TextureState.DepthStencilAttachment, depthWrite, discard: true);
        graph.AddPass("shadow-map", UnsupportedRecording).UseBuffer(visible, vertexRead).UseTexture(shadow, TextureState.DepthStencilAttachment, depthWrite, discard: true);
        graph.AddPass("gbuffer", UnsupportedRecording)
            .UseBuffer(visible, vertexRead)
            .UseTexture(depth, TextureState.DepthStencilAttachment, depthRead)
            .UseTexture(gbuffer, TextureState.ColorAttachment, colorWrite, discard: true);
        graph.AddPass("lighting", UnsupportedRecording)
            .UseTexture(gbuffer, TextureState.Sampled, sampledRead)
            .UseTexture(shadow, TextureState.Sampled, sampledRead)
            .UseTexture(hdr, TextureState.ColorAttachment, colorWrite, discard: true);
        graph.AddPass("sky", UnsupportedRecording).UseTexture(hdr, TextureState.ColorAttachment, colorReadWrite);
        graph.AddPass("particles", UnsupportedRecording).UseTexture(hdr, TextureState.ColorAttachment, colorReadWrite);
        graph.AddPass("bloom-threshold", UnsupportedRecording).UseTexture(hdr, TextureState.Sampled, sampledRead).UseTexture(bloomA, TextureState.ColorAttachment, colorWrite, discard: true);
        graph.AddPass("bloom-horizontal", UnsupportedRecording).UseTexture(bloomA, TextureState.Sampled, sampledRead).UseTexture(bloomB, TextureState.ColorAttachment, colorWrite, discard: true);
        graph.AddPass("bloom-vertical", UnsupportedRecording).UseTexture(bloomB, TextureState.Sampled, sampledRead).UseTexture(bloomA, TextureState.ColorAttachment, colorWrite, discard: true);
        graph.AddPass("tonemap", UnsupportedRecording)
            .UseTexture(hdr, TextureState.Sampled, sampledRead)
            .UseTexture(bloomA, TextureState.Sampled, sampledRead)
            .UseTexture(post, TextureState.ColorAttachment, colorWrite, discard: true);
        graph.AddPass("color-grade", UnsupportedRecording).UseTexture(post, TextureState.Sampled, sampledRead).UseTexture(grade, TextureState.ColorAttachment, colorWrite, discard: true);
        graph.AddPass("ui-base", UnsupportedRecording).UseTexture(grade, TextureState.Sampled, sampledRead).UseTexture(ui, TextureState.ColorAttachment, colorWrite, discard: true);
        graph.AddPass("ui-overlay", UnsupportedRecording).UseTexture(ui, TextureState.ColorAttachment, colorReadWrite);
        StandaloneRenderGraphPass copy = graph.AddPass("final-copy", UnsupportedRecording).UseTexture(ui, TextureState.CopySource, copyRead).UseTexture(output, TextureState.CopyDestination, copyWrite, discard: true);
        graph.AddPass("frame-marker", UnsupportedRecording).DependsOn(copy).KeepAlive();
        graph.AddPass("unused-debug", UnsupportedRecording).UseBuffer(debug, computeWrite);
        graph.ExportTexture(output, TextureState.Sampled, sampledRead);
        return graph.CompileToTemplate();
    }

    private static RenderGraphTexture CreateTexture(Graph graph, string name, TextureFormat format = TextureFormat.Rgba8Unorm)
    {
        var desc = new TextureDesc
        {
            Width = 1280,
            Height = 720,
            Format = format,
            Usage = TextureUsage.CopySource | TextureUsage.CopyDestination | TextureUsage.Sampled | TextureUsage.RenderAttachment,
        };
        return graph.CreateTexture(desc, name);
    }

    private static void UnsupportedRecording(StandaloneRenderGraphContext context) => throw new NotSupportedException("This sample provides declarations for compile diagnostics only.");

    internal sealed class CaptureSource(RenderGraphDiagnostics observer) : IDisposable
    {
        public void Dispose()
        {
        }

        internal CompiledGraphicsPipeline Compile(long frameId)
        {
            using var execution = new GraphicsPipelineBuilder(new CompileOnlyDevice(), "sample-frame", observer);
            using GraphicsBoundPipelineTemplate template = BuildTemplate(execution.Device!);
            execution.Invoke(template);
            return execution.Compile(frameId);
        }
    }
}
```

## 補助コード 7

<!-- lumyte:declarations -->
```csharp
namespace Lumyte.Diagnostics.Remote.Sample;

internal enum SampleMotion
{
    Idle,
    Action,
}
```
