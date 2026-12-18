# UI：データグリッド（DataGrid）

商品名・価格・在庫を行と列で比較します。

## 列の配置

`columns` で列の順序と幅を指定します。

<!-- lumyte:example id=look-data-grid kind=drawing2d -->
```csharp
using Lumyte.UI;
using Lumyte.UI.Collections;
using static Lumyte.UI.Compose;

var columns = new[] {
    new DataGridColumn<string>("name", "商品名", 116),
    new DataGridColumn<string>("price", "価格", 86),
    new DataGridColumn<string>("stock", "在庫", 70)
};
string Cell(string item, string key) => key switch {
    "price" => item == "ノート" ? "300 円" : "120 円",
    "stock" => item == "ノート" ? "12 冊" : "8 本",
    _ => item
};

return UiPreview.WithLabels((light, dark) =>
    DataGrid<string>(items: new[] { "ノート", "鉛筆" }, keySelector: item => item,
        columns: columns, selectedKey: "ノート", width: 272, height: 120, with: [Align.Center()])[
        DataGridFactory<string>().Header()[
            (column, _) => Lumyte.UI.Media.UiTextContext.Provide(dark, Text(value: column.Name))],
        DataGridFactory<string>().Cell()[
            (cell, table) => Lumyte.UI.Media.UiTextContext.Provide(dark, Text(value: (cell.ColumnIndex == 0 && cell.RowKey == table.SelectedKey ? "> " : "")
                + Cell(cell.Row, cell.Column.Key)))]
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

`headerHeight` で見出し行の高さを変えられます。

## テーマ・スタイルのリファレンス

`DataGridStyle.ThemeKey` をThemeまたはUiStyleへ登録できます。個別指定は `style: new DataGridStyle { ... }` です。nullのプロパティは継承し、部品の `style:` が最後に重なります。

| プロパティ | 型・制約 | 未指定時の標準解決値 | 役割・適用先 |
| --- | --- | --- | --- |
| `HeaderBackground` | `SRgba<float>?`、各成分0〜1 | `Colors.DisabledSurface` | ヘッダーの標準背景色 |
| `HeaderBackgroundToken` | `ThemeToken<SRgba<float>>?` | `null`（参照指定なし） | `HeaderBackground` を供給する参照。解決後は同じ制約を適用 |
| `CellBackground` | `SRgba<float>?`、各成分0〜1 | `Colors.Surface` | セルの標準背景色 |
| `CellBackgroundToken` | `ThemeToken<SRgba<float>>?` | `null`（参照指定なし） | `CellBackground` を供給する参照。解決後は同じ制約を適用 |
| `SelectedBackground` | `SRgba<float>?`、各成分0〜1 | `PrimaryのRGB・α0.2` | 選択時の背景色 |
| `SelectedBackgroundToken` | `ThemeToken<SRgba<float>>?` | `null`（参照指定なし） | `SelectedBackground` を供給する参照。解決後は同じ制約を適用 |
| `DisabledBackground` | `SRgba<float>?`、各成分0〜1 | `Colors.DisabledSurface` | 無効時の背景色 |
| `DisabledBackgroundToken` | `ThemeToken<SRgba<float>>?` | `null`（参照指定なし） | `DisabledBackground` を供給する参照。解決後は同じ制約を適用 |

ヘッダーとセルの標準背景へ適用します。利用者テンプレートはその上に描画され、独自の不透明背景があれば標準背景を覆います。列幅・行高・ソートはテーマとは独立です。

[テーマの定義と優先順位](../styling/theme.md) ／ [部品別対応一覧](../styling/reference.md)

表の値は未指定のまま解決した場合のフォールバックです。Styleオブジェクトの初期値は各項目とも `null`（継承）で、明示した0・透明色は継承ではありません。部品Styleはテーマ → 外側Style → 内側Style → 個別指定の順に重ねます。

同じ項目の固定値とToken参照を同じStyleへ指定した場合は固定値が優先されます。内側Styleの参照は外側の固定値を置き換えます。[トークンの定義と解決](../styling/theme.md#型付きテーマトークン)を参照してください。

## 主なプロパティ

| 引数 | 既定値 | 役割 |
| --- | --- | --- |
| `items` | 空 | 行 |
| `columns` | 空 | 列定義 |
| `selectedKey` | null | 選択中の行 |

## キーボードとアクセシビリティ

矢印でセルを移動し、Home / End で端の列へ移動します。単位は数値の横に添えます。

## 注意点

並べ替えには列の比較関数も必要です。長い一覧では行高と仮想化設定を合わせます。

## 関連部品

[選択した商品に印を付ける](../data-grid.md#example-try-data-grid) ／ [ListBox](list-box.md) ／ [TreeView](tree-view.md) ／ [使い方を組み合わせる](../data-grid.md) ／ [部品一覧](../components.md)

[APIリファレンス](../api.md) · [`Lumyte.UI.Collections` の DataGrid 定義](../../../../src/UI/Lumyte.UI.Collections/Compose.DataGrid.cs)

<!-- docs:guide-examples -->

## 選択した商品に印を付ける

行を押すとその商品の左にチェックが付きます。表示名を変えても列キーはそのまま使えます。

<!-- lumyte:example id=try-data-grid kind=drawing2d -->
```csharp
using Lumyte.UI;
using Lumyte.Signals;
using Lumyte.UI.Collections;
using static Lumyte.UI.Compose;

var selected = Signal.Create<string?>(null);
var columns = new[] {
    new DataGridColumn<string>("name", "商品名", 128),
    new DataGridColumn<string>("price", "価格", 90),
    new DataGridColumn<string>("stock", "在庫", 78)
};
string Cell(string item, string key) => key switch {
    "price" => item == "ノート" ? "300 円" : "120 円",
    "stock" => item == "ノート" ? "12 冊" : "8 本",
    _ => (selected.Value == item ? "✓ " : "  ") + item
};

return UiPreview.WithText(font =>
    DataGrid<string>(items: new[] { "ノート", "鉛筆" }, keySelector: name => name,
        columns: columns, height: 144, selectedKey: selected.Value,
        onSelectionChanged: key => selected.Value = key)[
        DataGridFactory<string>().Header()[
            (column, _) => Text(value: column.Name)],
        DataGridFactory<string>().Cell()[
            (cell, _) => Text(value: Cell(cell.Row, cell.Column.Key))]
    ]);
```

<!-- lumyte:verify -->
```csharp
if (example.Record().Count == 0)
{
    throw new InvalidOperationException("Expected a visible initial drawing.");
}
```

[値を棒の長さで比べる](../data-grid.md) — 同じセルのテンプレートに数字の代わりに矩形を置きます。

行を `keySelector`、列を `DataGridColumn.Key` で識別します。`onSelectionChanged` の引数は行のキーです。
