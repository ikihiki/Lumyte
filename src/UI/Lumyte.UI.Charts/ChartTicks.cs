namespace Lumyte.UI.Charts;

/// <summary>Creates bounded linear ticks without changing the visible data range.</summary>
public static class ChartTicks
{
    /// <summary>Chooses ticks on a 1, 2 or 5 times power-of-ten grid.</summary>
    /// <param name="minimum">The finite minimum.</param>
    /// <param name="maximum">The finite maximum with a positive finite span.</param>
    /// <param name="targetIntervals">The preferred interval count, from one to twenty.</param>
    /// <returns>Finite ascending ticks within the supplied range.</returns>
    public static IReadOnlyList<double> Create(double minimum, double maximum, int targetIntervals = 4)
    {
        _ = new ChartViewport(minimum, maximum, 0, 1);
        ArgumentOutOfRangeException.ThrowIfLessThan(targetIntervals, 1);
        ArgumentOutOfRangeException.ThrowIfGreaterThan(targetIntervals, 20);
        double span = maximum - minimum;
        double raw = span / targetIntervals;
        double power = Math.Pow(10, Math.Floor(Math.Log10(raw)));
        double fraction = raw / power;
        double step = (fraction <= 1 ? 1 : fraction <= 2 ? 2 : fraction <= 5 ? 5 : 10) * power;
        if (!double.IsFinite(step) || step <= 0)
        {
            step = span;
        }

        double remainder = minimum % step;
        double delta = remainder == 0 ? 0 : remainder > 0 ? step - remainder : -remainder;
        double first = minimum + delta;
        var values = new List<double>();
        for (int i = 0; i < 128; i++)
        {
            double value = first + (i * step);
            if (!double.IsFinite(value) || value > maximum || (values.Count > 0 && value <= values[^1]))
            {
                break;
            }

            if (value >= minimum)
            {
                values.Add(value == 0 ? 0 : value);
            }
        }

        return values.Count >= 2 ? values.AsReadOnly() : Array.AsReadOnly(new[] { minimum, maximum });
    }
}
