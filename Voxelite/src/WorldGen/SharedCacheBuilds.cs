using System;

namespace VoxelEngine.WorldGen;

/// <summary>
/// Which threads share their <see cref="GenerationalCache{TKey,TValue}"/> misses (PERF G17). A thread that has called
/// <see cref="JoinOnThisThread"/> and misses a key another joined thread is already building waits for that build
/// and takes its value instead of building the same value again; a thread that has not joined computes its own copy,
/// as every thread did before. Only background work joins (the chunk-generation and LOD workers, all
/// <c>BelowNormal</c>, and pool jobs through <see cref="RunJoined{T}"/>): the main thread never waits on a worker, so a frame can never stall behind a starved one.
///
/// <para>Why waiting cannot deadlock: a factory's value, and so the keys it reads, is a pure function of its own key.
/// If building key A needed a key B whose build needed A, one thread alone would recurse forever, so a waits-for
/// cycle between joined threads would mean a build that never ends on one thread either. A thread that waits holds
/// only builds that depend on the one it waits for.</para>
/// </summary>
public static class SharedCacheBuilds
{
    [ThreadStatic] private static bool _joined;

    /// <summary>Whether the calling thread shares its cache misses with the other joined threads.</summary>
    public static bool OnThisThread => _joined;

    /// <summary>Makes the calling thread share its cache misses from now on. Call it first thing in a worker
    /// thread's loop; never on the main thread.</summary>
    public static void JoinOnThisThread() => _joined = true;

    /// <summary>Runs <paramref name="build"/> with the calling thread joined and gives its answer: for one job on a
    /// thread-pool thread, which goes back to the pool as it was.</summary>
    public static T RunJoined<T>(Func<T> build)
    {
        var before = _joined;
        _joined = true;
        try
        {
            return build();
        }
        finally
        {
            _joined = before;
        }
    }
}
