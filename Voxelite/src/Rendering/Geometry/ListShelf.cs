using System;
using System.Collections.Generic;
using System.Threading;

namespace VoxelEngine.Rendering.Geometry;

/// <summary>
/// The idle lists of one kind (opaque vertices, opaque indices, translucent vertices or translucent indices) of a
/// <see cref="MeshBufferPool"/>, by size class: class k holds lists of at least the rent capacity &lt;&lt; k and under
/// twice that, the last class up to the retention limit. Each thread keeps a few idle lists of every class on its own
/// stack and takes the shared stacks' lock only when its own run dry or fill up, moving half a stack at a time: the
/// mesh workers rent and the main thread returns, so before, every rent and every return queued on one lock (PERF.md
/// G12). The bound stays global: a class never holds more than its cap of idle lists in all, the threads' stacks and
/// the shared one together (an interlocked count), so what a pool keeps alive does not grow with the thread count.
/// </summary>
internal sealed class ListShelf<T>
{
    // A thread's own stack of a class holds up to this share of the class's cap (at least one list)
    private const int LocalShare = 16;

    private readonly int _capacity;
    private readonly long _maxRetained;
    private readonly int[] _caps;
    private readonly int[] _localCaps;
    private readonly int[] _idle;
    private readonly Stack<List<T>>[] _shared;
    private readonly ThreadLocal<Stack<List<T>>[]> _local;
    private readonly object _lock = new();

    /// <param name="capacity">The rent capacity: class 0's smallest list.</param>
    /// <param name="classes">How many size classes.</param>
    /// <param name="caps">Each class's cap on idle lists.</param>
    /// <param name="maxRetained">The largest capacity taken back; a larger list is left to the GC.</param>
    internal ListShelf(int capacity, int classes, Func<int, int> caps, long maxRetained)
    {
        _capacity = capacity;
        _maxRetained = maxRetained;
        _caps = new int[classes];
        _localCaps = new int[classes];
        _idle = new int[classes];
        _shared = new Stack<List<T>>[classes];
        for (var k = 0; k < classes; k++)
        {
            _caps[k] = caps(k);
            _localCaps[k] = Math.Max(1, _caps[k] / LocalShare);
            _shared[k] = new Stack<List<T>>();
        }
        _local = new ThreadLocal<Stack<List<T>>[]>(() =>
        {
            var stacks = new Stack<List<T>>[classes];
            for (var k = 0; k < classes; k++) stacks[k] = new Stack<List<T>>();
            return stacks;
        });
    }

    /// <summary>Idle lists in all classes, on every thread's stack and the shared ones.</summary>
    internal int Idle
    {
        get
        {
            var count = 0;
            for (var k = 0; k < _idle.Length; k++) count += Volatile.Read(ref _idle[k]);
            return count;
        }
    }

    /// <summary>The smallest class whose lists hold <paramref name="count"/> items (the class count when none does).</summary>
    internal int ClassFor(int count)
    {
        var k = 0;
        while (k < _shared.Length && (long)_capacity << k < count) k++;
        return k;
    }

    /// <summary>
    /// An idle list of class <paramref name="from"/> or above, else a new list of exactly that class's size: this
    /// thread's own of that class first, then the smallest shared one (taking a few more of the class along when it
    /// is the one asked for), then this thread's own larger ones.
    /// </summary>
    internal List<T> Rent(int from)
    {
        var local = _local.Value!;
        if (from < local.Length && local[from].Count > 0) return Take(local[from], from);
        lock (_lock)
        {
            for (var k = from; k < _shared.Length; k++)
            {
                var shared = _shared[k];
                if (shared.Count == 0) continue;
                if (k == from) Move(shared, local[k], Math.Min(shared.Count - 1, _localCaps[k] / 2));
                return Take(shared, k);
            }
        }
        for (var k = from + 1; k < local.Length; k++)
            if (local[k].Count > 0) return Take(local[k], k);
        return new List<T>(_capacity << Math.Min(from, 30));
    }

    /// <summary>
    /// Takes back a list by its capacity's class, emptied: one under the rent capacity (an empty-mesh placeholder),
    /// past the retention limit or over its class's cap is left to the GC.
    /// </summary>
    internal void Return(List<T> list)
    {
        if (list.Capacity < _capacity || list.Capacity > _maxRetained) return;
        var k = 0;
        while (k + 1 < _shared.Length && (long)_capacity << (k + 1) <= list.Capacity) k++;
        if (Interlocked.Increment(ref _idle[k]) > _caps[k])
        {
            Interlocked.Decrement(ref _idle[k]);
            return;
        }
        list.Clear();
        var local = _local.Value![k];
        if (local.Count < _localCaps[k])
        {
            local.Push(list);
            return;
        }
        // This thread's stack is full: it goes to the shared one with half of the stack, so the next returns skip the lock
        lock (_lock)
        {
            _shared[k].Push(list);
            Move(local, _shared[k], local.Count - _localCaps[k] / 2);
        }
    }

    private List<T> Take(Stack<List<T>> stack, int k)
    {
        var list = stack.Pop();
        Interlocked.Decrement(ref _idle[k]);
        return list;
    }

    private static void Move(Stack<List<T>> from, Stack<List<T>> to, int count)
    {
        for (var i = 0; i < count; i++) to.Push(from.Pop());
    }
}
