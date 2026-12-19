# UI：メニュー（Menu）

保存と印刷のように複数の命令を並べます。

## Playground

`MenuItem` の `key` で各項目を区別します。`width` でメニューの幅を変えられます。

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

## テーマ・スタイルのリファレンス

`ControlSurfaceStyle.MenuKey` をTheme／UiStyleへ登録するか、
`Menu(style: new ControlSurfaceStyle { ... })` で個別に上書きします。

| 項目 | 対応・適用先 |
| --- | --- |
| `Background` | 本体の背景領域の通常色。未登録では透明。 |
| `HoverBackground`・`PressedBackground` | Expander／TabItemの見出しの状態色。 |
| `SelectedBackground` | TabItemの選択状態色。 |
| `DisabledBackground` | 無効状態の面色。 |
| `BorderColor`・`BorderWidth` | 本体の背景領域の内側枠。既定の太さは0。 |
| `CornerRadius` | 本体の背景領域の角丸。 |
| 各プロパティの `Token` 接尾辞 | 型付きトークンでThemeの値を参照。 |

解決順はTheme → UiStyle → 直接のstyle引数です。nullの項目だけを外側から継承します。
色は0〜1、寸法は有限・非負です。値だけを保持し、フォントやGPU資源を所有しません。
Themeを明示しなくても `StandardThemes.Light` の配色と4論理単位の角丸が適用されます。`ModernThemes` も同じ共有トークンを参照します。旧外観は `LegacyThemes` で選択できます。
子のスロットはそのまま上に描画され、独自の不透明な背景はテーマ背景を覆います。
テーマの変更は既存Elementの描画へ反映しますが、余白・入力・内容の配置は変更しません。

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
