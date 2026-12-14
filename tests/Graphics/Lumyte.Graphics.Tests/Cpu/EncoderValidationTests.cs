using Lumyte.Graphics.Abstractions;
using Lumyte.Graphics.Validation;
using Xunit;

namespace Lumyte.Graphics.Tests;

/// <summary>Exercises the same validation boundary called by native draw and dispatch recording.</summary>
public sealed partial class EncoderValidationTests
{
    /// <summary>Checks repeated dispatch accesses, rather than only binding-time lifetime retention.</summary>
    /// <param name="enabled">Whether graphics validation is enabled.</param>
    [Theory]
    [InlineData(false)]
    [InlineData(true)]
    public void StorageWritesRequireAnExecutionDependency(bool enabled)
    {
        GraphicsValidation? validation = enabled ? new() : null;
        object command = enabled ? CreateCommand(validation) : new object();
        var reference = new FakeReference(new(), ShaderBufferAccess.ReadWrite);
        IShaderReference[] references = [reference];
        ShaderAccesses(validation, command, references, PipelineStage.ComputeShader);
        void DispatchAgain() => ShaderAccesses(validation, command, references, PipelineStage.ComputeShader);
        if (enabled)
        {
            Assert.Throws<InvalidOperationException>(DispatchAgain);
        }
        else
        {
            DispatchAgain();
            Assert.Equal(0, reference.Probes);
        }
    }

    /// <summary>Checks that disabled diagnostics neither enumerate metadata nor probe registrations on the first execution.</summary>
    [Fact]
    public void DisabledShaderAccessReportsDoNotEnumerateMetadata()
    {
        var reference = new FakeReference(new(), ShaderBufferAccess.ReadOnly) { Stale = true };
        var references = new TrackingReferences(reference);
        object command = new();

        ShaderAccesses(null, command, references, PipelineStage.ComputeShader);

        Assert.Equal(0, references.CountReads);
        Assert.Equal(0, references.Enumerations);
        Assert.Equal(0, reference.Probes);
    }

    /// <summary>Checks released registration identities at the actual execution access boundary.</summary>
    [Fact]
    public void ExecutionRejectsStaleRegistration()
    {
        var reference = new FakeReference(new(), ShaderBufferAccess.ReadOnly) { Stale = true };
        Assert.Throws<InvalidOperationException>(() => ShaderAccesses(new(), CreateCommand(new()), [reference], PipelineStage.VertexShader | PipelineStage.FragmentShader));
    }

    /// <summary>Checks that sampled access uses exactly the selected mip and layer range.</summary>
    [Fact]
    public void SamplingUsesTheViewSubresources()
    {
        var texture = (IGraphicsTexture)System.Runtime.CompilerServices.RuntimeHelpers.GetUninitializedObject(typeof(Lumyte.Graphics.Vulkan.VulkanDevice).Assembly.GetType("Lumyte.Graphics.Vulkan.VulkanTexture")!);
        var view = new FakeView(texture);
        var reference = new FakeReference(view, ShaderBufferAccess.ReadOnly);
        var validation = new GraphicsValidation();
        IGraphicsCommandBuffer command = CreateCommand(validation);
        var scope = new BarrierScope(PipelineStage.FragmentShader, ResourceAccess.ShaderRead);
        validation.TextureAccess(command, texture, new(0, 1, 0, 1), TextureState.CopyDestination, new(PipelineStage.Copy, ResourceAccess.CopyWrite));
        ShaderAccesses(validation, command, [reference], PipelineStage.FragmentShader);
        Assert.Throws<InvalidOperationException>(() => validation.TextureAccess(command, texture, new(2, 1, 3, 1), TextureState.CopyDestination, scope));
    }

    /// <summary>Checks copy-to-shader hazards through the canonical decorated allocation identity.</summary>
    [Fact]
    public void ShaderDataUsesTheBackingAllocation()
    {
        var validation = new GraphicsValidation();
        IGraphicsCommandBuffer command = CreateCommand(validation);
        var device = (ValidationDevice)command.GetType().GetProperty("Device", _hidden)!.GetValue(command)!;

        // No native member is used by ResourceIdentity; leave the borrowed raw
        // field empty rather than manufacture an inaccessible generic backend.
        object data = System.Runtime.CompilerServices.RuntimeHelpers.GetUninitializedObject(ValidationType("ValidationShaderDataBuffer`1").MakeGenericType(typeof(EmptyArguments)));
        Type resourceBase = data.GetType().BaseType!;
        resourceBase.GetField("<Device>k__BackingField", _hidden)!.SetValue(data, device);
        var reference = new FakeReference(data, ShaderBufferAccess.ReadOnly);
        validation.Access(command, data, new(PipelineStage.Copy, ResourceAccess.CopyWrite), 16, 16);
        Assert.Throws<InvalidOperationException>(() => ShaderAccesses(validation, command, [reference], PipelineStage.ComputeShader));
    }

    /// <summary>Registration callbacks remain live until submission rather than only being checked at capture.</summary>
    [Fact]
    public void SubmissionRevalidatesCapturedRegistration()
    {
        var validation = new GraphicsValidation();
        IGraphicsCommandBuffer command = CreateCommand(validation);
        var reference = new FakeReference(new(), ShaderBufferAccess.ReadOnly);
        ShaderAccesses(validation, command, [reference], PipelineStage.ComputeShader);
        reference.Stale = true;
        Assert.Throws<InvalidOperationException>(() => validation.PrepareSubmission([command]));
        Assert.Equal(2, reference.Probes);
        validation.Discard(command);
        validation.PrepareSubmission([command]);
        Assert.Equal(2, reference.Probes);
    }

    /// <summary>Per-execution tracking retains both table and resource lifetimes until discard.</summary>
    [Fact]
    public void ExecutionRetainsTableAndResource()
    {
        var validation = new GraphicsValidation();
        IGraphicsCommandBuffer command = CreateCommand(validation);
        var reference = new FakeReference(new(), ShaderBufferAccess.ReadOnly);
        ShaderAccesses(validation, command, [reference], PipelineStage.ComputeShader);
        Assert.Throws<InvalidOperationException>(() => validation.Release(reference.Table));
        Assert.Throws<InvalidOperationException>(() => validation.Release(ResourceIdentity(command, reference.Resource)));
        validation.Discard(command);
        validation.Release(reference.Table);
        validation.Release(ResourceIdentity(command, reference.Resource));
    }

    /// <summary>Aliased bindings in one shader execution are not mistaken for consecutive dispatches.</summary>
    [Fact]
    public void AliasedRegistrationsAreCombinedWithinOneExecution()
    {
        object storage = new();
        var validation = new GraphicsValidation();
        IGraphicsCommandBuffer command = CreateCommand(validation);
        IShaderReference[] references = [new FakeReference(storage, ShaderBufferAccess.ReadOnly), new FakeReference(storage, ShaderBufferAccess.ReadWrite)];
        ShaderAccesses(validation, command, references, PipelineStage.ComputeShader);
        Assert.Throws<InvalidOperationException>(() => ShaderAccesses(validation, command, references, PipelineStage.ComputeShader));
    }

    /// <summary>Depth-only and stage-local roots do not acquire fictitious fragment-stage accesses.</summary>
    [Fact]
    public void RenderAccessStagesFollowRootDeclarations()
    {
        const string Root = """
            {"parameters":[{"name":"arguments","type":{"kind":"constantBuffer"}}]}
            """;
        const string Empty = """
            {"parameters":[]}
            """;
        var vertex = new ShaderTargetData(ShaderTarget.SpirV, ShaderStage.Vertex, "main", "test", "row-major", [], Root);
        var fragment = new ShaderTargetData(ShaderTarget.SpirV, ShaderStage.Fragment, "main", "test", "row-major", [], Empty);
        Assert.Equal(PipelineStage.VertexShader, RenderStages(vertex, null, "arguments"));
        Assert.Equal(PipelineStage.VertexShader, RenderStages(vertex, fragment, "arguments"));
        var fragmentRoot = new ShaderTargetData(ShaderTarget.SpirV, ShaderStage.Fragment, "main", "test", "row-major", [], Root);
        Assert.Equal(PipelineStage.VertexShader | PipelineStage.FragmentShader, RenderStages(vertex, fragmentRoot, "arguments"));
    }
}
