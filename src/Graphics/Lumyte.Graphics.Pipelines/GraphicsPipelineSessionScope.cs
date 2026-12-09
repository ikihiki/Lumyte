using Lumyte.Graphics.Abstractions;

namespace Lumyte.Graphics.Pipelines;

/// <summary>Owns isolated retained recording storage within a session's shared budget.</summary>
internal sealed class GraphicsPipelineSessionScope : IDisposable
{
    private readonly GraphicsPipelineSession _session;
    private readonly GraphicsSessionAssets _assets;
    private readonly ArgumentTableSessionCache _tables;
    private bool _closed;

    internal GraphicsPipelineSessionScope(GraphicsPipelineSession session, GraphicsSessionAssets assets)
    {
        _session = session;
        _assets = assets;
        _tables = new(assets.Reserve, assets.Return);
    }

    internal List<IDisposable> Retired { get; } = [];

    /// <summary>Closes admission and releases storage after the caller ends GPU and recorded-command use; failed release is retryable.</summary>
    public void Dispose()
    {
        _session.BeginScopeDisposal();
        try
        {
            Close();
            Release();
        }
        finally
        {
            _session.EndScopeDisposal();
        }
    }

    /// <summary>Admits this owner into its receiving session before any declaration.</summary>
    /// <param name="builder">The session-owned receiving builder.</param>
    internal void Bind(GraphicsPipelineBuilder builder)
    {
        ArgumentNullException.ThrowIfNull(builder);
        ObjectDisposedException.ThrowIf(_closed, this);
        _session.ValidateOpen();
        if (!ReferenceEquals(builder.Session, _session))
        {
            throw new InvalidOperationException("The renderer requires its bound pipeline session.");
        }

        if (!builder.SessionOwned)
        {
            _session.ValidateScopeDisposal();
            return;
        }

        if (ReferenceEquals(builder.SessionScope, this))
        {
            return;
        }

        if (builder.SessionScope is not null || builder.ShaderResourceOwner is not null)
        {
            throw new InvalidOperationException("A recording cannot combine distinct retained ownership scopes.");
        }

        ReleaseRecordings();
        _assets.Begin();
        _tables.Begin();
        builder.SessionScope = this;
        builder.SessionAssets = _assets;
        builder.SessionTables = _tables;
    }

    internal void ValidateSession(GraphicsPipelineSession session)
    {
        ObjectDisposedException.ThrowIf(_closed, this);
        _session.ValidateOpen();
        if (!ReferenceEquals(session, _session))
        {
            throw new InvalidOperationException("The renderer requires its bound pipeline session.");
        }
    }

    internal void Close() => _closed = true;

    internal void Complete()
    {
        _tables.Complete();
        _assets.Complete();
    }

    internal void Release()
    {
        ReleaseRecordings();
        _tables.Dispose();
        _assets.Release();
        if (_closed)
        {
            _session.RemoveScope(this);
        }
    }

    private void ReleaseRecordings()
    {
        while (Retired.Count > 0)
        {
            Retired[^1].Dispose();
            Retired.RemoveAt(Retired.Count - 1);
        }
    }
}
