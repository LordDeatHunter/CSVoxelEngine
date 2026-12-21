using System;
using System.Collections.Concurrent;
using System.Collections.Generic;
using System.Linq;
using System.Threading;
using System.Threading.Tasks;
using VoxelEngine.Data;
using VoxelEngine.Rendering.Geometry;
using Xunit;

namespace VoxelEngine.Tests.Rendering.Geometry;

/// <summary>
/// The pool's threading rules: the mesh workers rent and the main thread returns, each thread through its own small
/// stacks over shared ones, and the idle lists a class keeps stay under the pool's cap on all threads together.
/// </summary>
public sealed class MeshBufferPoolTests
{
    // Runs on a thread of its own (not a pool thread the test thread could share stacks with)
    private static T OnNewThread<T>(Func<T> work)
    {
        T result = default!;
        var thread = new Thread(() => result = work());
        thread.Start();
        thread.Join();
        return result;
    }

    [Fact]
    public void ListsReturnedOnOneThreadServeRentsOnAnother()
    {
        const int lists = 64;
        var pool = new MeshBufferPool(maxPooled: lists);
        var returned = Enumerable.Range(0, lists).Select(_ => pool.RentVertices()).ToList();
        foreach (var list in returned) pool.Return(list, pool.RentIndices(), [], []);

        var rented = OnNewThread(() => Enumerable.Range(0, lists).Select(_ => pool.RentVertices()).ToList());

        // The returning thread keeps only a small share for itself: most of what it gave back reaches the worker
        var reused = rented.Count(list => returned.Any(r => ReferenceEquals(r, list)));
        Assert.True(reused > lists / 2, $"{reused} of {lists} returned lists reached the other thread");
    }

    [Fact]
    public void ConcurrentReturnsNeverKeepMoreIdleListsThanTheCap()
    {
        const int cap = 16;
        var pool = new MeshBufferPool(maxPooled: cap, maxPooledTranslucent: cap, sizeClasses: 1);
        var batches = Enumerable.Range(0, 4)
            .Select(_ => Enumerable.Range(0, cap * 2).Select(_ => (pool.RentVertices(), pool.RentIndices(),
                pool.RentTranslucentVertices(), pool.RentTranslucentIndices())).ToList())
            .ToList();
        // Translucent lists come back only when they drew something
        foreach (var batch in batches)
        foreach (var (_, _, tv, ti) in batch)
        {
            tv.Add(default);
            ti.Add(0);
        }

        var threads = batches.Select(batch => new Thread(() =>
        {
            foreach (var (v, i, tv, ti) in batch) pool.Return(v, i, tv, ti);
        })).ToList();
        threads.ForEach(t => t.Start());
        threads.ForEach(t => t.Join());

        Assert.Equal(cap, pool.PooledVertexLists);
        Assert.Equal(cap, pool.PooledTranslucentVertexLists);
    }

    [Fact]
    public void EachThreadBuildsInItsOwnScratchAndGetsItBack()
    {
        var pool = new MeshBufferPool();
        var mine = pool.RentBuildScratch();
        var theirs = OnNewThread(pool.RentBuildScratch);
        Assert.NotSame(mine.Vertices, theirs.Vertices);
        Assert.NotSame(mine.Indices, theirs.Indices);

        mine.Vertices.Add(default);
        var (vertices, _) = pool.TakeBuilt(mine.Vertices, mine.Indices);
        Assert.Single(vertices);

        // The scratch went back to this thread, emptied, and the next build here reuses it as it is
        var again = pool.RentBuildScratch();
        Assert.Same(mine.Vertices, again.Vertices);
        Assert.Same(mine.Indices, again.Indices);
        Assert.Empty(again.Vertices);
    }

    [Fact]
    public async Task ConcurrentRentersNeverShareAListAndTheIdleListsStayUnderTheCap()
    {
        const int cap = 32;
        var pool = new MeshBufferPool(maxPooled: cap, sizeClasses: 1);
        var held = new ConcurrentDictionary<List<Vertex>, bool>(ReferenceEqualityComparer.Instance);
        var returns = new ConcurrentQueue<(List<Vertex>, List<uint>)>();
        var failures = 0;

        // Four workers rent (as the mesh workers do) while one thread returns everything they finish with (as the
        // main thread does); every seventh rent is past the one class, so it is made new and left to the GC
        var done = 0;
        var workers = Enumerable.Range(0, 4).Select(_ => Task.Factory.StartNew(() =>
        {
            for (var n = 0; n < 2000; n++)
            {
                var (vertices, indices) = pool.RentBuilt(n % 7 == 0 ? MeshBufferPool.VertexCapacity * 3 : 10, 10);
                if (!held.TryAdd(vertices, true)) Interlocked.Increment(ref failures);
                vertices.Add(default);
                returns.Enqueue((vertices, indices));
            }
            Interlocked.Increment(ref done);
        }, TaskCreationOptions.LongRunning)).ToArray();
        var returner = Task.Factory.StartNew(() =>
        {
            while (Volatile.Read(ref done) < workers.Length || !returns.IsEmpty)
            {
                if (!returns.TryDequeue(out var pair)) continue;
                held.TryRemove(pair.Item1, out _);
                pool.Return(pair.Item1, pair.Item2, [], []);
            }
        }, TaskCreationOptions.LongRunning);
        await Task.WhenAll([.. workers, returner]);

        Assert.Equal(0, failures);
        Assert.InRange(pool.PooledVertexLists, 1, cap);
    }
}
