using System.Collections.Concurrent;

namespace Ruedi.Platform;

/// <summary>
/// A dedicated single-threaded-apartment thread. Shell COM objects (IShellItem & co.) are created,
/// used and released on this thread so they never block the UI thread.
/// </summary>
public sealed class StaWorker : IDisposable
{
    /// <summary>How long <see cref="Dispose"/> waits for the work in progress (one icon, say) before giving up.</summary>
    private static readonly TimeSpan ShutdownTimeout = TimeSpan.FromSeconds(1);

    private readonly BlockingCollection<WorkItem> _queue = new();
    private readonly Thread _thread;
    private volatile bool _disposed;

    public StaWorker(string name)
    {
        _thread = new Thread(Run) { IsBackground = true, Name = name };
        _thread.SetApartmentState(ApartmentState.STA);
        _thread.Start();
    }

    /// <summary>Runs <paramref name="work"/> on the thread; after <see cref="Dispose"/> the task fails instead.</summary>
    public Task<T> InvokeAsync<T>(Func<T> work)
    {
        var tcs = new TaskCompletionSource<T>(TaskCreationOptions.RunContinuationsAsynchronously);
        var item = new WorkItem(
            () =>
            {
                try
                {
                    tcs.SetResult(work());
                }
#pragma warning disable CA1031 // Any failure belongs to the caller: it's handed over through the task.
                catch (Exception ex)
#pragma warning restore CA1031
                {
                    tcs.SetException(ex);
                }
            },
            () => tcs.TrySetException(new ObjectDisposedException(nameof(StaWorker))));

        try
        {
            if (!_disposed && _queue.TryAdd(item))
            {
                return tcs.Task;
            }
        }
        catch (Exception ex) when (ex is InvalidOperationException or ObjectDisposedException)
        {
            // Adding was completed or the queue disposed meanwhile: same as disposed.
        }

        item.Abandon();
        return tcs.Task;
    }

    private void Run()
    {
        foreach (var item in _queue.GetConsumingEnumerable())
        {
            // Once disposed, what is still queued is failed instead of run, so shutting down never waits for it.
            if (_disposed)
            {
                item.Abandon();
            }
            else
            {
                item.Run();
            }
        }
    }

    /// <summary>
    /// Fails the queued work, lets the work in progress finish and ends the thread. The queue is released once the
    /// thread has ended; if the work in progress takes too long, the (background) thread ends with the process instead.
    /// </summary>
    public void Dispose()
    {
        if (_disposed)
        {
            return;
        }

        _disposed = true;
        _queue.CompleteAdding();
        if (Thread.CurrentThread != _thread && _thread.Join(ShutdownTimeout))
        {
            _queue.Dispose();
        }
    }

    /// <summary>One piece of queued work: <see cref="Run"/> does it, <see cref="Abandon"/> fails its task instead.</summary>
    private sealed record WorkItem(Action Run, Action Abandon);
}
