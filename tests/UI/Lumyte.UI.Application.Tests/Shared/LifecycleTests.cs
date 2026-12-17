using Lumyte.UI.Application.Headless;
using Xunit;
using static Lumyte.UI.CoreCompose;

namespace Lumyte.UI.Application.Tests;

/// <summary>Exercises actual headless owner turns and lifecycle boundaries.</summary>
public sealed partial class LifecycleTests
{
    private static UiApplicationBuilder Builder() => UiApplication.CreateBuilder().Configure(new() { FrameInterval = TimeSpan.FromMilliseconds(1) }).UseHeadless();

    private static async Task RunningAsync(UiApplication app)
    {
        using var timeout = new CancellationTokenSource(TimeSpan.FromSeconds(5));
        while (app.State != UiApplicationState.Running)
        {
            if (app.Completion.IsCompleted)
            {
                await app.Completion;
            }

            await Task.Delay(1, timeout.Token);
        }
    }

    private sealed class Dependency;

    private sealed class RequiresDependency(Dependency dependency)
    {
        internal Dependency Value { get; } = dependency;
    }

    private sealed class UnresolvedService
    {
        internal UnresolvedService(Action action)
        {
            action();
        }
    }

    private sealed class Content : IUiApplicationContent
    {
        private UiApplicationWindowContext? _context;

        public bool IsStopped { get; private set; }

        internal bool FailAdvance { get; init; }

        internal bool FailRetireOnce { get; init; }

        internal bool FailRelease { get; init; }

        internal bool ReturnToOwnerDuringRetire { get; init; }

        internal int Owner { get; private set; }

        internal int RetireOwner { get; private set; }

        internal int Stops { get; private set; }

        internal int Retires { get; private set; }

        internal int Releases { get; private set; }

        internal bool SawSurfaceAtRetire { get; private set; }

        public ValueTask InitializeAsync(UiApplicationWindowContext context, CancellationToken cancellationToken)
        {
            _context = context;
            Owner = Environment.CurrentManagedThreadId;
            return context.View.SetInitialRootAsync(Panel(), cancellationToken);
        }

        public void Advance()
        {
            if (FailAdvance)
            {
                throw new ArithmeticException("advance");
            }
        }

        public void BeginStop()
        {
            Stops++;
            IsStopped = true;
        }

        public async ValueTask RetireAsync()
        {
            Retires++;
            SawSurfaceAtRetire = _context!.View.CurrentSurface is not null;
            if (FailRetireOnce && Retires == 1)
            {
                throw new ArithmeticException("retire");
            }

            if (ReturnToOwnerDuringRetire)
            {
                await Task.Delay(1).ConfigureAwait(false);
                await _context.Dispatcher.InvokeAsync(() => RetireOwner = Environment.CurrentManagedThreadId);
            }
        }

        public ValueTask ReleaseAsync()
        {
            Releases++;
            Assert.Null(_context!.View.CurrentSurface);
            return FailRelease ? ValueTask.FromException(new ArithmeticException("release")) : ValueTask.CompletedTask;
        }
    }
}
