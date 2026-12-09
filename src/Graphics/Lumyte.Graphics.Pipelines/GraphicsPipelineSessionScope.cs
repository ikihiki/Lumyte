namespace Lumyte.Graphics.Pipelines;

/// <summary>Owns isolated retained recording storage within a session's shared budget.</summary>
internal sealed class GraphicsPipelineSessionScope : IDisposable
{
    private readonly GraphicsPipelineSession _session;
    private readonly GraphicsRendererStorage _data;
    private bool _closed;

    internal GraphicsPipelineSessionScope(GraphicsPipelineSession session, Action<long> reserve, Action<long> release)
    {
        _session = session;
        _data = new(reserve, release);
    }

    internal List<IDisposable> Retired { get; } = [];

    internal GraphicsRendererStorage Data => _data;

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
        ValidateBinding(builder);
        if (!builder.SessionOwned)
        {
            return;
        }

        if (builder.SessionScopes.Add(this))
        {
            ReleaseRecordings();
            _data.Begin();
        }
    }

    internal void ValidateBinding(GraphicsPipelineBuilder builder)
    {
        ArgumentNullException.ThrowIfNull(builder);
        builder.EnsureBuilding();
        ObjectDisposedException.ThrowIf(_closed, this);
        _session.ValidateOpen();
        if (!ReferenceEquals(builder.Session, _session))
        {
            throw new InvalidOperationException("The renderer requires its bound pipeline session.");
        }

        if (!builder.SessionOwned)
        {
            _session.ValidateScopeDisposal();
        }
    }

    internal void ValidateRetainedCompletion()
    {
        ObjectDisposedException.ThrowIf(_closed, this);
        _session.ValidateOpen();
        _session.ValidateScopeDisposal();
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
        // Dedicated capacities remain owned until explicit reset/disposal.
    }

    internal void Release()
    {
        ReleaseRecordings();
        _data.Release(close: _closed);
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
