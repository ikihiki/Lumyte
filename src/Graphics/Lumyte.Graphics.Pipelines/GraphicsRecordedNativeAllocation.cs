namespace Lumyte.Graphics.Pipelines;

/// <summary>Retains one freshly prepared native resource and its budget until retryable recording retirement.</summary>
internal sealed class GraphicsRecordedNativeAllocation(IDisposable budget) : IDisposable
{
    internal IDisposable? Value { get; set; }

    public void Dispose()
    {
        Value?.Dispose();
        Value = null;
        budget.Dispose();
    }
}
