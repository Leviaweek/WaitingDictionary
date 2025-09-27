using System.Collections.Concurrent;

namespace WaitingDictionary;

public sealed class WaitingDictionary<TKey, TValue> : Dictionary<TKey, TValue> where TKey : notnull
{
    private readonly Lock _lock = new();
    private readonly ConcurrentDictionary<TKey, ConcurrentQueue<TaskCompletionSource<TValue>>> _waitingTasks = new();

    public async Task<TValue> GetOrWaitAsync(TKey key, CancellationToken cancellationToken)
    {
        if (TryGetValue(key, out var value))
        {
            return value;
        }
        
        var tcs = new TaskCompletionSource<TValue>(TaskCreationOptions.RunContinuationsAsynchronously);
        var taskCompletionSources = _waitingTasks.GetOrAdd(key, _ => []);
        taskCompletionSources.Enqueue(tcs);
        await using var registration = cancellationToken.Register(() => tcs.TrySetCanceled(cancellationToken));
        return await tcs.Task.ConfigureAwait(false);
    }
    
    public new void Add(TKey key, TValue value)
    {
        using var _ = _lock.EnterScope();
        
        if (_waitingTasks.TryRemove(key, out var tcs))
        {
            while (tcs.TryDequeue(out var taskCompletionSource))
            {
                taskCompletionSource.TrySetResult(value);
            }
            return;
        }
        
        base.Add(key, value);
    }
}