namespace Lumyte.Build;

internal sealed partial class Build
{
    private sealed record UiScenario(string[] Projects, string[] Samples, bool Font, bool SupportsAot);

    private static readonly IReadOnlyDictionary<string, UiScenario> _uiScenarios = new Dictionary<string, UiScenario>(StringComparer.Ordinal)
    {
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

    private void ValidateUiFeature()
    {
        if (Feature is null || !_uiScenarios.TryGetValue(Feature, out UiScenario? scenario))
        {
            throw new ArgumentException("--suite ui requires a valid --feature: " + string.Join(", ", _uiScenarios.Keys));
        }

        if (Aot && !scenario.SupportsAot)
        {
            throw new ArgumentException("The selected UI feature does not have an AOT scenario.");
        }
    }

    private async Task RunUiFeatureAsync()
    {
        UiScenario scenario = _uiScenarios[Feature!];
        string[] arguments = Feature == "webview" ? ["--selfcheck"] : scenario.Font ? ["tests/Graphics/Lumyte.Graphics.Text.Parley.Tests/Fonts/DejaVuSans.ttf"] : [];
        if (!Aot)
        {
            foreach (string project in scenario.Projects)
            {
                await DotNetAsync("test", project, "-c", Configuration, "--no-build", "--no-restore").ConfigureAwait(false);
            }
        }

        foreach (string sample in scenario.Samples)
        {
            if (Aot)
            {
                string executable = await PublishAotSampleAsync(DocumentationRunnerProject, "ui-" + Feature + "-aot", "Lumyte.Documentation.Runner", strict: true).ConfigureAwait(false);
                await ToolAsync(executable, ["--id", sample, .. arguments]).ConfigureAwait(false);
            }
            else
            {
                await RunManagedSampleAsync(sample, arguments).ConfigureAwait(false);
            }
        }
    }
}
