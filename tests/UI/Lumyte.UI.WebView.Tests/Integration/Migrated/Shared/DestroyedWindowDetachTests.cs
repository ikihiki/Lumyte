using System.Numerics;
using System.Reflection;
using System.Runtime.ExceptionServices;
using Lumyte.UI.Windowing;

namespace Lumyte.UI.WebView.Tests;

/// <summary>Browser detach remains local after a real window's presentation snapshot disappears.</summary>
public sealed partial class DestroyedWindowDetachTests
{
    /// <summary>Forwards the real manager except for one explicitly removed window snapshot.</summary>
    public class SnapshotManager : DispatchProxy
    {
        internal IUiWindowManager Inner { get; set; } = null!;

        internal UiWindowId Target { get; set; }

        internal float Scale { get; set; } = 1;

        internal bool Removed { get; set; }

        internal int MissingQueries { get; set; }

        /// <inheritdoc/>
        protected override object? Invoke(MethodInfo? targetMethod, object?[]? args)
        {
            ArgumentNullException.ThrowIfNull(targetMethod);
            if (targetMethod.Name == nameof(IUiWindowManager.TryGetSnapshot) && args is not null && args[0] is UiWindowId id && id == Target)
            {
                if (Removed)
                {
                    MissingQueries++;
                    throw new InvalidOperationException("window disappeared before release");
                }

                bool found = Inner.TryGetSnapshot(id, out UiWindowSnapshot? snapshot);
                args[1] = snapshot is null ? null : snapshot with { Scale = new Vector2(Scale) };
                return found;
            }

            try
            {
                return targetMethod.Invoke(Inner, args);
            }
            catch (TargetInvocationException error) when (error.InnerException is not null)
            {
                ExceptionDispatchInfo.Capture(error.InnerException).Throw();
                throw;
            }
        }
    }
}
