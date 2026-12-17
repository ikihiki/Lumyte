# 状態機械

## 接続と切断を切り替える

最初は `Idle` です。「切断」を先に押しても変わりません。「接続」を押すと `Online` になり、「切断」で戻ります。

<!-- lumyte:example id=connect kind=signals -->
```csharp
using Lumyte.StateMachines;
using static Lumyte.StateMachines.ComposeStateMachines;

var idle = new State<object>("Idle");
var online = new State<object>("Online");
var machine = Machine<object, bool>(idle)[
    new Transition<object, bool>(idle, online, true),
    new Transition<object, bool>(online, idle, false)
].Build(new object());

preview.Text("状態", () => machine.CurrentState.Name);
preview.Button("接続", () => machine.Fire(true));
preview.Button("切断", () => machine.Fire(false));
```

<!-- lumyte:verify -->
```csharp
if (machine.Fire(false) || !machine.Fire(true) || machine.CurrentState != online)
{
    throw new InvalidOperationException("Unexpected preview state.");
}
```

遷移は「どの状態で、何を受けると、どこへ進むか」の組です。許可していない組み合わせは `Fire` が `false` を返します。

接続と切断の代わりに、開始と再生完了を使うのが[アニメーションの状態遷移](../animation/state-machine.md)です。ゲームで複数の場面を重ねる場合は [WorldStack](../game/worlds.md) も参照してください。

## 手元での実行と検証

状態、ガード付き遷移、遷移時の処理を組み合わせます。Connect後にReadyを設定すると接続完了へ進みます。

## 実行環境と操作

既存 Composition の `Machine(...)[...]` と `Build(context)` で実行者を作り、型付きトリガーで接続状態を切り替える。ガード、優先順位、入場・退出、エフェクト、通知を確認する。

```sh
dotnet run --project samples/Lumyte.Documentation.Runner -- --id features/state-machines/README.md#connection
```

## 実行コード

<!-- lumyte:example id=connection -->
```csharp
using Lumyte.StateMachines;
using Lumyte.StateMachines.Sample;
using static Lumyte.StateMachines.ComposeStateMachines;

var input = new ConnectionInput();
State<ConnectionInput> idle = new State<ConnectionInput>("Idle").OnEnter(context => context.Log.Add("Enter Idle")).OnExit(context => context.Log.Add("Exit Idle"));
State<ConnectionInput> connecting = new State<ConnectionInput>("Connecting").OnEnter(context => context.Log.Add("Enter Connecting"));
State<ConnectionInput> ready = new State<ConnectionInput>("Ready").OnEnter(context => context.Log.Add("Enter Ready"));
StateMachineInstance<ConnectionInput, ConnectionTrigger> machine = Machine<ConnectionInput, ConnectionTrigger>(idle)[new Transition<ConnectionInput, ConnectionTrigger>(idle, connecting, ConnectionTrigger.Connect).When(context => context.Configured).Effect(context => context.Log.Add("Connect")).WithPriority(10), new Transition<ConnectionInput, ConnectionTrigger>(connecting, ready, ConnectionTrigger.Ready).When(context => context.Ready)].Build(input);
machine.Transitioned += transition => Console.WriteLine($"{transition.From.Name} -> {transition.To.Name}");
if (!machine.Fire(ConnectionTrigger.Connect))
{
    throw new InvalidOperationException("The configured connection should start.");
}

input.Ready = true;
if (!machine.CanFire(ConnectionTrigger.Ready) || !machine.Fire(ConnectionTrigger.Ready) || !ReferenceEquals(machine.CurrentState, ready))
{
    throw new InvalidOperationException("The connection should enter its ready state.");
}

foreach (string action in input.Log)
{
    Console.WriteLine(action);
}
```

## この例で使う型

<!-- lumyte:declarations -->
```csharp
namespace Lumyte.StateMachines.Sample;

internal sealed class ConnectionInput
{
    /// <summary>Gets or sets a value indicating whether configured.</summary>
    public bool Configured { get; set; } = true;

    /// <summary>Gets or sets a value indicating whether ready.</summary>
    public bool Ready { get; set; }

    /// <summary>Gets the log.</summary>
    public List<string> Log { get; } = [];
}
```

<!-- lumyte:declarations -->
```csharp
namespace Lumyte.StateMachines.Sample;

internal enum ConnectionTrigger
{
    /// <summary>Specifies connect.</summary>
    Connect,

    /// <summary>Specifies ready.</summary>
    Ready,
}
```
