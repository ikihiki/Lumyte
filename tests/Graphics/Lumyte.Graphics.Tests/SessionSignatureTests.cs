using System.Runtime.CompilerServices;
using Lumyte.Graphics.Abstractions;
using Xunit;

namespace Lumyte.Graphics.Tests;

/// <summary>Verifies bounded retained keys and canonical input encoding.</summary>
public sealed class SessionSignatureTests
{
    /// <summary>Typed collections compare both halves without boxing their keys.</summary>
    [Fact]
    public void FixedReferenceFreeKeysDoNotAllocateOnWarmLookup()
    {
        Assert.Equal(16, Unsafe.SizeOf<SessionSignature>());
        Assert.False(RuntimeHelpers.IsReferenceOrContainsReferences<SessionSignature>());
        var keys = new Dictionary<SessionSignature, int>(new ConstantBucket());
        for (int index = 0; index < 64; index++)
        {
            keys.Add(new((ulong)index, 0), index);
            keys.Add(new(0, (ulong)index + 1), index);
        }

        for (int round = 0; round < 100; round++)
        {
            Assert.Equal(31, keys[new(31, 0)]);
        }

        long before = GC.GetAllocatedBytesForCurrentThread();
        int sum = 0;
        for (int round = 0; round < 1000; round++)
        {
            sum += keys[new(31, 0)];
            sum += keys[new(0, 32)];
        }

        long allocated = GC.GetAllocatedBytesForCurrentThread() - before;
        Assert.Equal(62000, sum);
        Assert.Equal(0, allocated);
    }

    /// <summary>Typed fields and optional presence have distinct encodings.</summary>
    [Fact]
    public void TypesNullsAndFullWidthNumbersMatter()
    {
        static SessionSignature Sign(Action<SessionSignatureBuilder> write)
        {
            using var builder = new SessionSignatureBuilder("test");
            write(builder);
            return builder.Finish();
        }

        Assert.NotEqual(Sign(b => b.Add(1)), Sign(b => b.Add(1UL)));
        Assert.NotEqual(Sign(b => b.Add((string?)null)), Sign(b => b.Add(string.Empty)));
        Assert.NotEqual(Sign(b => b.Add(1UL)), Sign(b => b.Add(1UL << 63)));
        Assert.NotEqual(Sign(b => b.Add(new TextureViewDesc())), Sign(b => b.Add(new TextureViewDesc { MipLevelCount = 0 })));
        Assert.NotEqual(Sign(b => b.Add(new BufferDesc<int> { Count = 1, Usage = default })), Sign(b => b.Add(new BufferDesc<float> { Count = 1, Usage = default })));
        Assert.NotEqual(Sign(b => b.Add(new BufferDesc<int> { Count = 1, Usage = default })), Sign(b => b.Add(new BufferDesc<int> { Count = 1, Usage = default, Memory = MemoryPreference.Upload })));
    }

    /// <summary>Every limits property participates, including new properties added later.</summary>
    [Fact]
    public void EveryArgumentLimitFieldParticipates()
    {
        static SessionSignature Sign(ArgumentTableBindingLimits limits)
        {
            using var builder = new SessionSignatureBuilder("test-limits");
            builder.Add(limits);
            return builder.Finish();
        }

        var baseline = new ArgumentTableBindingLimits();
        SessionSignature original = Sign(baseline);
        foreach (System.Reflection.PropertyInfo property in typeof(ArgumentTableBindingLimits).GetProperties())
        {
            var changed = new ArgumentTableBindingLimits();
            object value = property.GetValue(changed)!;
            object next = value switch
            {
                bool flag => !flag,
                uint number => number ^ 0x80000000U,
                ulong number => number ^ 0x8000000000000000UL,
                _ => throw new InvalidOperationException(property.Name),
            };
            property.SetValue(changed, next);
            Assert.NotEqual(original, Sign(changed));
        }
    }

    /// <summary>Streaming encoding agrees with independently encoded SHA-256 input.</summary>
    [Fact]
    public void StreamingMatchesBuiltInSha256AcrossManyBlocks()
    {
        const string Domain = "vector";
        string value = new('x', 4097);
        using var bytes = new MemoryStream();
        using var writer = new BinaryWriter(bytes, System.Text.Encoding.Unicode, true);
        static void Text(BinaryWriter writer, string value)
        {
            writer.Write((byte)10);
            writer.Write((ulong)value.Length);
            foreach (char code in value)
            {
                writer.Write((ushort)code);
            }
        }

        Text(writer, Domain);
        Text(writer, value);
        writer.Write((byte)5);
        writer.Write(0xfedcba9876543210UL);
        writer.Flush();
        byte[] digest = System.Security.Cryptography.SHA256.HashData(bytes.ToArray());
        var expected = new SessionSignature(System.Buffers.Binary.BinaryPrimitives.ReadUInt64LittleEndian(digest), System.Buffers.Binary.BinaryPrimitives.ReadUInt64LittleEndian(digest.AsSpan(8)));
        using var builder = new SessionSignatureBuilder(Domain);
        builder.Add(value);
        builder.Add(0xfedcba9876543210UL);
        Assert.Equal(expected, builder.Finish());
    }

    private sealed class ConstantBucket : IEqualityComparer<SessionSignature>
    {
        public bool Equals(SessionSignature x, SessionSignature y) => x == y;

        public int GetHashCode(SessionSignature obj) => 0;
    }
}
