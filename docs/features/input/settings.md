# キー設定を JSON で保存・復元する

初期値、編集中の値、保存した値を分けると、キャンセルしても前の割り当てを失いません。

## Playground

「J に編集」→「JSON に保存」→「初期値に戻す」→「読み直す」を順に押します。JSON は見本内のメモリーにのみ保持し、ページを閉じると消えます。

<!-- lumyte:example id=settings kind=signals -->
```csharp
using System.Numerics;
using System.Text.Json;
using Lumyte.Input.Abstractions;
using Lumyte.Input.Actions;
using Lumyte.Input.Settings;

var profile = new ActionProfile([new("jump", ActionValueKind.Button)],
    [new("jump-key", "jump", "game", InputControl.ForKey(Key.Space), Vector2.One)],
    [new("game")], []);
var format = InputSettingsJsonContext.Default.InputActionSettings;
ActionProfile edited = profile;
string? saved = null;
preview.Button("J に編集", () =>
{
    var binding = profile.Bindings[0] with { Control = InputControl.ForKey(Key.J) };
    edited = profile with { Bindings = [binding] };
});
preview.Button("JSON に保存", () =>
{
    InputActionSettings settings = InputSettingsConverter.ToSettings(edited);
    saved = JsonSerializer.Serialize(settings, format);
});
preview.Button("初期値に戻す", () => edited = profile);
preview.Button("読み直す", () =>
{
    if (saved is null) return;
    var restored = JsonSerializer.Deserialize(saved, format)!;
    edited = InputSettingsConverter.BuildProfile(restored);
});
preview.Text("編集中", () => (Key)edited.Bindings[0].Control.Index);
preview.Text("保存状態", () => saved is null ? "未保存" : "JSON あり");
preview.Output(() => saved is null ? [] : [saved]);
```

<!-- lumyte:verify -->
```csharp
preview.Invoke("J に編集");
preview.Invoke("JSON に保存");
preview.Invoke("初期値に戻す");
if (edited.Bindings[0].Control != InputControl.ForKey(Key.Space)) throw new InvalidOperationException("Default");
preview.Invoke("読み直す");
if (edited.Bindings[0].Control != InputControl.ForKey(Key.J)) throw new InvalidOperationException("Restored");
```

## 次の起動でも使うには

1. `AddSettings` と `AddInputSettings` によって保存先と入力設定を登録します。`input-actions` と `input-processing` は別々の設定です。
2. `InputSettingsCoordinator.SaveRebindAsync` で候補を非同期に保存します。競合や失敗のときは確定扱いにしません。
3. 保存成功後、入力管理スレッドで `QueueCommittedSettings()` を呼び、次の入力・アクション更新で反映します。

アプリでのファイル接続は[実際のキー設定保存](README.md#手元での実行と検証)と[設定の保存先](../resources/settings.md)を参照してください。保存するのは定義であり、押しているキー、接続中の機器 ID、入力バッファではありません。

## チャレンジ：保存前に初期値へ戻すと？

<!-- docs:hint -->

リセット後に「J に編集」→「初期値に戻す」→「読み直す」と操作します。

<!-- docs:answer -->

JSON はまだないので Space のままです。編集だけでは保存先を書き換えません。

<!-- docs:end -->

次へ：[入力を記録して再生する](replay.md) ／ [入力の目次](README.md)
