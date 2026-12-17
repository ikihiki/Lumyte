namespace Lumyte.Diagnostics.UI.Automation.Client;

/// <summary>Selects optional operator-side video annotations; no application pixels or inputs are changed.</summary>
[Flags]
public enum UiVideoAnnotationFeatures
{
    /// <summary>No automatic annotation.</summary>
    None = 0,

    /// <summary>Safe action names and their actual results.</summary>
    ActionText = 1,

    /// <summary>Safe verification names and outcomes.</summary>
    AssertionText = 2,

    /// <summary>Execution bounds only when matched to actual drawing metadata.</summary>
    TargetOutline = 4,

    /// <summary>Actual pointer down position, never a guessed target center.</summary>
    ClickIndicator = 8,

    /// <summary>Observed pointer position, pressed state, and a bounded drag trail.</summary>
    PointerTrail = 16,
}
