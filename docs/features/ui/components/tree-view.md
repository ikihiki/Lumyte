# UI：ツリービュー（TreeView）

項目の親子関係と開閉状態を示します。

## 階層

`childrenSelector` で子項目を指定します。

<!-- lumyte:example id=try-tree-view kind=drawing2d -->
```csharp
using Lumyte.UI;
using Lumyte.UI.Collections;
using static Lumyte.UI.Compose;

return UiPreview.WithText(font =>
    TreeView<string>(roots: new[] { "資料" }, keySelector: item => item,
        hasChildren: item => item == "資料",
        childrenSelector: _ => new[] { "見積書.pdf", "請求書.pdf" }, height: 144)[
        TreeViewFactory<string>().Item()[
            (item, _) => Text(value: item, height: 36)]
    ]);
```

<!-- lumyte:verify -->
```csharp
if (example.Record().Count == 0)
{
    throw new InvalidOperationException("Expected a visible initial drawing.");
}
```

## Playground

`indentation` で子の字下げ幅を変えられます。

左の開閉マークを押すと、展開中の項目が `expandedKeys` に反映されます。

## 見本の補足

「資料」の左の開閉部分を押します。子のファイルを隠してから、もう一度開いてください。

[親子関係なしで選ぶ](../components/list-box.md) — 階層が一段だけなら一覧の方が操作は少なくなります。

## 状態とイベント

`hasChildren` で展開できる行を示し、展開時に `childrenSelector` で中身を渡します。

## テーマ・スタイルのリファレンス

`CollectionItemStyle.ThemeKey` をThemeまたはUiStyleへ登録できます。個別指定は `itemStyle: new CollectionItemStyle { ... }` です。nullのプロパティは継承し、部品の `itemStyle:` が最後に重なります。

| プロパティ | 型・制約 | 未指定時の標準解決値 | 役割・適用先 |
| --- | --- | --- | --- |
| `GlyphColor` | `SRgba<float>?`、各成分0〜1 | `Colors.OnSurface` | 展開記号の色 |
| `GlyphColorToken` | `ThemeToken<SRgba<float>>?` | `null`（参照指定なし） | `GlyphColor` を供給する参照。解決後は同じ制約を適用 |
| `DisabledGlyphColor` | `SRgba<float>?`、各成分0〜1 | `Colors.OnDisabledSurface` | 無効時の展開記号の色 |
| `DisabledGlyphColorToken` | `ThemeToken<SRgba<float>>?` | `null`（参照指定なし） | `DisabledGlyphColor` を供給する参照。解決後は同じ制約を適用 |
| `Background` | `SRgba<float>?`、各成分0〜1 | `PrimaryのRGB・α0（透明）` | 標準背景の色 |
| `BackgroundToken` | `ThemeToken<SRgba<float>>?` | `null`（参照指定なし） | `Background` を供給する参照。解決後は同じ制約を適用 |
| `SelectedBackground` | `SRgba<float>?`、各成分0〜1 | `PrimaryのRGB・α0.2` | 選択時の背景色 |
| `SelectedBackgroundToken` | `ThemeToken<SRgba<float>>?` | `null`（参照指定なし） | `SelectedBackground` を供給する参照。解決後は同じ制約を適用 |
| `HoverBackground` | `SRgba<float>?`、各成分0〜1 | `PrimaryのRGB・α0.1` | ホバー時の背景色 |
| `HoverBackgroundToken` | `ThemeToken<SRgba<float>>?` | `null`（参照指定なし） | `HoverBackground` を供給する参照。解決後は同じ制約を適用 |
| `DisabledBackground` | `SRgba<float>?`、各成分0〜1 | `PrimaryのRGB・α0（透明）` | 無効時の背景色 |
| `DisabledBackgroundToken` | `ThemeToken<SRgba<float>>?` | `null`（参照指定なし） | `DisabledBackground` を供給する参照。解決後は同じ制約を適用 |

ListBoxとTreeViewの標準項目背景・TreeViewの展開記号に適用します。DataGridの内部行はこの背景を描かずDataGridStyleを使います。利用者のitemTemplate自体は変更しません。

[テーマの定義](../styling/theme.md)

表の値は未指定のまま解決した場合のフォールバックです。Styleオブジェクトの初期値は各項目とも `null`（継承）で、明示した0・透明色は継承ではありません。部品Styleはテーマ → 外側Style → 内側Style → 個別指定の順に重ねます。

同じ項目の固定値とToken参照を同じStyleへ指定した場合は固定値が優先されます。内側Styleの参照は外側の固定値を置き換えます。[トークンの定義と解決](../styling/theme.md#型付きテーマトークン)を参照してください。

## 主なプロパティ

| 引数 | 既定値 | 役割 |
| --- | --- | --- |
| `roots` | 空 | 親項目 |
| `expandedKeys` | 空 | 開いている行 |
| `indentation` | 16 | 階層ごとの字下げ |

## キーボードとアクセシビリティ

開閉部分と行選択は別操作です。親を閉じたとき、子がフォーカス対象に残らないことを確認します。

## 注意点

同じ名前のファイルがあるなら、ファイル名ではなくフルパスなどをキーにします。

## 関連部品

[ListBox](list-box.md) ／ [DataGrid](data-grid.md) ／ [使い方を組み合わせる](../tree-view.md) ／ [部品一覧](../components.md)

[APIリファレンス](../api.md) · [`Lumyte.UI.Collections` の TreeView 定義](../../../../src/UI/Lumyte.UI.Collections/Compose.TreeView.cs)
