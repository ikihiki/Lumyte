namespace Lumyte.Diagnostics.UI.Automation.Client;

/// <summary>An observed transition of the single annotated pointer, not an input command.</summary>
public enum UiVideoPointerPhase
{
    /// <summary>Movement, preserving the current pressed state.</summary>
    Move,

    /// <summary>The pointer was pressed.</summary>
    Down,

    /// <summary>The pointer was released.</summary>
    Up,

    /// <summary>The pointer series was canceled; discard its geometry.</summary>
    Cancel,
}
