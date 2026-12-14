using System.Collections.Concurrent;

namespace Itch.Flow;

internal sealed class StagePool<T>(Func<T> factory)
    where T : class
{
    private readonly ConcurrentQueue<T> _free = new();
    private int _created;

    public int Created => Volatile.Read(ref _created);

    public T Rent()
    {
        if (_free.TryDequeue(out var item))
        {
            return item;
        }

        Interlocked.Increment(ref _created);
        return factory();
    }

    public void Return(T item) => _free.Enqueue(item);
}
