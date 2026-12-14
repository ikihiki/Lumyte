namespace Lumyte.Graphics.Pipelines;

internal static class GraphicsResidentBudget
{
    private static readonly object _marker = new();

    internal static InvalidOperationException Exceeded()
    {
        var failure = new InvalidOperationException("Session resident byte budget exceeded.");
        failure.Data.Add(_marker, _marker);
        return failure;
    }

    internal static bool IsExceeded(InvalidOperationException failure) => ReferenceEquals(failure.Data[_marker], _marker);
}
