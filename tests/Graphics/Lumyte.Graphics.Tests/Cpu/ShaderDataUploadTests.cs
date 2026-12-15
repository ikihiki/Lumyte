using Lumyte.Graphics.Abstractions;
using Xunit;

namespace Lumyte.Graphics.Tests;

/// <summary>Exercises the direct streaming upload helper without a native graphics device.</summary>
public sealed partial class ShaderDataUploadTests
{
    /// <summary>Failures invalidate the complete requested metadata range and allow a fresh whole-range retry.</summary>
    /// <param name="failureKind">The deterministic failure injection point.</param>
    [Theory]
    [InlineData(0)]
    [InlineData(1)]
    [InlineData(2)]
    public void FailedUploadClearsRequestedMetadataAndCanRecover(int failureKind)
    {
        using var storage = new MappedBuffer(4 * UploadValue.TransferSize);
        UploadValue[] source = [new() { Number = 17, Reference = new TestReference(1) }, new() { Number = 29, Reference = new TestReference(2) }];
        ref UploadValue first = ref source[0];
        ref UploadValue second = ref source[1];
        IShaderReferenceMetadata?[] metadata = SeedMetadata();
        IShaderReferenceMetadata? before = metadata[0];
        IShaderReferenceMetadata? after = metadata[3];
        var failure = new InvalidOperationException("Injected upload failure.");
        int encoded = 0;
        if (failureKind == 0)
        {
            second.Failure = failure;
        }
        else if (failureKind == 2)
        {
            storage.Failure = failure;
        }

        byte[] Encode(ShaderValue value)
        {
            encoded++;
            if (failureKind == 1 && encoded == 2)
            {
                throw failure;
            }

            return EncodeReference(value);
        }

        Exception? actual = Record.Exception(() => TestShaderDataUpload.CopyFrom<UploadValue>(source, storage, 1, metadata, Encode, null));
        Assert.Same(failure, actual);
        if (failureKind != 2)
        {
            Assert.Equal(1, first.Writes);
            Assert.Equal(1, second.Writes);
        }
        else
        {
            Assert.Equal(1, storage.PartialCopies);
        }

        Assert.Null(metadata[1]);
        Assert.Null(metadata[2]);
        Assert.Same(before, metadata[0]);
        Assert.Same(after, metadata[3]);
        if (failureKind == 1)
        {
            Assert.Equal(2, encoded);
        }

        // Bytes inside the failed range are intentionally unspecified, not atomic.
        AssertOuterBytes(storage);
        Assert.Equal(0, storage.OutOfBoundsWrites);
        Assert.Equal(0, first.Probes);
        Assert.Equal(0, second.Probes);
        first.Number = 101;
        second.Number = 203;
        first.Reference = new TestReference(11);
        second.Reference = new TestReference(12);
        second.Failure = null;
        storage.Failure = null;
        storage.CopyWriteCalls.Clear();
        first.Writes = 0;
        second.Writes = 0;

        TestShaderDataUpload.CopyFrom<UploadValue>(source, storage, 1, metadata, EncodeReference, null);

        Assert.Equal(1, first.Writes);
        Assert.Equal(1, second.Writes);
        Assert.Equal(0, first.Probes);
        Assert.Equal(0, second.Probes);
        Assert.Equal(4, storage.CopyWriteCalls.Count);
        AssertElement(storage, 1, first);
        AssertElement(storage, 2, second);
        AssertReferenceMetadata(metadata[1], first.Reference);
        AssertReferenceMetadata(metadata[2], second.Reference);
        Assert.Same(before, metadata[0]);
        Assert.Same(after, metadata[3]);
        AssertOuterBytes(storage);
    }

    /// <summary>Host-invalid batch ranges are rejected before codec, encoder or destination writes.</summary>
    /// <param name="rangeKind">The invalid metadata, allocation or overflowing host-size range.</param>
    [Theory]
    [InlineData(0)]
    [InlineData(1)]
    [InlineData(2)]
    [InlineData(3)]
    public void InvalidHostRangesNeverWrite(int rangeKind)
    {
        using var storage = new MappedBuffer(UploadValue.TransferSize);
        IShaderReferenceMetadata?[] metadata = SeedMetadata();
        IShaderReferenceMetadata?[] original = metadata.ToArray();
        var value = new UploadValue();
        int encoded = 0;
        byte[] Encode(ShaderValue reference)
        {
            encoded++;
            return EncodeReference(reference);
        }

        Exception? failure;
        if (rangeKind == 3)
        {
            HugeValue[] source = [default, default];
            failure = Record.Exception(() => TestShaderDataUpload.CopyFrom<HugeValue>(source, storage, 0, metadata, Encode, null));
            Assert.IsType<OverflowException>(failure);
        }
        else
        {
            ulong offset = rangeKind == 0 ? ulong.MaxValue : rangeKind == 1 ? 4UL : 1UL;
            failure = Record.Exception(() => TestShaderDataUpload.CopyFrom<UploadValue>(new[] { value }, storage, offset, metadata, Encode, null));
            Assert.IsType<ArgumentOutOfRangeException>(failure);
        }

        Assert.Equal(0, value.Writes);
        Assert.Equal(0, encoded);
        Assert.Empty(storage.CopyWriteCalls);
        Assert.Equal(0, storage.OutOfBoundsWrites);
        Assert.All(storage.Bytes, item => Assert.Equal((byte)0xCD, item));
        for (int i = 0; i < metadata.Length; i++)
        {
            Assert.Same(original[i], metadata[i]);
        }
    }

    /// <summary>Extra reference values fail before encoding or unsafe writes, without demanding byte rollback.</summary>
    /// <param name="extra">Whether to append a reference or raw byte past capacity.</param>
    [Theory]
    [InlineData(false)]
    [InlineData(true)]
    public void OverflowClearsMetadataWithoutUnsafeWrites(bool extra)
    {
        using var storage = new MappedBuffer(4 * UploadValue.TransferSize);
        IShaderReferenceMetadata?[] metadata = SeedMetadata();
        IShaderReferenceMetadata? before = metadata[0];
        IShaderReferenceMetadata? after = metadata[3];
        var value = new UploadValue { ExtraReference = extra };
        int encoded = 0;
        byte[] Encode(ShaderValue reference)
        {
            encoded++;
            return EncodeReference(reference);
        }

        Assert.Throws<ArgumentOutOfRangeException>(() => TestShaderDataUpload.CopyFrom<UploadValue>(new[] { value, new UploadValue() }, storage, 1, metadata, Encode, null));
        Assert.Equal(1, encoded);
        Assert.Null(metadata[1]);
        Assert.Null(metadata[2]);
        Assert.Same(before, metadata[0]);
        Assert.Same(after, metadata[3]);
        Assert.Equal(0, storage.OutOfBoundsWrites);
        AssertOuterBytes(storage);
    }
}
