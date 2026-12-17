using System.Text.Json;
using Lumyte.Diagnostics.UI.Automation.Contracts;

namespace Lumyte.Diagnostics.UI.Automation.Client;

/// <summary>A remote lazy query chain evaluated on the game, never by polling client snapshots.</summary>
public sealed class UiRemoteLocator
{
    private readonly UiRemoteLocatorStep[] _steps;
    private readonly string? _videoLabel;

    internal UiRemoteLocator(UiRemotePage page, UiRemoteLocatorStep[] steps, string? videoLabel = null)
    {
        if (steps.Length > 8)
        {
            throw new ArgumentException("At most eight query steps are supported.", nameof(steps));
        }

        _videoLabel = videoLabel;
        Page = page;
        _steps = steps;
    }

    internal UiRemotePage Page { get; }

    private int QueryVersion => _steps.Any(step => step.Role is "datagrid" or "gridrow" or "gridcell" || step.Kind == "column-key") ? 12 : _steps.Any(step => step.Role is "tree" or "treeitem") ? 11 : _steps.Any(step => step.Kind == "item-key") ? 10 : _steps.Any(step => step.Role is "menu" or "menuitem" or "tooltip") ? 9 : _steps.Any(step => step.Role is "tabview" or "tabitem" or "expander") ? 8 : _steps.Any(step => step.Role is "listbox" or "listitem" or "combobox") ? 7 : _steps.Any(step => step.Role is "slider" or "rangeslider") ? 6 : _steps.Any(step => step.Role is "togglebutton" or "checkbox" or "switch" or "radiogroup" or "radiobutton") ? 4 : 1;

    /// <summary>Returns the same query with a safe explicit display label, without changing matching or input.</summary>
    /// <param name="label">Public video text, at most 128 characters; never use a secret here.</param>
    /// <returns>A new locator with unchanged query conditions.</returns>
    public UiRemoteLocator WithVideoLabel(string label)
    {
        VideoAnnotationSession.ValidateLabel(label);
        return new(Page, _steps, label);
    }

    /// <summary>Sets a finite scalar through the server's normal numeric input lease.</summary>
    /// <param name="value">The desired finite value.</param>
    /// <param name="cancellationToken">Cancels this operation.</param>
    /// <returns>The completed operation.</returns>
    public async Task SetValueAsync(double value, CancellationToken cancellationToken = default) => await Page.ExecuteAsync(new(Math.Max(6, QueryVersion), "set-value", _steps, NumericValue: value), cancellationToken, _videoLabel);

    /// <summary>Sets both finite ordered endpoints through one ordinary input.</summary>
    /// <param name="lower">The finite lower value.</param>
    /// <param name="upper">The finite upper value.</param>
    /// <param name="cancellationToken">Cancels this operation.</param>
    /// <returns>The completed operation.</returns>
    public async Task SetRangeAsync(double lower, double upper, CancellationToken cancellationToken = default) => await Page.ExecuteAsync(new(Math.Max(6, QueryVersion), "set-range", _steps, NumericValue: lower, NumericUpper: upper), cancellationToken, _videoLabel);

    /// <summary>Restricts an exact identity query to descendants.</summary>
    /// <param name = "testId">The identity.</param>
    /// <returns>A new locator.</returns>
    public UiRemoteLocator GetByTestId(string testId) => new(Page, [.. _steps, UiRemotePage.Step(testId)]);

    /// <summary>Locates a realized item by its ordinal model key under the actual owner.</summary>
    /// <param name="key">The nonempty ordinal key, at most 256 characters.</param>
    /// <returns>A schema-ten locator; observation does not realize or scroll.</returns>
    public UiRemoteLocator GetByItemKey(string key)
    {
        ArgumentException.ThrowIfNullOrEmpty(key);
        if (key.Length > 256 || _steps.Any(step => step.Kind == "item-key"))
        {
            throw new ArgumentException("An item locator requires one bounded key.", nameof(key));
        }

        return new(Page, [.. _steps, new("item-key", Value: key)]);
    }

    /// <summary>Finds a realized read-only cell under an item-key row.</summary>
    /// <param name="key">The bounded nonempty column identity.</param>
    /// <returns>A schema-twelve lazy cell locator.</returns>
    public UiRemoteLocator GetByColumnKey(string key)
    {
        ArgumentException.ThrowIfNullOrEmpty(key);
        if (key.Length > 256 || !_steps.Any(step => step.Kind == "item-key") || _steps.Any(step => step.Kind == "column-key"))
        {
            throw new ArgumentException("A column locator requires one bounded column key under a row key.", nameof(key));
        }

        return new(Page, [.. _steps, new("column-key", Value: key)]);
    }

    /// <summary>Reveals the owner-scoped item using the normal exclusive input lease.</summary>
    /// <param name="cancellationToken">Cancels before dispatch.</param>
    /// <returns>The completed schema-ten operation.</returns>
    public async Task BringIntoViewAsync(CancellationToken cancellationToken = default) => await Page.ExecuteAsync(new(Math.Max(10, QueryVersion), "bring-item", _steps), cancellationToken, _videoLabel);

    /// <summary>Restricts a role/name query to descendants.</summary>
    /// <param name = "role">A closed wire role accepted by UiRemotePage.GetByRole.</param>
    /// <param name = "name">Optional exact name.</param>
    /// <param name = "includeHidden">Whether hidden elements match.</param>
    /// <returns>A new locator.</returns>
    public UiRemoteLocator GetByRole(string role, string? name = null, bool includeHidden = false) => new(Page, [.. _steps, UiRemotePage.Step(role, name, includeHidden)]);

    /// <summary>Returns one game-side count and frees its result.</summary>
    /// <param name = "cancellationToken">Cancels the operation.</param>
    /// <returns>The exact count.</returns>
    public async Task<int> CountAsync(CancellationToken cancellationToken = default) => JsonSerializer.Deserialize(await Page.ExecuteAsync(new(QueryVersion, "count", _steps), cancellationToken), UiAutomationJsonContext.Default.Int32);

    /// <summary>Submits exactly one logical click with game-side auto-waiting.</summary>
    /// <param name = "position">Optional finite logical offset.</param>
    /// <param name = "cancellationToken">Cancels the operation.</param>
    /// <returns>The completed job.</returns>
    public async Task ClickAsync(UiRemotePoint? position = null, CancellationToken cancellationToken = default) => await Page.ExecuteAsync(new(QueryVersion, "click", _steps, Position: position), cancellationToken, _videoLabel);

    /// <summary>Scrolls signed logical pixels through the exclusive normal wheel path.</summary>
    /// <param name="delta">The finite signed logical-pixel delta.</param>
    /// <param name="cancellationToken">Cancels waiting.</param>
    /// <returns>The completed job.</returns>
    public async Task ScrollAsync(UiRemotePoint delta, CancellationToken cancellationToken = default) => await Page.ExecuteAsync(new(Math.Max(5, QueryVersion), "scroll", _steps, Position: delta), cancellationToken, _videoLabel);

    /// <summary>Focuses with ordinary game-side Tab input.</summary>
    /// <param name = "cancellationToken">Cancels the operation.</param>
    /// <returns>The completed job.</returns>
    public async Task FocusAsync(CancellationToken cancellationToken = default) => await Page.ExecuteAsync(new(QueryVersion, "focus", _steps), cancellationToken, _videoLabel);

    /// <summary>Focuses and sends physical key and modifier input on the game.</summary>
    /// <param name = "key">The canonical Input Key name.</param>
    /// <param name = "modifiers">Up to four distinct canonical UI modifier names.</param>
    /// <param name = "cancellationToken">Cancels the operation.</param>
    /// <returns>The completed job.</returns>
    public async Task PressAsync(string key, IReadOnlyList<string>? modifiers = null, CancellationToken cancellationToken = default) => await Page.ExecuteAsync(new(QueryVersion, "press", _steps, Key: key, Modifiers: modifiers?.ToArray() ?? []), cancellationToken, _videoLabel);

    /// <summary>Fills through the server's exclusive normal editing path.</summary>
    /// <param name="text">The replacement text.</param>
    /// <param name="cancellationToken">Cancels the operation.</param>
    /// <returns>The completed operation result.</returns>
    public async Task FillAsync(string text, CancellationToken cancellationToken = default) => await Page.ExecuteAsync(new(Math.Max(2, QueryVersion), "fill", _steps, Text: text), cancellationToken, _videoLabel);

    /// <summary>Checks committed text through explicit opt-in inspection.</summary>
    /// <param name="text">The expected committed value.</param>
    /// <param name="cancellationToken">Cancels the assertion.</param>
    /// <returns>The completed operation result.</returns>
    public async Task ToHaveValueAsync(string text, CancellationToken cancellationToken = default) => await Page.ExecuteAsync(new(Math.Max(2, QueryVersion), "expect-value", _steps, Text: text), cancellationToken, _videoLabel);

    /// <summary>Checks once through normal server input.</summary>
    /// <param name="cancellationToken">Cancels waiting.</param>
    /// <returns>The completed job.</returns>
    public async Task CheckAsync(CancellationToken cancellationToken = default) => await Page.ExecuteAsync(new(Math.Max(4, QueryVersion), "check", _steps), cancellationToken, _videoLabel);

    /// <summary>Unchecks once through normal server input.</summary>
    /// <param name="cancellationToken">Cancels waiting.</param>
    /// <returns>The completed job.</returns>
    public async Task UncheckAsync(CancellationToken cancellationToken = default) => await Page.ExecuteAsync(new(Math.Max(4, QueryVersion), "uncheck", _steps), cancellationToken, _videoLabel);

    /// <summary>Selects an ordinal group key through normal server pointer input.</summary>
    /// <param name="optionKey">The desired nonempty key.</param>
    /// <param name="cancellationToken">Cancels waiting.</param>
    /// <returns>The completed job.</returns>
    public async Task SelectOptionAsync(string optionKey, CancellationToken cancellationToken = default) => await Page.ExecuteAsync(new(Math.Max(4, QueryVersion), "select-option", _steps, OptionKey: optionKey), cancellationToken, _videoLabel);

    /// <summary>Expands the target idempotently through ordinary input.</summary>
    /// <param name="cancellationToken">Cancels the operation.</param>
    /// <returns>The completed operation.</returns>
    public async Task ExpandAsync(CancellationToken cancellationToken = default) => await Page.ExecuteAsync(new(Math.Max(8, QueryVersion), "expand", _steps), cancellationToken, _videoLabel);

    /// <summary>Collapses the target idempotently through ordinary input.</summary>
    /// <param name="cancellationToken">Cancels the operation.</param>
    /// <returns>The completed operation.</returns>
    public async Task CollapseAsync(CancellationToken cancellationToken = default) => await Page.ExecuteAsync(new(Math.Max(8, QueryVersion), "collapse", _steps), cancellationToken, _videoLabel);

    internal Task<byte[]> AssertAsync(string predicate, int? count, CancellationToken token) => Page.ExecuteAsync(new(QueryVersion, "expect", _steps, Predicate: predicate, Count: count), token, _videoLabel);
}
