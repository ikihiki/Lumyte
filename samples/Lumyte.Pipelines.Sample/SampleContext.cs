internal sealed class SampleContext(int initial)
{
    internal int Input { get; } = initial;

    internal int Value { get; set; } = initial;

    internal bool Submitted { get; set; }

    internal bool Selected { get; init; }

    internal List<string> Started { get; } = [];

    internal List<int> CallSites { get; } = [];

    internal TaskCompletionSource ExternalEnd { get; } = new(TaskCreationOptions.RunContinuationsAsynchronously);
}
