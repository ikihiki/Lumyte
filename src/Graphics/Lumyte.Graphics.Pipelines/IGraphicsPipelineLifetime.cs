namespace Lumyte.Graphics.Pipelines;

/// <summary>Retains and validates external ownership until a compiled plan is released after GPU completion.</summary>
public interface IGraphicsPipelineLifetime : IDisposable
{
    /// <summary>Rejects expired ownership before recording commands.</summary>
    void Validate();
}
