# UI：メニュー（Menu）

保存と印刷のように複数の命令を並べます。

## 項目

`MenuItem` の `key` で各項目を区別します。

<!-- lumyte:example id=look-menu kind=drawing2d -->
```csharp
using Lumyte.UI;
using static Lumyte.UI.Compose;
using static Lumyte.UI.Controls.Compose;
using static Lumyte.UI.Media.Compose;

return UiPreview.WithLabels((light, dark) =>
    Menu(with: [Align.Center()])[
        MenuItem(key: "save")[Text(value: "保存", height: 32, layoutProvider: dark)],
        MenuItem(key: "print")[Text(value: "印刷", height: 32, layoutProvider: dark)]
    ]);
```

<!-- lumyte:verify -->
```csharp
if (example.Record().Count == 0)
{
    throw new InvalidOperationException("Expected a visible control.");
}
```

## Playground

`width` でメニューの幅を変えられます。

## 主なプロパティ

| 引数 | 既定値 | 役割 |
| --- | --- | --- |
| `popupHost` | null | サブメニューを開くホスト |
| `isEnabled` | true | 入力の可否 |

## キーボードとアクセシビリティ

上下の矢印や Home / End で項目を移動します。動作を表す短い名前を使います。

## 注意点

サブメニューを開く場合だけでなく、外をクリックしたときの終了も実アプリで確認します。

## 関連部品

[保存と印刷の結果を切り替える](../menus.md#example-try-menu) ／ [MenuItem](menu-item.md) ／ [Tooltip](tooltip.md) ／ [Popup](popup.md) ／ [使い方を組み合わせる](../menus.md) ／ [部品一覧](../components.md)

[APIリファレンス](../api.md) · [`Lumyte.UI.Controls` の Menu 定義](../../../../src/UI/Lumyte.UI.Controls/Compose.Menu.cs)

<!-- docs:guide-examples -->

## 保存と印刷の結果を切り替える

常時表示のメニューです。保存先や印刷機には接続せず、選んだ動作を表示します。

<!-- lumyte:example id=try-menu kind=drawing2d -->
```csharp
using Lumyte.Signals;
using Lumyte.UI;
using static Lumyte.UI.Compose;
using static Lumyte.UI.Controls.Compose;
using static Lumyte.UI.Media.Compose;

var result = Signal.Create("操作を選択");

return UiPreview.WithText(font =>
    Stack(spacing: 12, with: [Padding.All(16)])[
        Menu()[
            MenuItem(key: "save", onInvoke: () => result.Value = "保存しました")[
                Text(value: "保存", height: 32, layoutProvider: font)],
            MenuItem(key: "print", onInvoke: () => result.Value = "印刷の準備")[
                Text(value: "印刷", height: 32, layoutProvider: font)]],
        Text(value: result.Value, layoutProvider: font)
    ]);
```

<!-- lumyte:verify -->
```csharp
if (example.Record().Count == 0)
{
    throw new InvalidOperationException("Expected a visible initial drawing.");
}
```

[コマンドの結果を色で示す](../menus.md) — 選択された操作を文字列ではなく矩形に反映します。

操作は各 MenuItem の `onInvoke` に置きます。チェック項目では `isCheckable` と `onChanged` を組み合わせます。
