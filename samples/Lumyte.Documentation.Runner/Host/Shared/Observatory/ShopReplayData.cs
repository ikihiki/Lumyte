namespace Lumyte.Documentation.Examples.Observatory;

/// <summary>Generates only observations reached by the explicit scenario clock.</summary>
public sealed class ShopReplayData
{
    private readonly ShopScenario _source = new();
    private readonly List<ShopSample> _samples = [];

    /// <summary>Gets observations in ascending second order; no future samples are generated.</summary>
    public IReadOnlyList<ShopSample> Samples => _samples.AsReadOnly();

    /// <summary>Reconciles the observed prefix after advancing, seeking or rewinding.</summary>
    /// <param name="position">Finite scenario time.</param>
    public void Update(double position)
    {
        if (!double.IsFinite(position) || position < 0 || position > ShopScenario.Duration)
        {
            throw new ArgumentOutOfRangeException(nameof(position));
        }

        int count = (int)position + 1;
        if (_samples.Count > count)
        {
            _samples.RemoveRange(count, _samples.Count - count);
        }

        while (_samples.Count < count)
        {
            _samples.Add(_source.Sample(_samples.Count));
        }
    }
}
