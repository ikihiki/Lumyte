using Fallout.Common;

namespace Lumyte.Build;

internal sealed partial class Build
{
    private sealed record UiScenario(string[] Projects, string[] Samples, bool Font, bool SupportsAot);

    private static readonly IReadOnlyDictionary<string, UiScenario> _uiScenarios = new Dictionary<string, UiScenario>(StringComparer.Ordinal)
    {
        ["charts"] = new(["tests/UI/Lumyte.UI.Charts.Tests"], ["features/ui/charts/line-chart.md#first-line", "features/ui/charts/line-chart.md#gaps-and-order", "features/ui/charts/line-chart.md#shared-dashboard"], false, false),
        ["webview"] = new(["tests/UI/Lumyte.UI.WebView.Tests"], ["features/development/cef-helper.md#workflow", "features/ui/webview.md#workflow"], false, false),
        ["media"] = new(["tests/UI/Lumyte.UI.Media.Tests", "tests/UI/Lumyte.UI.Media.Parley.Tests"], ["features/ui/media.md#workflow"], true, false),
        ["layout"] = new(["tests/UI/Lumyte.UI.Tests"], ["features/ui/layout.md#workflow"], false, true),
        ["scroll"] = new(["tests/UI/Lumyte.UI.Tests", "tests/UI/Lumyte.UI.Controls.Tests"], ["features/ui/scroll.md#workflow"], true, true),
        ["menus"] = new(["tests/UI/Lumyte.UI.Controls.Tests", "tests/UI/Lumyte.UI.Windowing.Tests"], ["features/ui/menus.md#workflow"], true, true),
        ["dialogs"] = new(["tests/UI/Lumyte.UI.Controls.Tests", "tests/UI/Lumyte.UI.Windowing.Tests", "tests/UI/Lumyte.UI.Application.Tests"], ["features/ui/dialogs.md#workflow"], true, true),
        ["tabs"] = new(["tests/UI/Lumyte.UI.Controls.Tests", "tests/UI/Lumyte.UI.TextEditing.Tests"], ["features/ui/tabs.md#workflow"], true, true),
        ["collections"] = new(["tests/UI/Lumyte.UI.Collections.Tests"], ["features/ui/collections.md#workflow"], true, true),
        ["virtualization"] = new(["tests/UI/Lumyte.UI.Collections.Tests", "tests/UI/Lumyte.UI.Automation.Tests", "tests/UI/Lumyte.UI.Windowing.Tests", "tests/UI/Lumyte.UI.TextEditing.Tests", "tests/Diagnostics/Lumyte.Diagnostics.UI.Automation.Tests"], ["features/ui/virtualization.md#workflow"], true, true),
        ["datagrid"] = new(["tests/UI/Lumyte.UI.Collections.Tests", "tests/UI/Lumyte.UI.Automation.Tests", "tests/UI/Lumyte.UI.Windowing.Tests", "tests/UI/Lumyte.UI.TextEditing.Tests", "tests/Diagnostics/Lumyte.Diagnostics.UI.Automation.Tests"], ["features/ui/data-grid.md#workflow"], true, true),
        ["treeview"] = new(["tests/UI/Lumyte.UI.Collections.Tests", "tests/UI/Lumyte.UI.Automation.Tests", "tests/UI/Lumyte.UI.Windowing.Tests", "tests/UI/Lumyte.UI.TextEditing.Tests", "tests/Diagnostics/Lumyte.Diagnostics.UI.Automation.Tests"], ["features/ui/tree-view.md#workflow"], true, true),
        ["numeric"] = new(["tests/UI/Lumyte.UI.Controls.Tests", "tests/UI/Lumyte.UI.TextEditing.Tests", "tests/UI/Lumyte.UI.Automation.Tests"], ["features/ui/numeric.md#workflow"], true, true),
        ["controls"] = new(["tests/UI/Lumyte.UI.Controls.Tests"], ["features/ui/controls.md#workflow"], true, true),
        ["application"] = new(["tests/UI/Lumyte.UI.Application.Tests"], ["features/ui/headless.md#workflow"], false, false),
        ["navigation"] = new(["tests/UI/Lumyte.UI.Navigation.Tests"], ["features/ui/navigation.md#workflow"], false, false),
        ["pages"] = new(["tests/UI/Lumyte.UI.Application.Navigation.Tests"], ["features/ui/pages.md#workflow", "features/ui/transitions.md#workflow"], false, false),
    };

    private Target TestUiWebView => definition => definition.DependsOn(Compile).Executes(() => RunUiFeatureAsync("webview"));

    private Target TestUiMedia => definition => definition.DependsOn(Compile).Executes(() => RunUiFeatureAsync("media"));

    private Target TestUiLayout => definition => definition.DependsOn(Compile).Executes(() => RunUiFeatureAsync("layout"));

    private Target TestUiScroll => definition => definition.DependsOn(Compile).Executes(() => RunUiFeatureAsync("scroll"));

    private Target TestUiMenus => definition => definition.DependsOn(Compile).Executes(() => RunUiFeatureAsync("menus"));

    private Target TestUiDialogs => definition => definition.DependsOn(Compile).Executes(() => RunUiFeatureAsync("dialogs"));

    private Target TestUiTabs => definition => definition.DependsOn(Compile).Executes(() => RunUiFeatureAsync("tabs"));

    private Target TestUiCollections => definition => definition.DependsOn(Compile).Executes(() => RunUiFeatureAsync("collections"));

    private Target TestUiVirtualization => definition => definition.DependsOn(Compile).Executes(() => RunUiFeatureAsync("virtualization"));

    private Target TestUiDataGrid => definition => definition.DependsOn(Compile).Executes(() => RunUiFeatureAsync("datagrid"));

    private Target TestUiTreeView => definition => definition.DependsOn(Compile).Executes(() => RunUiFeatureAsync("treeview"));

    private Target TestUiNumeric => definition => definition.DependsOn(Compile).Executes(() => RunUiFeatureAsync("numeric"));

    private Target TestUiControls => definition => definition.DependsOn(Compile).Executes(() => RunUiFeatureAsync("controls"));

    private Target TestUiApplication => definition => definition.DependsOn(Compile).Executes(() => RunUiFeatureAsync("application"));

    private Target TestUiNavigation => definition => definition.DependsOn(Compile).Executes(() => RunUiFeatureAsync("navigation"));

    private Target TestUiPages => definition => definition.DependsOn(Compile).Executes(() => RunUiFeatureAsync("pages"));

    private Target TestUiLayoutAot => definition => definition.Executes(() => RunUiFeatureAsync("layout", aot: true));

    private Target TestUiScrollAot => definition => definition.Executes(() => RunUiFeatureAsync("scroll", aot: true));

    private Target TestUiMenusAot => definition => definition.Executes(() => RunUiFeatureAsync("menus", aot: true));

    private Target TestUiDialogsAot => definition => definition.Executes(() => RunUiFeatureAsync("dialogs", aot: true));

    private Target TestUiTabsAot => definition => definition.Executes(() => RunUiFeatureAsync("tabs", aot: true));

    private Target TestUiCollectionsAot => definition => definition.Executes(() => RunUiFeatureAsync("collections", aot: true));

    private Target TestUiVirtualizationAot => definition => definition.Executes(() => RunUiFeatureAsync("virtualization", aot: true));

    private Target TestUiDataGridAot => definition => definition.Executes(() => RunUiFeatureAsync("datagrid", aot: true));

    private Target TestUiTreeViewAot => definition => definition.Executes(() => RunUiFeatureAsync("treeview", aot: true));

    private Target TestUiNumericAot => definition => definition.Executes(() => RunUiFeatureAsync("numeric", aot: true));

    private Target TestUiControlsAot => definition => definition.Executes(() => RunUiFeatureAsync("controls", aot: true));

    private async Task RunUiFeatureAsync(string feature, bool aot = false)
    {
        UiScenario scenario = _uiScenarios[feature];
        string[] arguments = feature == "charts" ? ["--verify"] : feature == "webview" ? ["--selfcheck"] : scenario.Font ? ["tests/Graphics/Lumyte.Graphics.Text.Parley.Tests/Fonts/DejaVuSans.ttf"] : [];
        if (!aot)
        {
            foreach (string project in scenario.Projects)
            {
                await TestProjectCategoriesAsync(project).ConfigureAwait(false);
            }
        }

        foreach (string sample in scenario.Samples)
        {
            if (aot)
            {
                string executable = await PublishAotSampleAsync(DocumentationRunnerProject, "ui-" + feature + "-aot", "Lumyte.Documentation.Runner", strict: true).ConfigureAwait(false);
                await ToolAsync(executable, ["--id", sample, .. arguments]).ConfigureAwait(false);
            }
            else
            {
                await RunManagedSampleAsync(sample, arguments).ConfigureAwait(false);
            }
        }
    }
}
