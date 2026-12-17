# ADR-UI-0046: 日付と時刻を型付きで編集する

- 状態: 採用
- 日付: 2026-12-18
- 基準コミット: `9ff9b9c43`

## 背景

日付や時刻の入力では、編集中の不完全な文字列と保存できる値を分ける必要がある。基準コードの TextBoxElement は文字列とIME状態を扱うが、日付の存在判定や時刻の上下限は扱わない。利用側が不正な文字列をすぐ書き戻すと、入力途中のバッファが失われる。

## 決定

TextBoxElement の入力経路を再利用した専用宣言と実行要素を追加する。入力所有者を一つに保ち、既存の編集とIME処理を置き換えない。

### 利用者の変更前・変更後

変更前は TextBox の文字列通知を利用側で解析し、最後の有効値と編集バッファを管理する必要があった。変更後は DatePickerElement と TimePickerElement が両者を保持し、利用側は型付き通知を保存する。以下は日付側の最小例であり、時刻側は DateOnly と DatePicker を TimeOnly と TimePicker に置き換える。

```csharp
using System;
using Lumyte.UI;
using Lumyte.UI.TextEditing;
using Widget = Lumyte.UI.Compose.Definitions.Widget;
using static Lumyte.UI.TextEditing.Compose;

public static class DateUsage
{
    public static Widget Build(DateOnly? date, IUiTextLayoutProvider layout,
        Action<DateOnly?> setDate, Action<DateOnly?> save)
        => DatePicker(value: date, layoutProvider: UiArgument<IUiTextLayoutProvider?>.Constant(layout),
            min: new DateOnly(2020, 1, 1), max: new DateOnly(2030, 12, 31),
            onChanged: setDate, onCommitted: save);
}
```

setDate の値を保存して次の date に戻し、save で Enter 時の確定を扱う。入力用レイアウトプロバイダーは借用である。

### 契約

日付は yyyy-MM-dd、時刻は HH:mm の固定書式とする。上下矢印は一日または一分を選び、境界を超えない。空文字列は null とする。不正な編集は最後の有効値を変更せず、Enter の初回キー押下は有効値を確定し、Escape は有効値へ戻す。

IsValid はバッファの妥当性、Value は最後の有効値を表す。Escape は編集開始値へのロールバックではない。宣言更新では編集中の状態を取り消して宣言値を適用する。読み取り専用ではキー選択もしない。Min と Max の逆転と範囲外の宣言値は宣言検証で拒否する。

### API 差分

以下は追加する主要宣言の抜粋である。

```diff
namespace Lumyte.UI.TextEditing;
+ public partial class Compose.Definitions.DatePicker : TextBox
+ {
+     public DateOnly? Value { get; set; }
+     public DateOnly Min { get; set; }
+     public DateOnly Max { get; set; }
+     public Action<DateOnly?>? OnChanged { get; set; }
+     public Action<DateOnly?>? OnCommitted { get; set; }
+ }
+ // TimePicker は DateOnly を TimeOnly に置き換えた同形の契約。
```

## 検討した代替案

文字列通知だけで型変換する案では不正バッファの保持と確定操作を利用側ごとに実装する必要がある。独立した入力要素はIMEを重複所有する。既存 TextBox の入力経路を継承し、型付き値と検証だけを専用実行要素に加える。カレンダー選択を必須にする案は Popup の描画と入力スコープまで必要になるため採らず、直接編集と矢印選択に範囲を絞る。

## 結果と影響

利用側の選択処理を減らし、コールバックで状態の所有権を明示する。自動テーマやグローバルサービスは追加しない。実際のカレンダー Popup と時刻一覧 Popup は提供しない。ロケール書式とタイムゾーン変換は対象外とする。TimeOnly は分精度とし、秒・サブ秒を持つ値と境界を宣言検証で拒否する。既定上限は23:59とし、表示だけで精度を失わない。

閏日、時刻の折り返し禁止、無効入力、空値、包含境界、Enter と Escape をテストで確認する。基準ソースは `9ff9b9c43:src/UI/Lumyte.UI.TextEditing/TextBoxElement.cs` の入力と変更通知である。
