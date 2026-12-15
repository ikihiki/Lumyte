namespace Lumyte.Graphics.Drawing2D.Tests;

/// <summary>Checks failed graph cleanup remains retryable without repeating successful releases.</summary>
public sealed partial class PreparedDrawingPassesTests
{
    private sealed class Resource(string name, List<string> calls, bool failOnce = false) : IDisposable
    {
        private bool _failed;

        public void Dispose()
        {
            calls.Add(name);
            if (failOnce && !_failed)
            {
                _failed = true;
                throw new InvalidOperationException("Retry cleanup.");
            }
        }
    }
}
