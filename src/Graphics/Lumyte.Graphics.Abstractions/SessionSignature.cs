using System.Buffers.Binary;
using System.Runtime.CompilerServices;
using System.Security.Cryptography;

[assembly: InternalsVisibleTo("Lumyte.Graphics.Tests")]
[assembly: InternalsVisibleTo("Lumyte.Graphics.Tests.Gpu")]
[assembly: InternalsVisibleTo("Lumyte.Graphics.Tests.Integration")]
[assembly: InternalsVisibleTo("Lumyte.Graphics.Drawing2D.RenderGraph")]
[assembly: InternalsVisibleTo("Lumyte.Graphics.ImageEffects")]

namespace Lumyte.Graphics.Abstractions;

// Retained matching data only: never box this value in an object-keyed container.
internal readonly record struct SessionSignature(ulong Low, ulong High);

// Canonical, typed, length-delimited input. Only the 128-bit result is retained.
internal sealed class SessionSignatureBuilder : IDisposable
{
    private static readonly ConditionalWeakTable<object, ReferenceIdentity> _identities = new();
    private static readonly object _identityGate = new();
    private static ulong _nextIdentity;
    private readonly IncrementalHash _hash = IncrementalHash.CreateHash(HashAlgorithmName.SHA256);

    internal SessionSignatureBuilder(string domain)
    {
        Add(domain);
    }

    public void Dispose() => _hash.Dispose();

    internal void Add(bool value) => Number(1, value ? 1UL : 0UL);

    internal void Add(int value) => Number(2, unchecked((ulong)(long)value));

    internal void Add(uint value) => Number(3, value);

    internal void Add(long value) => Number(4, unchecked((ulong)value));

    internal void Add(ulong value) => Number(5, value);

    internal void Add(float value) => Number(6, BitConverter.SingleToUInt32Bits(value));

    internal void Add(double value) => Number(7, BitConverter.DoubleToUInt64Bits(value));

    internal void Add(SessionSignature value)
    {
        Number(8, value.Low);
        Number(9, value.High);
    }

    internal void Add(string? value)
    {
        // UTF-16 code units preserve every .NET string, including isolated surrogates.
        Number(10, value is null ? ulong.MaxValue : (ulong)value.Length);
        if (value is null)
        {
            return;
        }

        Span<byte> scratch = stackalloc byte[256];
        for (int offset = 0; offset < value.Length;)
        {
            int count = Math.Min(scratch.Length / 2, value.Length - offset);
            for (int index = 0; index < count; index++)
            {
                BinaryPrimitives.WriteUInt16LittleEndian(scratch.Slice(index * 2, 2), value[offset + index]);
            }

            _hash.AppendData(scratch[..(count * 2)]);
            offset += count;
        }
    }

    internal void AddReference(object? value)
    {
        ulong identity = 0;
        if (value is not null)
        {
            lock (_identityGate)
            {
                if (!_identities.TryGetValue(value, out ReferenceIdentity? issued))
                {
                    ulong next = checked(_nextIdentity + 1);
                    issued = new(next);
                    _nextIdentity = next;
                    _identities.Add(value, issued);
                }

                identity = issued.Value;
            }
        }

        Number(11, identity);
    }

    internal void Add(ArgumentTableBindingLimits limits)
    {
        Add("argument-limits/v2");
        Add(limits.TextureSlots);
        Add(limits.SamplerSlots);
        Add(limits.BufferSlots);
        Add(limits.DirectSlotBindings);
        Add(limits.MinimumTextureBindings);
        Add(limits.MinimumSamplerBindings);
        Add(limits.TexturesPerDraw);
        Add(limits.SamplersPerDraw);
        Add(limits.BuffersPerDraw);
        Add(limits.CombinedBindings);
        Add(limits.ReservedBindings);
        Add(limits.TextureBindingWeight);
        Add(limits.SamplerBindingWeight);
        Add(limits.UsesBufferDeviceAddresses);
        Add(limits.BufferBindingWeight);
        Add(limits.ColorAttachmentBindingWeight);
        Add(limits.MaximumBufferRangeBytes);
        Add(limits.BufferRangeSizeAlignment);
        Add(limits.BufferRangeAlignment);
    }

    internal void Add(TextureDesc value)
    {
        Add("texture/v1");
        Add(value.Width);
        Add(value.Height);
        Add((long)value.Format);
        Add((long)value.Usage);
        Add(value.MipLevels);
        Add(value.ArrayLayers);
    }

    internal void Add(TextureViewDesc value)
    {
        Add("texture-view/v1");
        Add((long)value.Dimension);
        Add(value.BaseMipLevel);
        Add(value.MipLevelCount.HasValue);
        Add(value.MipLevelCount.GetValueOrDefault());
        Add(value.BaseArrayLayer);
        Add(value.ArrayLayerCount.HasValue);
        Add(value.ArrayLayerCount.GetValueOrDefault());
    }

    internal void Add(SamplerDesc value)
    {
        Add("sampler/v1");
        Add((long)value.MinFilter);
        Add((long)value.MagFilter);
        Add((long)value.MipmapFilter);
        Add((long)value.AddressU);
        Add((long)value.AddressV);
        Add((long)value.AddressW);
        Add(value.LodMinClamp == 0 ? 0f : value.LodMinClamp);
        Add(value.LodMaxClamp == 0 ? 0f : value.LodMaxClamp);
        Add((uint)value.MaxAnisotropy);
        Add(value.Compare.HasValue);
        Add((long)value.Compare.GetValueOrDefault());
    }

    internal void Add<T>(BufferDesc<T> value)
        where T : unmanaged
    {
        Add("buffer/v1");
        AddReference(typeof(T));
        Add(Unsafe.SizeOf<T>());
        Add(value.Count);
        Add((long)value.Usage);
        Add((long)value.Memory);
    }

    internal SessionSignature Finish()
    {
        Span<byte> digest = stackalloc byte[32];
        _hash.GetHashAndReset(digest);
        return new(BinaryPrimitives.ReadUInt64LittleEndian(digest), BinaryPrimitives.ReadUInt64LittleEndian(digest[8..]));
    }

    private void Number(byte tag, ulong value)
    {
        Span<byte> scratch = stackalloc byte[9];
        scratch[0] = tag;
        BinaryPrimitives.WriteUInt64LittleEndian(scratch[1..], value);
        _hash.AppendData(scratch);
    }

    private sealed record ReferenceIdentity(ulong Value);
}
