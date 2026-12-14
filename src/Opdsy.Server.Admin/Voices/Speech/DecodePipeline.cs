using System.Collections.Concurrent;

namespace Opdsy.Server.Admin.Voices.Speech;

/// <summary>
/// Runs a decode step on its own thread, in order, so the producer can keep generating meanwhile.
/// </summary>
internal sealed class DecodePipeline<T> : IDisposable
{
    private readonly BlockingCollection<T> _queue = new();
    private readonly Task _worker;
    private volatile bool _abandoned;
    private bool _disposed;

    public DecodePipeline(Action<T> decode)
    {
        _worker = Task.Factory.StartNew(
            () =>
            {
                foreach (var item in _queue.GetConsumingEnumerable())
                {
                    if (!_abandoned)
                    {
                        decode(item);
                    }
                }
            },
            CancellationToken.None,
            TaskCreationOptions.LongRunning,
            TaskScheduler.Default);
    }

    public void Add(T item)
    {
        if (_worker.IsFaulted)
        {
            _worker.GetAwaiter().GetResult();
        }

        _queue.Add(item);
    }

    /// <summary>Waits for every queued item to be decoded and rethrows any decode failure.</summary>
    public void Complete()
    {
        _queue.CompleteAdding();
        _worker.GetAwaiter().GetResult();
    }

    public void Dispose()
    {
        if (_disposed)
        {
            return;
        }

        _disposed = true;
        if (!_queue.IsAddingCompleted)
        {
            _abandoned = true;
            _queue.CompleteAdding();
        }

        try
        {
            _worker.Wait();
        }
        catch (AggregateException)
        {
            // The producer is already unwinding with its own exception; Complete reports decode failures.
        }

        _queue.Dispose();
    }
}
