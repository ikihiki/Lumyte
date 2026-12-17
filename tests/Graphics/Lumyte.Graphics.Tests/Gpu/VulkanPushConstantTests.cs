using System.Reflection;
using Lumyte.Graphics.Abstractions;
using Lumyte.Graphics.Shaders;
using Lumyte.Graphics.Validation;
using Lumyte.Graphics.Vulkan;
using Xunit;

namespace Lumyte.Graphics.Tests;

/// <summary>Exercises native push constants through the public device and encoder contracts.</summary>
public sealed partial class VulkanPushConstantTests
{
    /// <summary>Checks DWORD rounding and immutable command ownership without backend API exposure.</summary>
    [Trait("Execution", "Gpu")]
    [Trait("GpuBackend", "Vulkan")]
    [GpuFact]
    public void RootPayloadUsesPhysicalPushLimit()
    {
        using var device = VulkanDevice.Create();
        output.WriteLine($"MaxPushConstantsSize={device.MaxPushConstantsSize}");
        Type constants = typeof(VulkanDevice).Assembly.GetType("Lumyte.Graphics.Vulkan.VulkanPushConstants", throwOnError: true)!;
        MethodInfo validate = constants.GetMethod("ValidateSize", BindingFlags.Static | BindingFlags.NonPublic)!;
        foreach (int size in new[] { 0, 1, 3, 4, 20, checked((int)device.MaxPushConstantsSize - 1), checked((int)device.MaxPushConstantsSize) })
        {
            Assert.Equal(checked((uint)((size + 3) / 4 * 4)), Invoke(validate, device, size));
        }

        Assert.Throws<NotSupportedException>(() => Invoke(validate, device, checked((int)device.MaxPushConstantsSize + 1)));
        Assert.Throws<NotSupportedException>(() => Invoke(validate, device, checked((int)device.MaxPushConstantsSize + 4)));
        Assert.Null(typeof(VulkanDevice).Assembly.GetType("Lumyte.Graphics.Vulkan.VulkanRootStorage"));
        Assert.True(typeof(VulkanDevice).Assembly.GetType("Lumyte.Graphics.Vulkan.VulkanShaderValueWriter", true)!.IsByRefLike);
    }

    /// <summary>Dispatches small roots and the actual native limit with diagnostics off and on.</summary>
    /// <returns>The completed native readback checks.</returns>
    [Trait("Execution", "Gpu")]
    [Trait("GpuBackend", "Vulkan")]
    [GpuFact]
    public async Task DispatchPushesSelectedPayloadAsync()
    {
        using var probe = VulkanDevice.Create();
        output.WriteLine($"Native push range={probe.MaxPushConstantsSize}");
        await CheckAsync<Size4>(probe.MaxPushConstantsSize);
        await CheckAsync<Size20>(probe.MaxPushConstantsSize);
        if (probe.MaxPushConstantsSize == 128)
        {
            await CheckAsync<Size128>(probe.MaxPushConstantsSize);
        }
        else if (probe.MaxPushConstantsSize == 256)
        {
            await CheckAsync<Size256>(probe.MaxPushConstantsSize);
        }
        else
        {
            throw new NotSupportedException($"Add an immutable boundary marker for this adapter's {probe.MaxPushConstantsSize}-byte push limit.");
        }
    }

    /// <summary>Admission cannot end or retarget recording; direct pipeline disposal is caught before emission.</summary>
    /// <returns>The completed native guard checks.</returns>
    [Trait("Execution", "Gpu")]
    [Trait("GpuBackend", "Vulkan")]
    [GpuFact]
    public async Task AdmissionCannotInvalidateNativeSelectionAsync()
    {
        ShaderTransfer.ReflectFields(typeof(AdmissionPayload));
        using var timeout = new CancellationTokenSource(TimeSpan.FromSeconds(60));
        ShaderArtifact artifact = await new SlangShaderCompiler().CompileAsync(
            new()
            {
                Source = "struct Payload { uint Value0; }; ConstantBuffer<Payload> arguments; [numthreads(1,1,1)] void main() { if (arguments.Value0 == 123) return; }",
                Stage = ShaderStage.Compute,
                Target = ShaderTarget.SpirV,
            },
            timeout.Token);
        using var raw = VulkanDevice.Create();
        using var device = new ValidationDevice(raw);
        using IGraphicsShader shader = device.CreateShader(artifact);
        using IGraphicsComputePipeline pipeline = device.CreateComputePipeline(new() { ComputeShader = shader });
        using IGraphicsComputePipeline other = device.CreateComputePipeline(new() { ComputeShader = shader });
        using IArgumentTable table = device.CreateArgumentTable(new() { BufferCapacity = 1 });
        using IGraphicsCommandBuffer commands = device.CreateCommandBuffer(new());
        IComputeEncoder encoder = commands.BeginComputePass(new());
        try
        {
            encoder.SetPipeline(pipeline);
            var value = new AdmissionPayload { Value0 = 7 };
            encoder.SetArguments(in value, shaderTypeName: "Payload");
            foreach (Action mutation in new Action[] { encoder.End, () => encoder.SetPipeline(other), () => encoder.SetArguments(in value, shaderTypeName: "Payload"), () => encoder.Dispatch(1), () => encoder.SetArgumentValidation(null) })
            {
                encoder.SetArgumentValidation(_ =>
                {
                    mutation();
                    return null;
                });
                Assert.Throws<InvalidOperationException>(() => encoder.SetArguments(in value, shaderTypeName: "Payload"));
            }

            encoder.SetArgumentValidation(_ =>
            {
                encoder.SetArgumentTable(table);
                return null;
            });
            encoder.SetArguments(in value, shaderTypeName: "Payload");
            encoder.SetArgumentValidation(_ =>
            {
                pipeline.Dispose();
                return null;
            });
            Exception disposed = Record.Exception(() => encoder.SetArguments(in value, shaderTypeName: "Payload"))!;
            Assert.True(disposed is ObjectDisposedException or InvalidOperationException, $"Unexpected disposal result: {disposed}");
            encoder.SetArgumentValidation(null);
            encoder.SetPipeline(other);
            encoder.SetArguments(in value, shaderTypeName: "Payload");
        }
        finally
        {
            encoder.End();
        }

        commands.Finish();
    }

    /// <summary>Rejects an oversized artifact before any Set call or native pipeline creation.</summary>
    /// <returns>The completed actual-shader boundary checks.</returns>
    [Trait("Execution", "Gpu")]
    [Trait("GpuBackend", "Vulkan")]
    [GpuFact]
    public async Task ShaderCapacityIsCheckedBeforeNativeCreationAsync()
    {
        using var device = VulkanDevice.Create();
        int limit = checked((int)device.MaxPushConstantsSize);
        output.WriteLine($"Artifact boundary={limit}/{limit + 4}");
        using var timeout = new CancellationTokenSource(TimeSpan.FromSeconds(60));
        foreach (int bytes in new[] { limit, limit + 4 })
        {
            int words = bytes / 4;
            string fields = string.Join(" ", Enumerable.Range(0, words - 4).Select(i => $"uint V{i};"));
            string source = "#include \"lumyte.slang\"\n" + $"struct Root {{ GpuRWBufferRef<uint> Output; {fields} }}; ConstantBuffer<Root> customPayload; [numthreads(1,1,1)] void main() {{ customPayload.Output.Store(0, customPayload.V{words - 5}); }}";
            ShaderArtifact artifact = await new SlangShaderCompiler().CompileAsync(new() { Source = source, Target = ShaderTarget.SpirV }, timeout.Token);
            if (bytes > limit)
            {
                Assert.Throws<NotSupportedException>(() => device.CreateShader(artifact));
                continue;
            }

            using IGraphicsShader shader = device.CreateShader(artifact);
            using IGraphicsComputePipeline pipeline = device.CreateComputePipeline(new() { ComputeShader = shader });
        }
    }

    /// <summary>Checks all root names while excluding draw information and schema probes.</summary>
    [Trait("Execution", "Gpu")]
    [Trait("GpuBackend", "Vulkan")]
    [GpuFact]
    public void ArtifactValidationChecksEveryApplicationRoot()
    {
        using var device = VulkanDevice.Create();
        Type constants = typeof(VulkanDevice).Assembly.GetType("Lumyte.Graphics.Vulkan.VulkanPushConstants", throwOnError: true)!;
        MethodInfo validate = constants.GetMethod("ValidateStorage", BindingFlags.Static | BindingFlags.NonPublic)!;
        string Parameter(string name, int size) => $$$$"""
            {"name":"{{{{name}}}}","type":{"kind":"constantBuffer","elementType":{"kind":"struct","name":"Root","sizes":[{"kind":"uniform","value":{{{{size}}}}}],"fields":[]}}}
            """;
        ShaderTargetData Target(params string[] parameters) => new(ShaderTarget.SpirV, ShaderStage.Compute, "main", "test", "row-major", [], "{\"lumyteRootStorage\":\"VkPushConstants\",\"parameters\":[" + string.Join(',', parameters) + "]}");
        Invoke(validate, device, Target(Parameter("lumyteDrawInfo", 4096), Parameter("__lumyte_schema_Root", 4096), Parameter("custom", 4)));
        Assert.Throws<NotSupportedException>(() => Invoke(validate, device, Target(Parameter("first", 4), Parameter("second", checked((int)device.MaxPushConstantsSize + 4)))));
    }
}
