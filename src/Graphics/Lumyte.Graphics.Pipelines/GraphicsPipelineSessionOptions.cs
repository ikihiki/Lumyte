namespace Lumyte.Graphics.Pipelines;

/// <summary>Limits declared resident native storage; arbitrary external owners are excluded.</summary>
public sealed record GraphicsPipelineSessionOptions
{
    /// <summary>Gets the positive declared resident byte limit.</summary>
    public long MaxResidentBytes
    {
        get;
        init;
    }

 = 268435456;
}
