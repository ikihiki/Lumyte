using Lumyte.Memory;
using Lumyte.Memory.DependencyInjection;
using Lumyte.Resources.DependencyInjection;
using Microsoft.Extensions.DependencyInjection;

namespace Lumyte.Resources.Tests;

/// <summary>Tests bounded streaming, independent cursors and retryable session ownership.</summary>
public sealed partial class ResourceStreamTests
{
    private static readonly ResourceKey<TestFactory> _key = new("audio/track");
    private static readonly MemoryPoolId _cpu = new("cpu");
    private static readonly ResourceStreamOptions _options = new() { BlockSize = 4, MaxBufferedBlocks = 2 };

    private sealed class StreamHarness : IAsyncDisposable
    {
        private readonly ServiceProvider _provider;
        private readonly ResourceExecutionHost _execution;

        public StreamHarness(StreamSettings settings)
        {
            Settings = settings;
            var services = new ServiceCollection();
            services.AddSingleton(settings);
            services.AddMemoryManagement(options => options.ChunkSizeBytes = 32);
            services.AddResources(builder => builder.UseSource<TestSource>().AddSourcePipeline<TestFactory, TestStage>());
            _provider = services.BuildServiceProvider(new ServiceProviderOptions { ValidateScopes = true, ValidateOnBuild = true });
            _execution = new(_provider);
            Manager = _provider.GetRequiredService<ResourceManager>();
            Memory = _provider.GetRequiredService<IMemoryManager>();
        }

        public StreamSettings Settings { get; }

        public ResourceManager Manager { get; }

        public IMemoryManager Memory { get; }

        public ValueTask<ResourceStreamSession<int>> OpenAsync(ResourceStreamOptions? options = null, CancellationToken cancellationToken = default) =>
            Manager.OpenStreamAsync<TestFactory, int>(_key, options ?? _options, cancellationToken);

        public async ValueTask DisposeAsync()
        {
            await Manager.DisposeAsync();
            await _execution.DisposeAsync();
            await _provider.DisposeAsync();
        }
    }

    private sealed class StreamSettings
    {
        private int _disposeFailures;
        private int _readCalls;
        private int _elementsRead;
        private int _readersOpened;
        private int _readersDisposed;
        private int _seeks;
        private int _snapshotsDisposed;

        public int SourceVersion { get; set; } = 1;

        public int BaseValue { get; set; }

        public int Length { get; init; } = 32;

        public int ReadLimit { get; init; } = int.MaxValue;

        public int PauseAt { get; init; } = int.MaxValue;

        public int FailReadAt { get; init; } = int.MaxValue;

        public bool FailSeek { get; init; }

        public bool FailOpen { get; init; }

        public bool CanSeek { get; init; } = true;

        public int DisposeFailures
        {
            get => Volatile.Read(ref _disposeFailures);
            init => _disposeFailures = value;
        }

        public int ReadCalls => Volatile.Read(ref _readCalls);

        public int ElementsRead => Volatile.Read(ref _elementsRead);

        public int ReadersOpened => Volatile.Read(ref _readersOpened);

        public int ReadersDisposed => Volatile.Read(ref _readersDisposed);

        public int Seeks => Volatile.Read(ref _seeks);

        public int SnapshotsDisposed => Volatile.Read(ref _snapshotsDisposed);

        public TaskCompletionSource Continue { get; } = new(TaskCreationOptions.RunContinuationsAsynchronously);

        public TaskCompletionSource Opened { get; } = new(TaskCreationOptions.RunContinuationsAsynchronously);

        public TaskCompletionSource Paused { get; } = new(TaskCreationOptions.RunContinuationsAsynchronously);

        public TaskCompletionSource PauseExited { get; } = new(TaskCreationOptions.RunContinuationsAsynchronously);

        public TaskCompletionSource? DisposeGate { get; init; }

        public Action? OnRead { get; init; }

        public Action<int>? OnElementsProduced { get; init; }

        public void ReadStarted()
        {
            Interlocked.Increment(ref _readCalls);
            OnRead?.Invoke();
        }

        public void ElementsProduced(int count)
        {
            int total = Interlocked.Add(ref _elementsRead, count);
            OnElementsProduced?.Invoke(total);
        }

        public void ReaderOpened() => Interlocked.Increment(ref _readersOpened);

        public void ReaderDisposed() => Interlocked.Increment(ref _readersDisposed);

        public void SeekCompleted() => Interlocked.Increment(ref _seeks);

        public void SnapshotDisposed() => Interlocked.Increment(ref _snapshotsDisposed);

        public bool FailDisposal() => Interlocked.Decrement(ref _disposeFailures) >= 0;
    }

    private sealed class TestStage(StreamSettings settings) : IResourceSourceStage<TestFactory>
    {
        public async ValueTask<TestFactory> BuildAsync(ResourceBuildContext context, CancellationToken cancellationToken)
        {
            ResourceSourceSnapshot snapshot = await context.OpenSourceAsync(context.Address.Id, ResourceDependencyLifetime.Resident, cancellationToken);
            return new TestFactory(settings, ((TestSnapshot)snapshot).BaseValue);
        }

        public ValueTask ReleaseAsync(TestFactory resource) => ValueTask.CompletedTask;
    }

    private sealed class TestSource(StreamSettings settings) : IResourceSource
    {
        public ValueTask<ResourceSourceSnapshot> OpenSnapshotAsync(ResourceId id, CancellationToken cancellationToken = default) =>
            new(new TestSnapshot(id, settings.SourceVersion.ToString(System.Globalization.CultureInfo.InvariantCulture), settings.BaseValue, settings));

        public ValueTask<string?> GetRevisionAsync(ResourceId id, CancellationToken cancellationToken = default) =>
            new(settings.SourceVersion.ToString(System.Globalization.CultureInfo.InvariantCulture));
    }

    private sealed class TestSnapshot(ResourceId id, string revision, int baseValue, StreamSettings settings) : ResourceSourceSnapshot
    {
        private bool _disposed;

        public override ResourceId Id => id;

        public override string Revision => revision;

        public override long? Length => sizeof(int);

        public override bool CanReadRange => false;

        public int BaseValue => baseValue;

        public override ValueTask<Stream> OpenReadAsync(long offset = 0, long? length = null, CancellationToken cancellationToken = default) =>
            new(new MemoryStream(BitConverter.GetBytes(baseValue), writable: false));

        public override ValueTask DisposeAsync()
        {
            if (!_disposed)
            {
                settings.SnapshotDisposed();
                _disposed = true;
            }

            return ValueTask.CompletedTask;
        }
    }

    private sealed class TestFactory(StreamSettings settings, int baseValue) : IResourceStream<int>
    {
        public ValueTask<IResourceStreamReader<int>> OpenReaderAsync(ResourceStreamOptions options, IMemoryScope memory, CancellationToken cancellationToken = default)
        {
            if (settings.FailOpen)
            {
                throw new IOException("open failed");
            }

            settings.ReaderOpened();
            settings.Opened.TrySetResult();
            return new(new TestReader(settings, baseValue));
        }
    }

    private sealed class TestReader(StreamSettings settings, int baseValue) : IResourceStreamReader<int>
    {
        private int _position;
        private bool _hasSought;

        public bool CanSeek => settings.CanSeek;

        public async ValueTask<int> ReadAsync(Memory<int> destination, CancellationToken cancellationToken = default)
        {
            settings.ReadStarted();
            if (_position >= settings.PauseAt && !_hasSought)
            {
                settings.Paused.TrySetResult();
                try
                {
                    await settings.Continue.Task.WaitAsync(cancellationToken);
                }
                finally
                {
                    settings.PauseExited.TrySetResult();
                }
            }

            cancellationToken.ThrowIfCancellationRequested();
            if (_position >= settings.FailReadAt)
            {
                throw new IOException("read failed");
            }

            int count = Math.Min(Math.Min(destination.Length, settings.ReadLimit), settings.Length - _position);
            for (int index = 0; index < count; index++)
            {
                destination.Span[index] = baseValue + _position++;
            }

            settings.ElementsProduced(count);
            return count;
        }

        public ValueTask SeekAsync(ulong elementOffset, CancellationToken cancellationToken = default)
        {
            if (settings.FailSeek)
            {
                throw new IOException("seek failed");
            }

            _position = checked((int)elementOffset);
            _hasSought = true;
            settings.SeekCompleted();
            return ValueTask.CompletedTask;
        }

        public async ValueTask DisposeAsync()
        {
            if (settings.DisposeGate is not null)
            {
                await settings.DisposeGate.Task;
            }

            if (settings.FailDisposal())
            {
                throw new IOException("dispose failed");
            }

            settings.ReaderDisposed();
        }
    }
}
