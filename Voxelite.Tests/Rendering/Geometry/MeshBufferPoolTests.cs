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
