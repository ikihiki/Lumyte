using System.Reflection;
using Lumyte.Graphics.Abstractions;

namespace Lumyte.Graphics.Drawing.Tests;

/// <summary>Checks failed asynchronous creation keeps partial native allocations available for retryable cleanup.</summary>
public sealed partial class ModelCreationTests
{
    /// <summary>Fails the second allocation without requiring a GPU.</summary>
    public class DeviceProxy : DispatchProxy
    {
        private int _allocations;

        /// <summary>Gets or sets the first allocation retained by the mesh factory.</summary>
        public IGraphicsBuffer<ModelVertex> Buffer { get; set; } = null!;

        /// <inheritdoc/>
        protected override object? Invoke(MethodInfo? targetMethod, object?[]? args)
        {
            if (targetMethod?.Name == "get_ValidationEnabled")
            {
                return false;
            }

            if (targetMethod?.Name == "get_Caps")
            {
                return new DeviceCaps { ShaderTarget = ShaderTarget.Wgsl };
            }

            if ((targetMethod?.Name is "CreateBuffer" or "CreateShaderDataBuffer") && ++_allocations == 1)
            {
                return Buffer;
            }

            throw new InvalidOperationException("Injected allocation failure.");
        }
    }

    /// <summary>Fails one cleanup attempt and then succeeds.</summary>
    public class AllocationProxy : DispatchProxy
    {
        /// <summary>Gets the number of disposal attempts.</summary>
        public int Disposals { get; private set; }

        /// <inheritdoc/>
        protected override object? Invoke(MethodInfo? targetMethod, object?[]? args)
        {
            if (targetMethod?.Name == "Dispose")
            {
                Disposals++;
                if (Disposals == 1)
                {
                    throw new InvalidOperationException("Injected cleanup failure.");
                }

                return null;
            }

            throw new NotSupportedException();
        }
    }
}
