# UI：データグリッド（DataGrid）

商品名・価格・在庫を行と列で比較します。

## 基本の使い方

行を押すとその商品の左にチェックが付きます。表示名を変えても列キーはそのまま使えます。

<!-- lumyte:example id=try-data-grid kind=drawing2d -->
```csharp
using Lumyte.Signals;
using Lumyte.UI.Collections;
using static Lumyte.UI.Collections.Compose;
using static Lumyte.UI.Compose;
using static Lumyte.UI.Media.Compose;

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
            (column, _) => Text(value: column.Name, layoutProvider: font)],
        DataGridFactory<string>().Cell()[
            (cell, _) => Text(value: Cell(cell.Row, cell.Column.Key), layoutProvider: font)]
    ]);
```

<!-- lumyte:verify -->
```csharp
if (example.Record().Count == 0)
{
    throw new InvalidOperationException("Expected a visible initial drawing.");
}
```

## バリエーションを試す

[値を棒の長さで比べる](../data-grid.md) — 同じセルのテンプレートに数字の代わりに矩形を置きます。

## 状態とイベント

行を `keySelector`、列を `DataGridColumn.Key` で識別します。`onSelectionChanged` の引数は行のキーです。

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

## 関連項目

[ListBox](list-box.md) ／ [TreeView](tree-view.md) ／ [使い方を組み合わせる](../data-grid.md) ／ [部品一覧](../components.md)

[APIリファレンス](../api.md) · [`Lumyte.UI.Collections` の DataGrid 定義](../../../../src/UI/Lumyte.UI.Collections/Compose.DataGrid.cs)
