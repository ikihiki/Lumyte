using System.Diagnostics;
using Lumyte.Graphics.Abstractions;
using Xunit;

namespace Lumyte.Graphics.Validation.Tests;

/// <summary>Checks non-blocking diagnostics without issuing unsafe native GPU work.</summary>
[Collection("Argument descriptor diagnostics")]
public sealed class ArgumentDescriptorWarningTests
{
    /// <summary>Recorded and in-flight tables warn on writes and releases, then become idle on completion.</summary>
    /// <param name="submitted">Whether use is marked in flight.</param>
    /// <param name="release">Whether the mutation releases the slot.</param>
    [Theory]
    [InlineData(false, false)]
    [InlineData(false, true)]
    [InlineData(true, false)]
    [InlineData(true, true)]
    public void MutationWarnsAndProceeds(bool submitted, bool release)
    {
        using var device = new ValidationDevice(new TypedBackend());
        using IGraphicsShaderDataBuffer<TypedNumber> buffer = device.CreateShaderDataBuffer<TypedNumber>(TypedBackend.Artifact(), 4, MemoryPreference.Automatic);
        using IArgumentTable table = device.CreateArgumentTable(new() { BufferCapacity = 2 });
        using IGraphicsCommandBuffer command = EncoderExecutionReviewTests.Command(device, new());
        GraphicsValidation tracker = EncoderExecutionReviewTests.Tracker(device);
        using var listener = new WarningListener();
        Trace.Listeners.Add(listener);
        try
        {
            IGpuRef<TypedNumber> original = table.WriteBuffer(0, buffer.SliceElements(0, 1));
            Assert.Empty(listener.Warnings);
            tracker.Use(command, table);
            tracker.Reference(command, Assert.IsAssignableFrom<IValidatedShaderReference>(original));
            if (submitted)
            {
                tracker.Submit(command);
            }

            if (release)
            {
                table.ReleaseBuffer(0);
            }
            else
            {
                table.WriteBuffer(0, buffer.SliceElements(1, 1));
            }

            Assert.Contains(listener.Warnings, message => message.Contains("argument descriptor overwrite", StringComparison.Ordinal) && message.Contains("slot=0", StringComparison.Ordinal));
            if (!submitted)
            {
                command.Finish();
                tracker.PrepareSubmission([command]);
                Assert.Contains(listener.Warnings, message => message.Contains("use or submission proceeds", StringComparison.Ordinal));
            }

            tracker.Complete(command);
            listener.Warnings.Clear();
            table.WriteBuffer(0, buffer.SliceElements(2, 1));
            table.ReleaseBuffer(0);
            Assert.Empty(listener.Warnings);
        }
        finally
        {
            tracker.Complete(command);
            Trace.Listeners.Remove(listener);
        }
    }

    private sealed class WarningListener : TraceListener
    {
        internal List<string> Warnings { get; } = [];

        public override void Write(string? message)
        {
        }

        public override void WriteLine(string? message)
        {
        }

        public override void TraceEvent(TraceEventCache? eventCache, string source, TraceEventType eventType, int id, string? message)
        {
            if (eventType == TraceEventType.Warning && message != null)
            {
                Warnings.Add(message);
            }
        }
    }
}
