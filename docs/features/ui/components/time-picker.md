# TimePicker

nullable な `TimeOnly` を `HH:mm` の固定書式で直接編集する TextBox 派生コントロール。上下矢印で一分ずつ選択する。24時間表記を使い、深夜を跨いだ折り返しはしない。時刻一覧 Popup とカレンダー Popup は提供しない。秒・サブ秒を持つ Value、Min、Max は宣言検証で拒否し、暗黙に切り捨てない。

## 使用例

入力用プロバイダーはホストから借用し、このコントロールから破棄しない。以下は状態更新と確定処理も引数で受け取る完全なファクトリ例である。

```csharp
using System;
using Lumyte.UI;
using Lumyte.UI.TextEditing;
using Widget = Lumyte.UI.Widget;
using static Lumyte.UI.TextEditing.Compose;

public static class TimePickerExample
{
    public static Widget Build(
        TimeOnly? value,
        IUiTextLayoutProvider layoutProvider,
        Action<TimeOnly?> setValue,
        Action<TimeOnly?> commitValue)
    {
        return UiEditorTextContext.Provide(layoutProvider, TimePicker(
            width: 200, height: 32,
            value: value,
            min: new TimeOnly(9, 0),
            max: new TimeOnly(18, 0),
            onChanged: setValue,
            onCommitted: commitValue));
    }
}
```

例えば初期値を `new TimeOnly(10, 30)` とし、`setValue` の値を保存して次の宣言の `value` に戻す。`commitValue` は Enter 時の保存処理などに使う。描画と文字位置指定には継承環境の `UiEditorTextContext.Font` が必要である。通常はホストが提供し、この低レベル例では `UiEditorTextContext.Provide` で明示する。書体とサイズは継承した `TextStyle` を使う。

## プロパティ

- `Value` は最後の有効値。null は空欄を表す。
- `Min` と `Max` は包含境界で、既定は `00:00` と `23:59`。逆転した境界と範囲外の非null宣言値は例外になる。
- `IsReadOnly` とサイズは TextBox から継承する。継承した `Text` ではなく `Value` で宣言する。
- 実行要素 `TimePickerElement` の `Value` と `IsValid` で、最後の有効値と現在の編集バッファの妥当性を読める。

## イベント

`OnChanged` は有効な直接編集、空欄化、上下キー選択を通知する。不正入力は値通知をせず、バッファに残す。`OnCommitted` は Enter 時にバッファが有効な場合だけ呼ぶ。継承した `OnTextChanged` は生の文字列を観測するためのもので、型付きの状態保存には `OnChanged` を使う。

## キーボード

上下矢印は修飾キーなしで一分進める／戻す。上下限を超える操作は値を変えない。null からは Min を起点に増減するため、上矢印は Min の一分後、下矢印は通常変更なしとなる。Enter の初回キー押下は有効なバッファを整形して確定する。キーリピートでは再確定しない。Escape は直前の編集開始値ではなく、最後の有効値へ戻す。文字選択とポインター操作は TextBox の入力経路を使う。

## 制約

不正書式、存在しない値、範囲外の入力は `IsValid == false` となり、最後の有効値を保持する。空文字列は有効な null である。宣言更新では編集中の状態を取り消し、宣言値へ戻すため、不正なバッファを維持したい間は無関係な再宣言に注意する。

読み取り専用と IME 変換中は型付きキー操作をしない。ロケール書式、タイムゾーン変換、日付時刻の結合は提供しない。

## 関連

[Autocomplete](autocomplete.md)、[DatePicker](date-picker.md)。

## ソース

- `src/UI/Lumyte.UI.TextEditing/Compose.TimePicker.cs`
- `src/UI/Lumyte.UI.TextEditing/TimePickerElement.cs`
- `tests/UI/Lumyte.UI.TextEditing.Tests/Cpu/DateTimePickerTests.cs`
