# Input

## ジャンプのキーを変える

「キーを変更」を押すと、ジャンプに割り当てるキーがSpaceとJの間で変わります。操作名は同じままです。

<!-- lumyte:example id=binding kind=signals -->
```csharp
using Lumyte.Input.Abstractions;
using Lumyte.Input.Actions;

ActionProfile Bind(Key key)
{
    var jump = Compose.Action("jump", ActionValueKind.Button);
    var binding = Compose.Binding(id: "jump-key", actionId: jump, control: InputControl.ForKey(key));
    return Compose.Profile()[Compose.Context(id: "game")[
        Compose.Context.Actions()[jump], Compose.Context.Bindings()[binding]]].Build();
}

var profile = Bind(Key.Space);
Key Current() => (Key)profile.Bindings[0].Control.Index;
preview.Text("操作", () => profile.Bindings[0].ActionId);
preview.Text("キー", Current);
preview.Button("キーを変更", () => profile = Bind(Current() == Key.Space ? Key.J : Key.Space));
```

<!-- lumyte:verify -->
```csharp
if (Current() != Key.Space || Bind(Key.J).Bindings[0].Control != InputControl.ForKey(Key.J))
{
    throw new InvalidOperationException("Unexpected preview state.");
}
```

`Action` はしたいこと、`Binding` は入力との対応、`Context` はその対応が使える場面です。この例は割り当てを作り直します。実際のキー入力は[ブラウザーUI](../ui/browser.md)で試せます。

[ゲームで矢印キーを試す](../game/movement.md) ／ [ゲームパッドの Start と Escape を同じ操作にする](../ui/tutorial/game.md#example-game-commands) ／ [割り当てを次の起動に残す仕組み](../resources/settings.md)

## 手元での実行と検証

アクション・認識・永続設定を接続します。例は一時ディレクトリの設定ファイルを使用します。

## 実行環境と操作

Composition で common コンテキスト内に jump と認識を定義し、game が継承して
バインディングを上書きします。通常の子要素に Context をネストし、
アクション参照・有効化・照会・リバインド・バッファ消費には定義オブジェクトを渡します。保存する定義には親子関係を保持します。

実 OS 入力の代わりにデモ Source を使い、DI から InputSystem に接続します。

```sh
dotnet run --project samples/Lumyte.Documentation.Runner -- --id features/input/README.md#workflow /tmp/input-settings.json
```

J キーをリバインド候補として捕捉し、設定ファイルへ保存します。保存成功後の
次の更新で適用し、解放・再押下から jump-press を認識してバッファを一度消費
します。同じファイルを指定して再実行すると保存済みのキーを復元します。

InputTimeSource は InputSystem 構築後に接続するため、構築中の再帰的 DI 解決と
終了処理中のサービス再解決を避けられます。加工側はコンテナーに依存しません。

このコンソール例は保存完了を同期的に待ちます。UI は非同期保存し、保存後の
QueueCommittedSettings を入力管理スレッドの次回更新に実行してください。

タッチバックエンドを接続すると同じ構成で仮想コントローラーを生成できます。
Advanced.Tests はタッチのスワイプ、ピンチ、回転、キャンセルも検証します。

## 実行コード

<!-- lumyte:example id=workflow lane=integration -->
```csharp
global::Lumyte.Input.Advanced.Sample.Program.Run(args);
```

## 設定と入力の接続

<!-- lumyte:declarations -->
```csharp
using Lumyte.Input.Abstractions;
using Lumyte.Input.Actions;
using Lumyte.Input.Processing;
using Lumyte.Input.Settings;
using Lumyte.Settings;
using Microsoft.Extensions.Configuration;
using Microsoft.Extensions.DependencyInjection;

namespace Lumyte.Input.Advanced.Sample;

internal static class Program
{
    internal static void Run(string[] args)
    {
        string path = Path.GetFullPath(args.Length > 0 ? args[0] : Path.Combine(Path.GetTempPath(), "lumyte-input-sample.json"));
        var source = new PersistedJsonFileSource(path);
        using var configuration = new ConfigurationManager();
        configuration.AddPersistedJsonFile(source);
        var services = new ServiceCollection();
        services.AddSettings(source);
        services.AddInputSettings();

        // Composition builds defaults once; persisted settings remain the source of runtime overrides.
        Compose.Definitions.Action jump = Compose.Action("jump", ActionValueKind.Button);
        Compose.Definitions.Binding commonBinding = Compose.Binding(id: "common-jump", actionId: jump, control: InputControl.ForKey(Key.Space));
        Compose.Definitions.Binding gameBinding = Compose.Binding(id: "jump-key", actionId: jump, control: InputControl.ForKey(Key.J));
        Compose.Definitions.Recognition press = Compose.Recognition(id: "jump-press", kind: RecognitionKind.Press, actions: [jump], window: TimeSpan.FromSeconds(1));
        Compose.Definitions.Context game = Compose.Context(id: "game")[Compose.Context.Bindings()[gameBinding]];
        Compose.Definitions.Context common = Compose.Context(id: "common")[
            Compose.Context.Actions()[jump],
            Compose.Context.Bindings()[commonBinding],
            Compose.Context.Recognitions()[press],
            game];
        ActionProfile defaults = Compose.Profile()[common].Build();
        services.Configure<InputActionSettings>(settings =>
        {
            InputActionSettings initial = InputSettingsConverter.ToSettings(defaults);
            settings.Actions = initial.Actions;
            settings.Contexts = initial.Contexts;
            settings.Bindings = initial.Bindings;
            settings.Recognitions = initial.Recognitions;
        });
        services.AddSingleton<DemoSource>();
        services.AddSingleton<InputTimeSource>();
        services.AddSingleton(provider => new CorrectingInputSource(provider.GetRequiredService<DemoSource>(), InputSettingsConverter.BuildCorrections(provider.GetRequiredService<IEditableOptions<InputProcessingSettings>>().Current.Value), provider.GetRequiredService<InputTimeSource>().GetElapsedTime));
        services.AddSingleton(provider => new VirtualizingInputSource(provider.GetRequiredService<CorrectingInputSource>(), descriptor => descriptor.Kind == InputDeviceKind.Touch ? new TouchControllerGenerator() : null, provider.GetRequiredService<InputTimeSource>().GetElapsedTime));
        services.AddSingleton<IInputSource>(provider => provider.GetRequiredService<VirtualizingInputSource>());
        services.AddSingleton(provider =>
        {
            var system = new InputSystem(provider.GetServices<IInputSource>());
            provider.GetRequiredService<InputTimeSource>().Attach(system);
            return system;
        });
        services.AddSingleton(provider =>
        {
            InputActionSettings settings = provider.GetRequiredService<IEditableOptions<InputActionSettings>>().Current.Value;
            return new ActionSystem(InputSettingsConverter.BuildProfile(settings), new InputBufferOptions(TimeSpan.FromSeconds(settings.BufferLifetimeSeconds), settings.BufferMaxEntries));
        });
        services.AddSingleton<InputSettingsCoordinator>();
        using ServiceProvider provider = services.BuildServiceProvider();
        provider.GetRequiredService<ISettingsDocument>().ValidateRegisteredSettings();
        InputSystem input = provider.GetRequiredService<InputSystem>();
        ActionSystem actions = provider.GetRequiredService<ActionSystem>();
        InputSettingsCoordinator coordinator = provider.GetRequiredService<InputSettingsCoordinator>();
        DemoSource backend = provider.GetRequiredService<DemoSource>();
        var records = new List<InputRecord>();
        input.Recorded += records.Add;
        actions.Recognized += operation => Console.WriteLine($"recognized: {operation.RecognitionId}");
        coordinator.QueueCommittedSettings();
        actions.QueueContextActivation(game);
        Tick();
        RebindSession capture = actions.BeginRebind(gameBinding, new RebindOptions(TimeSpan.FromSeconds(5)));
        backend.Send(new KeyData(Key.J, true, false));
        Tick();
        if (capture.Candidate is null)
        {
            throw new InvalidOperationException("The demo key was not captured.");
        }

        // Blocking is confined to this console demo; a UI awaits saving and applies on its input thread.
        SettingsSaveResult<InputActionSettings> saved = coordinator.SaveRebindAsync(capture, RebindConflictPolicy.Allow).GetAwaiter().GetResult();
        Console.WriteLine($"save: {saved.Status}, file: {path}");
        coordinator.QueueCommittedSettings();
        Tick();
        backend.Send(new KeyData(Key.J, false, false));
        Tick();
        backend.Send(new KeyData(Key.J, true, false));
        Tick();
        Console.WriteLine($"jump: {actions.GetState(game, jump).Value}, buffered: {actions.Buffer.TryConsume(game, press, input.ElapsedTime, out _)}");
        void Tick()
        {
            records.Clear();
            input.Update();
            actions.Advance(records.ToArray(), input.ElapsedTime);
            foreach (InputDeviceInfo info in input.DeviceInfos)
            {
                input.SetRetentionPolicy(info.Id, new InputRetentionPolicy(MaxRecords: 256));
            }
        }
    }

    private sealed class DemoSource : IInputSource
    {
        private readonly DemoDevice _device = new();

        public void Send(InputData data) => _device.Send(data);

        public void Initialize(IInputDeviceRegistry registry)
        {
            registry.RegisterDevice(_device);
            _device.Send(new FocusData(true));
        }

        public void Update()
        {
        }

        public void Shutdown()
        {
        }

        public void Dispose()
        {
        }
    }

    private sealed class DemoDevice : IInputDevice
    {
        private readonly List<InputData> _queue = new();

        public InputDeviceDescriptor Descriptor { get; } = new(InputDeviceKind.Keyboard, "demo keyboard", InputDeviceIdentityKind.Physical);

        public void Send(InputData data) => _queue.Add(data);

        public IReadOnlyList<InputData> DrainEvents()
        {
            InputData[] result = _queue.ToArray();
            _queue.Clear();
            return result;
        }

        public void Dispose()
        {
        }
    }
}
```
