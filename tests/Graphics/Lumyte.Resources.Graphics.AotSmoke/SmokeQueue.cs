using Lumyte.Graphics.Abstractions;

namespace Lumyte.Resources.Graphics.AotSmoke;

internal sealed class SmokeQueue : IGraphicsQueue
{
    public IGraphicsSubmission Submit(IReadOnlyList<IGraphicsCommandBuffer> commandBuffers) => Submit(new QueueSubmitDesc { CommandBuffers = commandBuffers });

    public IGraphicsSubmission Submit(QueueSubmitDesc desc)
    {
        if (desc.WaitSemaphores.Count != 0 || desc.SignalSemaphores.Count != 0)
        {
            throw new NotSupportedException();
        }

        foreach (IGraphicsCommandBuffer commands in desc.CommandBuffers)
        {
            if (commands.State != CommandBufferState.Executable)
            {
                throw new InvalidOperationException("Commands must be finished before submission.");
            }
        }

        SmokeCommands[] submitted = desc.CommandBuffers.Cast<SmokeCommands>().ToArray();
        foreach (SmokeCommands commands in submitted)
        {
            commands.Submit();
        }

        return new SmokeSubmission(submitted);
    }
}
