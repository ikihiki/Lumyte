# Diagnostics

## 診断コマンドの値を読み取る

「入力を切り替える」を押すと、真偽値が反転します。型を付けた引数を診断操作側で読むところまでを試せます。

<!-- lumyte:example id=arguments kind=signals -->
```csharp
using Lumyte.Diagnostics;

var fields = new Dictionary<string, DiagnosticValue> {
    ["jump"] = DiagnosticValue.From(false)
};
var input = new DiagnosticArguments(fields);
preview.Text("ジャンプ", () => input.GetBoolean("jump"));
preview.Button("入力を切り替える", () =>
    fields["jump"] = DiagnosticValue.From(!input.GetBoolean("jump")));
```

<!-- lumyte:verify -->
```csharp
preview.Invoke("入力を切り替える");
if (!input.GetBoolean("jump"))
{
    throw new InvalidOperationException("Unexpected preview state.");
}
```

コマンド側で値を `DiagnosticValue` にし、受け手はキーと型を指定して取り出します。
別プロセスと接続する場合は[リモート診断](remote.md)を使います。

入力が効かない場合は、まず[キーの割り当て](../input/README.md)、次に[下の層の入力が遮断されていないか](../game/worlds.md)を確認します。別プロセスからの操作では[ゲーム側](ui-game.md)を起動してから[操作側](ui-operator.md)をつなぎます。

## 手元での実行と検証

診断情報の収集と操作の配送を設定します。ローカル実行のみで、診断サーバーやトークンは不要です。

## 実行環境と操作

```sh
dotnet run --project samples/Lumyte.Documentation.Runner -c Release -- --id features/diagnostics/README.md#workflow
```

DI スコープ内の `InputOverrideService` を通常の Input 読み取りと生成された `InputDiagnostics` が共有する。`override-button` を投入し、入力処理前の所有スレッドで Pump を呼び、`Jump overridden: True` と lease-id を確認できる。その後、標準 Counter / ActivitySource / ILogger が生成した metric / log / span の JSON を出力する。

`InputDiagnostics` には Operation 属性一つだけを付ける。引数と戻り値は名前・型から推論する。public な `IDiagnosticContributor.Configure` は Generator が明示実装する。

このサンプルの Input は実行可能な小さなドメインモデルであり、`Lumyte.Input.InputSystem` のデバイス入力へはまだ統合していない。Jump の押下値を 1〜5,000 ms だけ上書きし、同じ Actor / Session の操作に限定する。他の所有者を拒否し、単調増加時計の期限で解除する。`ReleaseSession` を切断時に所有スレッドで呼ぶ。解除後の Read は物理入力へ戻る。

`DiagnosticRequest.Permissions` / ActorId は信頼済みホストが与える前提である。今回のサンプルはローカルで実行し、サーバーへ接続しない。JSON 出力は確認用であり、Browser 通信プロトコルを実装したものではない。

[基盤 API とライフサイクル](../../../src/Diagnostics/Lumyte.Diagnostics/README.md)、[ADR](../../adr/diagnostics/DIAGNOSTICS-0001-diagnostics-transport.md) を参照する。

## 実行コード

<!-- lumyte:example id=workflow lane=integration -->
```csharp
using System.Diagnostics;
using System.Diagnostics.Metrics;
using System.Text.Json;
using Lumyte.Diagnostics;
using Lumyte.Diagnostics.Sample;
using Microsoft.Extensions.DependencyInjection;
using Microsoft.Extensions.Logging;

var services = new ServiceCollection();
services.AddLumyteDiagnostics(options =>
{
    options.Enabled = true;
    options.AllowedMeterNames = ["Lumyte.Input.Sample"];
    options.AllowedActivitySourceNames = ["Lumyte.Input.Sample"];
    options.AllowedLogCategoryPrefixes = ["Lumyte.Input.Sample"];
    options.TraceSampleRatio = 1;
});
services.AddScoped<InputOverrideService>();
services.AddDiagnosticExecutionPoint<BeforeInputProcessing>("input.before-processing");
services.AddDiagnosticSubsystem<InputDiagnostics, BeforeInputProcessing>(new("input", "Input", 1));
using ServiceProvider provider = services.BuildServiceProvider(new ServiceProviderOptions { ValidateScopes = true });
using IServiceScope game = provider.CreateScope();
IDiagnosticPump<BeforeInputProcessing> pump = game.ServiceProvider.GetRequiredService<IDiagnosticPump<BeforeInputProcessing>>();
InputOverrideService input = game.ServiceProvider.GetRequiredService<InputOverrideService>();
DiagnosticTelemetry collector = game.ServiceProvider.GetRequiredService<DiagnosticTelemetry>();
IGameExecutionIdentity identity = game.ServiceProvider.GetRequiredService<IGameExecutionIdentity>();
collector.Start();
pump.Activate();
var context = new DiagnosticOperationContext(Guid.NewGuid(), Guid.NewGuid(), default, "developer", null, default);
var arguments = new Dictionary<string, DiagnosticValue>
{
    ["button"] = DiagnosticValue.From("Jump"),
    ["pressed"] = DiagnosticValue.From(true),
    ["duration-ms"] = DiagnosticValue.From(200L),
};
Task<DiagnosticOperationResult> task = pump.SubmitAsync(new("input", "override-button", context, arguments, new HashSet<DiagnosticPermission> { DiagnosticPermission.OverrideInput }, Stopwatch.GetTimestamp() + Stopwatch.Frequency));
pump.Pump(new(1, Stopwatch.GetTimestamp()), new(TimeSpan.FromMilliseconds(10), 8));
Console.WriteLine(JsonSerializer.Serialize(task.GetAwaiter().GetResult()));
Console.WriteLine($"Jump overridden: {input.Read("Jump", physicalState: false)}");
Meter meter = game.ServiceProvider.GetRequiredService<IMeterFactory>().Create(new MeterOptions("Lumyte.Input.Sample"));
Counter<long> counter = meter.CreateCounter<long>("input.overrides");
var tag = new KeyValuePair<string, object?>("lumyte.instance.id", identity.InstanceId.ToString("D"));
using var source = new ActivitySource("Lumyte.Input.Sample");
ILogger logger = game.ServiceProvider.GetRequiredService<ILoggerFactory>().CreateLogger("Lumyte.Input.Sample");
using (logger.BeginScope(new Dictionary<string, object?> { [tag.Key] = tag.Value }))
using (source.StartActivity("input.override", ActivityKind.Internal, default(ActivityContext), [tag]))
{
    counter.Add(1, tag);
    logger.LogInformation("Button {Button} overridden", "Jump");
}

while (collector.TryRead(out DiagnosticEvent? item))
{
    Console.WriteLine(JsonSerializer.Serialize(item));
}

input.ReleaseSession(context.SessionId);
pump.Deactivate();
```

## BeforeInputProcessing

<!-- lumyte:declarations -->
```csharp
namespace Lumyte.Diagnostics.Sample;

/// <summary>The typed input execution point.</summary>
public sealed class BeforeInputProcessing
{
}
```

## ButtonOverrideReceipt

<!-- lumyte:declarations -->
```csharp
namespace Lumyte.Diagnostics.Sample;

/// <summary>The generated scalar response shape.</summary>
/// <param name="LeaseId">The lease ID.</param>
public sealed record ButtonOverrideReceipt(string LeaseId);
```

## InputDiagnostics

<!-- lumyte:declarations -->
```csharp
namespace Lumyte.Diagnostics.Sample;

/// <summary>One opt-in attribute; argument and output schemas are generated.</summary>
/// <param name="input">The shared scoped input service.</param>
public sealed partial class InputDiagnostics(InputOverrideService input)
{
    private readonly InputOverrideService _input = input;

    [DiagnosticOperation(DiagnosticPermission.OverrideInput)]
    private DiagnosticResult<ButtonOverrideReceipt> OverrideButton(
        DiagnosticOperationContext context, string button, bool pressed, long durationMs)
        => _input.Override(context, button, pressed, durationMs);
}
```

## InputOverrideService

<!-- lumyte:declarations -->
```csharp
namespace Lumyte.Diagnostics.Sample;

/// <summary>A small owner-thread input domain used to demonstrate expiring overrides.</summary>
/// <param name="clock">The monotonic clock.</param>
public sealed class InputOverrideService(TimeProvider clock)
{
    private readonly TimeProvider _clock = clock;
    private readonly Dictionary<string, Lease> _leases = new(StringComparer.Ordinal);
    private readonly int _owner = Environment.CurrentManagedThreadId;

    /// <summary>Applies an owned, expiring override.</summary>
    /// <param name="context">The trusted execution context.</param>
    /// <param name="button">The logical button.</param>
    /// <param name="pressed">The state.</param>
    /// <param name="durationMs">The duration.</param>
    /// <returns>The lease.</returns>
    public DiagnosticResult<ButtonOverrideReceipt> Override(DiagnosticOperationContext context, string button, bool pressed, long durationMs)
    {
        CheckOwner();
        Prune();
        if (button != "Jump" || durationMs is < 1 or > 5000)
        {
            return DiagnosticResult<ButtonOverrideReceipt>.Reject("invalid-input", "Unknown button or invalid duration.");
        }

        if (_leases.TryGetValue(button, out Lease? existing) && (existing.Actor != context.ActorId || existing.Session != context.SessionId))
        {
            return DiagnosticResult<ButtonOverrideReceipt>.Reject("input-busy", "Button is owned by another actor.");
        }

        var id = Guid.NewGuid();
        _leases[button] = new(id, context.SessionId, context.ActorId, pressed, _clock.GetTimestamp() + ((durationMs * _clock.TimestampFrequency) / 1000));
        return DiagnosticResult<ButtonOverrideReceipt>.Success(new(id.ToString("D")));
    }

    /// <summary>Combines real input with the active override.</summary>
    /// <param name="button">The logical button.</param>
    /// <param name="physicalState">The real input state.</param>
    /// <returns>The resulting state.</returns>
    public bool Read(string button, bool physicalState)
    {
        CheckOwner();
        Prune();
        return _leases.TryGetValue(button, out Lease? lease) ? lease.Pressed : physicalState;
    }

    /// <summary>Releases every lease associated with a disconnected session.</summary>
    /// <param name="session">The stopped session.</param>
    public void ReleaseSession(Guid session)
    {
        CheckOwner();
        foreach (string button in _leases.Where(pair => pair.Value.Session == session).Select(pair => pair.Key).ToArray())
        {
            _leases.Remove(button);
        }
    }

    private void Prune()
    {
        foreach (string button in _leases.Where(pair => pair.Value.Deadline <= _clock.GetTimestamp()).Select(pair => pair.Key).ToArray())
        {
            _leases.Remove(button);
        }
    }

    private void CheckOwner()
    {
        if (Environment.CurrentManagedThreadId != _owner)
        {
            throw new InvalidOperationException("Input must run on its owning thread.");
        }
    }

    private sealed record Lease(Guid Id, Guid Session, string Actor, bool Pressed, long Deadline);
}
```
