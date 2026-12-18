# UI：メニュー（Menu）

保存と印刷のように複数の命令を並べます。

## 項目

`MenuItem` の `key` で各項目を区別します。

<!-- lumyte:example id=look-menu kind=drawing2d -->
```csharp
using Lumyte.UI;
using static Lumyte.UI.Compose;

return UiPreview.WithLabels((light, dark) =>
    Menu(with: [Align.Center()])[
        MenuItem(key: "save")[Lumyte.UI.Media.UiTextContext.Provide(dark, Text(value: "保存", height: 32))],
        MenuItem(key: "print")[Lumyte.UI.Media.UiTextContext.Provide(dark, Text(value: "印刷", height: 32))]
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

## テーマ・スタイルのリファレンス

この部品自身に登録できる専用Styleプロパティはありません。

| 項目 | 対応・適用先 |
| --- | --- |
| テーマ経由の設定 | 枠組み本体の専用ThemeKeyなし。 |
| 継承と適用範囲 | 同一Surface上の子が参照するTheme／Styleは継承されますが、本体の装飾を一括変更する登録はありません。 |
| 個別指定・制限 | 各MenuItemの宣言で外観を指定します。そこに配置した標準ButtonはButtonStyle、Textは文字設定をそれぞれ参照します。 |

[テーマとStyleの解決順序](../styling/theme.md) ／ [文字設定の詳細](../styling/typography.md)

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

var result = Signal.Create("操作を選択");

return UiPreview.WithText(font =>
    Stack(spacing: 12, with: [Padding.All(16)])[
        Menu()[
            MenuItem(key: "save", onInvoke: () => result.Value = "保存しました")[
                Text(value: "保存", height: 32)],
            MenuItem(key: "print", onInvoke: () => result.Value = "印刷の準備")[
                Text(value: "印刷", height: 32)]],
        Text(value: result.Value)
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
