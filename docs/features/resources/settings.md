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

## 次の一歩

デスクトップの通常ビルドを想定し、JSON の型情報はリフレクションから取得しています。AOT やトリミングを使う場合は [UseJsonTypeInfo と形式移行](../../../src/Core/Lumyte.Settings/README.md)を確認してください。保存した値は 100 で割り、[音声プレイヤー](../audio/browser.md)のゲインに変換できます。
