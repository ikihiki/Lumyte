namespace Lumyte.Graphics.RenderGraph.Tests;

/// <summary>Verifies deferred preparation and ownership when extension configurations are built.</summary>
public sealed partial class RenderGraphExtensionsBuilderTests
{
    private sealed class FirstState;

    private sealed class SecondState;

    private sealed class ThirdState;

    private sealed class Owner(string name, List<string> releases, Exception? failOnce = null) : IDisposable
    {
        private bool _failed;

        public void Dispose()
        {
            releases.Add(name);
            if (failOnce is { } failure && !_failed)
            {
                _failed = true;
                throw failure;
            }
        }
    }
}
