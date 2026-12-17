namespace Lumyte.UI.Charts;

/// <summary>Selects independent Cartesian axes for chart navigation.</summary>
[Flags]
public enum ChartNavigationAxes
{
    /// <summary>Disables the operation.</summary>
    None = 0,

    /// <summary>Changes only the horizontal range.</summary>
    X = 1,

    /// <summary>Changes only the vertical range.</summary>
    Y = 2,

    /// <summary>Changes both ranges.</summary>
    Both = X | Y,
}
