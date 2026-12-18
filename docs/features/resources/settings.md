# 設定を JSON に保存する

[設定画面の第 9 回](../ui/tutorial/launch.md)では、保存先がメモリーなので再起動すると元に戻ります。ここでは「保存」を押したときだけ音量をファイルに書き、次の起動で復元します。デスクトップ用の例で、ブラウザーのローカルストレージではありません。

## 保存前と保存後を分ける

1. 起動時に絶対パスで `PersistedJsonFileSource` を作り、構成とサービスの両方に同じインスタンスを渡します。
2. 音量を編集する間は `BeginEdit()` で作ったコピーだけを更新します。「取り消し」ではそのコピーを捨てます。
3. `SaveAsync` の結果が `Saved` なら保存済みの表示に切り替えます。変更が競合したら最新値を読み直し、書き込み失敗なら編集値を残して再試行できるようにします。

## 実際に書いて読み直す

[開発環境](../../development-environment.md)で次のコマンドを実行します。出力は `80%` です。例は毎回専用の一時ディレクトリを作り、最後に削除します。アプリではユーザーごとに同じパスを使い、起動ごとに削除しません。

```sh
dotnet run --project samples/Lumyte.Documentation.Runner -c Release -- --id features/resources/settings.md#save
```

<!-- lumyte:example id=save lane=integration -->
```csharp
using Lumyte.Settings;
using Lumyte.Documentation.SettingsLesson;
using Microsoft.Extensions.Configuration;
using Microsoft.Extensions.DependencyInjection;

var folder = Directory.CreateTempSubdirectory();
string path = Path.Combine(folder.FullName, "settings.json");
try
{
    await OpenAsync(true);
    await OpenAsync(false);
}
finally
{
    folder.Delete(recursive: true);
}

async Task OpenAsync(bool save)
{
    var source = new PersistedJsonFileSource(path);
    using var configuration = new ConfigurationManager();
    configuration.AddPersistedJsonFile(source);
    var services = new ServiceCollection();
    services.AddSettings(source);
    services.AddPersistedOptions<SoundOptions>("sound")
        .Validate(s => s.Volume is >= 0 and <= 100, "Volume must be between 0 and 100.");
    using var provider = services.BuildServiceProvider();
    provider.GetRequiredService<ISettingsDocument>().ValidateRegisteredSettings();
    var settings = provider.GetRequiredService<IEditableOptions<SoundOptions>>();
    if (save)
    {
        var edit = settings.BeginEdit();
        edit.Value.Volume = 80;
        if (settings.Current.Value.Volume != 50) throw new InvalidOperationException("Uncommitted change.");
        var result = await settings.SaveAsync(edit);
        if (result.Status != SettingsSaveStatus.Saved) throw new InvalidOperationException(result.Status.ToString());
    }
    else
    {
        int volume = settings.Current.Value.Volume;
        if (volume != 80) throw new InvalidOperationException("Volume was not persisted.");
        Console.WriteLine($"{volume}%");
    }
}
```

<!-- lumyte:declarations -->
```csharp
namespace Lumyte.Documentation.SettingsLesson;

internal sealed class SoundOptions
{
    public int Volume { get; set; } = 50;
}
```

範囲外の音量も試しましょう。手元のコピーで `edit.Value.Volume = 80;` の直前に `edit.Value.Volume = 101;` と `var rejected = await settings.SaveAsync(edit);` を順に入れます。`Console.WriteLine(rejected.Status);` で `ValidationFailed` が出ます。理由は `rejected.Errors` に入り、`settings.Current.Value.Volume` は初期値の 50 のままです。同じコピーで音量を 80 に直して保存できます。

## チャレンジ：二つの画面から音量を保存する

元の実行例に戻し、最初の `BeginEdit()` の直後に `var other = settings.BeginEdit();` でもう一つ編集用のコピーを作ります。80 の保存に成功した後で `other.Value.Volume = 20;` とし、`Console.WriteLine((await settings.SaveAsync(other)).Status);` を実行します。二度目の保存結果と、開き直したときの音量を予想してください。

<!-- docs:hint -->

`BaseRevision` は編集開始時の版です。80 の保存後に `other.BaseRevision` と `settings.Revision` を比べます。

<!-- docs:answer -->

`Conflict` と `80%` が出ます。20 は範囲内でも、古い版から始めた編集では上書きできません。利用者に最新の音量を示し、それでも 20 にするなら、新しく `BeginEdit()` してから値を移して保存します。[競合と書き込み失敗のテスト](../../../tests/Core/Lumyte.Settings.Tests/SettingsTests.cs)で再試行の違いを確認できます。

<!-- docs:end -->

## 次の一歩

音量の次は[ジャンプの割り当てを JSON に保存する](../input/settings.md)例で、押下状態と保存する設定の違いを試せます。

デスクトップの通常ビルドを想定し、JSON の型情報はリフレクションから取得しています。AOT やトリミングを使う場合は [UseJsonTypeInfo と形式移行](../../../src/Core/Lumyte.Settings/README.md)を確認してください。保存した値は 100 で割り、[音声プレイヤー](../audio/lessons/gain.md)のゲインに変換できます。
