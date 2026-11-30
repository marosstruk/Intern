using System;
using System.Runtime.InteropServices;

namespace Intern.Internal;

/// <summary>
/// Owns every weak GC handle a weak interner allocates, and recycles the handles of collected entries.
/// </summary>
/// <remarks>
/// <para>
/// Readers dereference handles without taking a lock. If a handle were freed while a reader still held a
/// stale table, the reader could dereference a freed handle that the runtime had already handed to
/// unrelated code. So handles are never freed while the interner is alive. A handle whose target was
/// collected goes back on a free list and is re-pointed at a new value. A reader that races with this sees
/// either <see langword="null"/> or a different live <typeparamref name="T"/>, and the equality check
/// rejects the latter unless it is the canonical value. The number of handles is bounded by the peak number
/// of entries.
/// </para>
/// <para>
/// All handles are freed by the finalizer, which can only run once the owning interner, and therefore every
/// reader, is gone. All members except the finalizer must be called under the owning interner's lock.
/// </para>
/// </remarks>
internal sealed class WeakHandleStore<T>
    where T : class
{
    private WeakGCHandle<T>[] _all = new WeakGCHandle<T>[HashHelpers.MinCapacity];
    private int _allCount;
    private WeakGCHandle<T>[] _free = [];
    private int _freeCount;

    public WeakGCHandle<T> Rent(T target)
    {
        if (_freeCount > 0)
        {
            WeakGCHandle<T> recycled = _free[--_freeCount];
            recycled.SetTarget(target);
            return recycled;
        }

        if (_allCount == _all.Length)
        {
            Array.Resize(ref _all, _all.Length * 2);
        }

        var handle = new WeakGCHandle<T>(target);
        _all[_allCount++] = handle;
        return handle;
    }

    public void Return(WeakGCHandle<T> handle)
    {
        if (_freeCount == _free.Length)
        {
            Array.Resize(ref _free, Math.Max(HashHelpers.MinCapacity, _free.Length * 2));
        }

        _free[_freeCount++] = handle;
    }

    ~WeakHandleStore()
    {
        for (int i = 0; i < _allCount; i++)
        {
            _all[i].Dispose();
        }
    }
}
