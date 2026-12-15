using Lumyte.UI;
using Lumyte.UI.Collections;
using static Lumyte.UI.Collections.Compose;
using static Lumyte.UI.Compose;

namespace Lumyte.Diagnostics.UI.Automation.Tests;

/// <summary>Grid semantics and input use the real owner runtime through the HTTP client.</summary>
public sealed partial class DataGridWireTests
{
    private static string Key(int value) => value.ToString(System.Globalization.CultureInfo.InvariantCulture);

    private static Lumyte.UI.Compose.Definitions.Widget Header(DataGridColumn<int> column, Lumyte.UI.Collections.Compose.Definitions.DataGrid<int> owner) => SizedBox();

    private static Lumyte.UI.Compose.Definitions.Widget Cell(DataGridCellContext<int> cell, Lumyte.UI.Collections.Compose.Definitions.DataGrid<int> owner) => SizedBox();

    private static Lumyte.UI.Collections.Compose.Definitions.DataGrid<int> CreateGrid(Lumyte.Composition.CompositionTemplate<DataGridCellContext<int>, Lumyte.UI.Collections.Compose.Definitions.DataGrid<int>, Lumyte.UI.Compose.Definitions.Widget> cell) => DataGrid<int>(items: Enumerable.Range(0, 1000).ToArray(), keySelector: Key, columns: new[] { new DataGridColumn<int>("value", "Value", comparer: Comparer<int>.Default) }, height: 100, virtualization: new UiItemVirtualization(20, 1))[
        DataGridFactory<int>().Header()[Header], DataGridFactory<int>().Cell()[cell]];
}
