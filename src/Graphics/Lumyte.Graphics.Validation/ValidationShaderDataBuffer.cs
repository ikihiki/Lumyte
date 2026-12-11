using System.Diagnostics.CodeAnalysis;
using Lumyte.Graphics.Abstractions;
using Lumyte.Graphics.Shared;

namespace Lumyte.Graphics.Validation;

internal sealed class ValidationShaderDataBuffer<T> : ValidationResource<IGraphicsShaderDataBuffer<ValidationArguments<T>>>, IGraphicsShaderDataBuffer<T>, IShaderDataSource, IValidationShaderDependencySource
    where T : struct, IShaderArguments
{
    private readonly ShaderDataLayout _diagnostic;
    private ValidationShaderDependencies _dependencies;

    internal ValidationShaderDataBuffer(ValidationDevice device, IGraphicsShaderDataBuffer<ValidationArguments<T>> raw, ShaderDataLayout diagnostic)
        : base(device, raw, device)
    {
        _diagnostic = diagnostic;
        _dependencies = new(raw.Count, raw.ShaderElementStrideInBytes, T.ReferenceCount == 0);
    }

    public ulong Count
    {
        get
        {
            ValidateAlive();
            return Raw.Count;
        }
    }

    public ulong SizeInBytes
    {
        get
        {
            ValidateAlive();
            return Raw.SizeInBytes;
        }
    }

    public ulong ShaderElementStrideInBytes
    {
        get
        {
            ValidateAlive();
            return Raw.ShaderElementStrideInBytes;
        }
    }

    public MemoryPreference Memory
    {
        get
        {
            ValidateAlive();
            return Raw.Memory;
        }
    }

    public bool IsMapped
    {
        get
        {
            ValidateAlive();
            return Raw.IsMapped;
        }
    }

    public IShaderDataLayout Layout
    {
        get
        {
            ValidateAlive();
            return ((IShaderDataSource)Raw).Layout;
        }
    }

    public object ShaderHandle
    {
        get
        {
            ValidateAlive();
            return ((IShaderDataSource)Raw).ShaderHandle;
        }
    }

    ValidationShaderDependencies IValidationShaderDependencySource.DependencySnapshot
    {
        get
        {
            ValidateAlive();
            return _dependencies;
        }
    }

    public bool TryGetDependencies([NotNullWhen(true)] out IShaderReferenceMetadata? dependencies)
    {
        ValidateAlive();
        _ = _dependencies.References;

        dependencies = _dependencies;
        return true;
    }

    public void CopyFrom(ReadOnlySpan<T> source, ulong elementOffset = 0)
    {
        ValidateAlive();
        if (elementOffset > Count || (ulong)source.Length > Count - elementOffset)
        {
            throw new ArgumentOutOfRangeException(nameof(elementOffset));
        }

        if (!IsMapped || Memory != MemoryPreference.Upload)
        {
            throw new InvalidOperationException("Validation: writes require mapped Upload memory.");
        }

        ulong offset = checked(elementOffset * ShaderElementStrideInBytes);
        ulong length = checked((ulong)source.Length * ShaderElementStrideInBytes);
        if (offset > SizeInBytes || length > SizeInBytes - offset)
        {
            throw new ArgumentOutOfRangeException(nameof(elementOffset));
        }

        if (source.IsEmpty)
        {
            return;
        }

        _ = checked((int)offset);
        _ = checked((int)length);
        using GraphicsValidation.HostWriteLease lease = Device.Tracker.BeginHostWrite(this, offset, length);
        var contexts = new ValidationWriteContext[source.Length];
        var native = new ValidationArguments<T>[source.Length];
        for (int i = 0; i < source.Length; ++i)
        {
            contexts[i] = new(Device, _diagnostic);
            native[i] = new ValidationArguments<T>(in source[i], contexts[i]);
        }

        try
        {
            Raw.CopyFrom(native, elementOffset);
            _dependencies = _dependencies.Replace(elementOffset, contexts.Select(context => (IShaderReferenceMetadata)new ShaderDependencyMetadata(context.References)).ToArray());
        }
        catch
        {
            InvalidateDependencies();
            throw;
        }
    }

    public async ValueTask MapAsync(CancellationToken cancellationToken = default)
    {
        ValidateAlive();
        Device.Tracker.Map(this);
        await Raw.MapAsync(cancellationToken).ConfigureAwait(false);
    }

    public void Unmap()
    {
        ValidateAlive();
        Device.Tracker.ValidateUnmap(this);
        Raw.Unmap();
    }

    public ShaderDataSlice<T> SliceElements(ulong offset, ulong count)
    {
        ValidateAlive();
        return new(this, offset, count);
    }

    internal void PublishDependencies(IShaderReferenceMetadata dependencies)
    {
        ValidateAlive();
        _dependencies = (ValidationShaderDependencies)dependencies;
    }

    internal void InvalidateDependencies() => _dependencies = new(Count, ShaderElementStrideInBytes, T.ReferenceCount == 0);
}
