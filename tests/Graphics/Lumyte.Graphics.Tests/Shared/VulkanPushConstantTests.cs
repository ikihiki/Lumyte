using System.Reflection;
using System.Runtime.ExceptionServices;
using System.Runtime.InteropServices;
using Lumyte.Graphics.Abstractions;
using Lumyte.Graphics.Shaders;
using Lumyte.Graphics.Validation;
using Lumyte.Graphics.Vulkan;
using Xunit;
using Xunit.Abstractions;

namespace Lumyte.Graphics.Tests;

/// <summary>Exercises native push constants through the public device and encoder contracts.</summary>
public sealed partial class VulkanPushConstantTests(ITestOutputHelper output)
{
    /// <summary>Supplies an immutable compile-time wire capacity.</summary>
    private interface ISize
    {
        /// <summary>Gets the native wire byte count.</summary>
        static abstract int Size { get; }
    }

    private static object? Invoke(MethodInfo method, params object[] arguments)
    {
        try
        {
            return method.Invoke(null, arguments);
        }
        catch (TargetInvocationException error) when (error.InnerException != null)
        {
            ExceptionDispatchInfo.Capture(error.InnerException).Throw();
            throw;
        }
    }

    private async Task CheckAsync<TSize>(uint limit)
        where TSize : struct, ISize
    {
        int words = TSize.Size / 4;
        string fields = string.Join(" ", Enumerable.Range(0, TSize.Size == 4 ? 1 : words - 4).Select(index => $"uint Value{index};"));
        string reference = TSize.Size == 4 ? string.Empty : "GpuRWBufferRef<uint> Output;";
        string body = TSize.Size == 4 ? "if (arguments.Value0 == 123) return;" : string.Join(" ", Enumerable.Range(0, words - 4).Select(index => $"arguments.Output.Store({index}, arguments.Value{index});"));
        string source = $"#include \"lumyte.slang\"\nstruct Payload {{ {fields} {reference} }}; ConstantBuffer<Payload> arguments; [numthreads(1,1,1)] void main() {{ {body} }}";
        using var timeout = new CancellationTokenSource(TimeSpan.FromSeconds(60));
        ShaderArtifact artifact = await new SlangShaderCompiler().CompileAsync(new() { Source = source, Stage = ShaderStage.Compute, Target = ShaderTarget.SpirV }, timeout.Token);
        foreach (bool validation in new[] { false, true })
        {
            using var raw = VulkanDevice.Create();
            using ValidationDevice? layer = validation ? new(raw) : null;
            IGraphicDevice device = layer ?? (IGraphicDevice)raw;

            if (TSize.Size == 20)
            {
                ShaderTargetData targetData = artifact.GetTarget(ShaderTarget.SpirV);
                var legacy = ShaderArtifact.PackTargets([targetData with { ReflectionJson = targetData.ReflectionJson.Replace("VkPushConstants", "UniformBuffer", StringComparison.Ordinal) }]);
                Assert.Throws<NotSupportedException>(() => device.CreateShader(legacy));
            }

            using IGraphicsShader shader = device.CreateShader(artifact);
            using IGraphicsComputePipeline pipeline = device.CreateComputePipeline(new() { ComputeShader = shader });
            uint count = checked((uint)Math.Max(1, words - 4));
            using IGraphicsBuffer<uint> result = device.CreateBuffer<uint>(new() { Count = count, Usage = BufferUsage.ShaderRead | BufferUsage.ShaderWrite | BufferUsage.CopySource });
            using IGraphicsBuffer<uint> readback = device.CreateBuffer<uint>(new() { Count = count, Usage = BufferUsage.CopyDestination, Memory = MemoryPreference.Readback });
            using IArgumentTable table = device.CreateArgumentTable(new() { BufferCapacity = 1 });
            IGpuRef<uint> target = table.WriteBuffer(0, result.SliceElements(0, count), ShaderBufferAccess.ReadWrite);
            using IGraphicsCommandBuffer commands = device.CreateCommandBuffer(new());
            IComputeEncoder encoder = commands.BeginComputePass(new());
            try
            {
                encoder.SetPipeline(pipeline);
                encoder.SetArgumentTable(table);
                var value = new BoundaryRoot<TSize>(7, target);
                encoder.SetArguments(in value);
                Assert.Equal(1, value.WriteCount);
                value.Number = 999;
                if (limit == 128)
                {
                    var rejected = new BoundaryRoot<Size132>(11, target);
                    Assert.Throws<NotSupportedException>(() => encoder.SetArguments(in rejected));
                    Assert.Equal(0, rejected.WriteCount);
                }
                else
                {
                    var rejected = new BoundaryRoot<Size260>(11, target);
                    Assert.Throws<NotSupportedException>(() => encoder.SetArguments(in rejected));
                    Assert.Equal(0, rejected.WriteCount);
                }

                if (validation)
                {
                    encoder.SetArgumentValidation(_ => throw new InvalidOperationException("admission rejected"));
                    var replacement = new BoundaryRoot<TSize>(17, target);
                    Assert.Equal("admission rejected", Assert.Throws<InvalidOperationException>(() => encoder.SetArguments(in replacement)).Message);
                    encoder.SetArgumentValidation(null);
                }
                else
                {
                    Assert.Throws<NotSupportedException>(() => encoder.SetArgumentValidation(_ => null));
                }

                encoder.Dispatch(1);
            }
            finally
            {
                encoder.End();
            }

            if (TSize.Size > 4)
            {
                commands.Barrier(new BufferBarrierDesc<uint> { Buffer = result.SliceElements(0, count), Before = new(PipelineStage.ComputeShader, ResourceAccess.ShaderWrite), After = new(PipelineStage.Copy, ResourceAccess.CopyRead) });
                commands.CopyBuffer(result.SliceElements(0, count), readback.SliceElements(0, count));
                commands.Barrier(new BufferBarrierDesc<uint> { Buffer = readback.SliceElements(0, count), Before = new(PipelineStage.Copy, ResourceAccess.CopyWrite), After = new(PipelineStage.Host, ResourceAccess.HostRead) });
            }

            commands.Finish();
            using IGraphicsSubmission submission = device.Queue.Submit([commands]);
            await submission.WaitAsync(timeout.Token);
            Assert.Equal(SubmissionStatus.Completed, submission.Status);
            if (TSize.Size > 4)
            {
                await readback.MapAsync(timeout.Token);
                uint[] actual = new uint[count];
                readback.CopyTo(actual);
                readback.Unmap();
                Assert.Equal(Enumerable.Range(0, (int)count).Select(index => checked(7u + (uint)index)), actual);
            }

            output.WriteLine($"wire={TSize.Size}; validation={validation}; rejected={limit + 4}; previous selection dispatched{(TSize.Size > 4 ? " and read back" : string.Empty)}");
        }
    }

    [StructLayout(LayoutKind.Sequential)]
    private struct AdmissionPayload
    {
        public uint Value0;
    }

    private readonly struct Size4 : ISize
    {
        public static int Size => 4;
    }

    private readonly struct Size20 : ISize
    {
        public static int Size => 20;
    }

    private readonly struct Size128 : ISize
    {
        public static int Size => 128;
    }

    private readonly struct Size132 : ISize
    {
        public static int Size => 132;
    }

    private readonly struct Size256 : ISize
    {
        public static int Size => 256;
    }

    private readonly struct Size260 : ISize
    {
        public static int Size => 260;
    }

    private struct BoundaryRoot<TSize>(uint number, IGpuRef<uint> target) : IShaderArguments
        where TSize : struct, ISize
    {
        private static readonly IReadOnlyList<ShaderTransferField> _fields = CreateFields();

        // Capture writes a struct copy; keep observations outside that copy.
        private readonly WriteCounter _writes = new();

        public static string ShaderTypeName => "Payload";

        public static int TransferSize => TSize.Size;

        public static int ReferenceCount => TSize.Size == 4 ? 0 : 1;

        public static IReadOnlyList<ShaderTransferField> TransferFields => _fields;

        internal uint Number { get; set; } = number;

        internal int WriteCount => _writes.Count;

        public void Write<TWriter>(ref TWriter writer)
            where TWriter : IShaderValueWriter, allows ref struct
        {
            _writes.Count++;
            int count = TSize.Size == 4 ? 1 : (TSize.Size - 16) / 4;
            for (int index = 0; index < count; index++)
            {
                uint value = checked(Number + (uint)index);
                writer.WriteValue(MemoryMarshal.AsBytes(MemoryMarshal.CreateReadOnlySpan(in value, 1)));
            }

            if (TSize.Size > 4)
            {
                writer.WriteReference(target);
            }
        }

        private static IReadOnlyList<ShaderTransferField> CreateFields()
        {
            // Describe Write's wire payload, not the managed wrapper or test counter.
            int count = TSize.Size == 4 ? 1 : (TSize.Size - 16) / 4;
            List<ShaderTransferField> fields = [];
            for (int index = 0; index < count; index++)
            {
                fields.Add(new($"Value{index}", index * 4, 4, typeof(uint)));
            }

            if (TSize.Size > 4)
            {
                fields.Add(new("Output", count * 4, 16, typeof(IGpuRef<uint>), IsReference: true));
            }

            return fields.AsReadOnly();
        }
    }

    private sealed class WriteCounter
    {
        internal int Count { get; set; }
    }
}
