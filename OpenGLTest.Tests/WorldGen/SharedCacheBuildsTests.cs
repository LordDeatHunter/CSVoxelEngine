using System;
using System.Threading;
using VoxelEngine.WorldGen;
using Xunit;

namespace VoxelEngine.Tests.WorldGen;

/// <summary>
/// Pins point 12 of <see cref="GenerationalCache{TKey,TValue}"/>: threads that joined <see cref="SharedCacheBuilds"/>
/// build a missed key once between them, threads that did not join keep building their own copy (and never make a
/// joined thread wait), and a build that throws hands its waiters back the plain path. Each fact pins the first
/// build inside its factory and releases it only once the second caller is provably in the state the rule is about,
/// (<c>BeforeSharedWaitForTests</c>), so the outcome never depends on the scheduler's timing.
/// </summary>
public sealed class SharedCacheBuildsTests
{
    private static readonly TimeSpan Deadline = TimeSpan.FromSeconds(10);

    /// <summary>A started worker thread and what its body threw, if anything.</summary>
    private sealed class Worker
    {
        private readonly Thread _thread;
        private Exception? _failure;

        internal Worker(bool joined, Action body)
        {
            _thread = new Thread(() =>
            {
                if (joined) SharedCacheBuilds.JoinOnThisThread();
                try
                {
                    body();
                }
                catch (Exception error)
                {
                    _failure = error;
                }
            }) { IsBackground = true };
            _thread.Start();
        }

        internal Exception? Finish()
        {
            Assert.True(_thread.Join(Deadline), "a worker did not finish");
            return _failure;
        }
    }

    private static void WaitUntil(Func<bool> condition, string what)
    {
        var deadline = DateTime.UtcNow + Deadline;
        while (!condition())
        {
            if (DateTime.UtcNow > deadline) throw new TimeoutException(what);
            Thread.Yield();
        }
    }

    [Fact]
    public void JoinedThreadsMissingOneKeyTogetherBuildItOnce()
    {
        var cache = new GenerationalCache<int, object>(16, 2);
        using var started = new ManualResetEventSlim();
        using var release = new ManualResetEventSlim();
        var calls = 0;
        object Factory(int key)
        {
            if (Interlocked.Increment(ref calls) == 1)
            {
                started.Set();
                release.Wait(Deadline);
            }
            return new object();
        }

        object? first = null, second = null;
        using var waiting = new ManualResetEventSlim();
        cache.BeforeSharedWaitForTests = waiting.Set;
        var owner = new Worker(true, () => first = cache.GetOrAdd(1, Factory));
        Assert.True(started.Wait(Deadline), "the first build never started");
        var waiter = new Worker(true, () => second = cache.GetOrAdd(1, Factory));
        // The second caller turns to wait on the first one's build rather than starting its own
        Assert.True(waiting.Wait(Deadline), "the second joined caller never waited");
        release.Set();

        Assert.Null(owner.Finish());
        Assert.Null(waiter.Finish());
        Assert.Equal(1, calls);
        Assert.Same(first, second);
        Assert.Equal(1, cache.Misses);
        Assert.Equal(1, cache.SharedMisses);
    }

    [Fact]
    public void WaitersShareTheHelpStepsAndStillTakeTheOwnersValue()
    {
        var cache = new GenerationalCache<int, object>(16, 2);
        using var started = new ManualResetEventSlim();
        using var release = new ManualResetEventSlim();
        var calls = 0;
        object Factory(int key)
        {
            Interlocked.Increment(ref calls);
            started.Set();
            release.Wait(Deadline);
            return new object();
        }

        // The build ends only once both waiters have run out of steps
        var runs = new int[5];
        var idle = 0;
        bool Help(int key, int step)
        {
            if (step < runs.Length)
            {
                Interlocked.Increment(ref runs[step]);
                return true;
            }

            if (Interlocked.Increment(ref idle) == 2) release.Set();
            return false;
        }

        object? first = null, second = null, third = null;
        var owner = new Worker(true, () => first = cache.GetOrAdd(1, Factory, Help));
        Assert.True(started.Wait(Deadline), "the first build never started");
        var one = new Worker(true, () => second = cache.GetOrAdd(1, Factory, Help));
        var two = new Worker(true, () => third = cache.GetOrAdd(1, Factory, Help));

        Assert.Null(owner.Finish());
        Assert.Null(one.Finish());
        Assert.Null(two.Finish());
        Assert.All(runs, count => Assert.Equal(1, count));
        Assert.Equal(1, calls);
        Assert.Same(first, second);
        Assert.Same(first, third);
    }

    [Theory]
    [InlineData(false, true)]
    [InlineData(true, false)]
    public void AThreadThatNeverJoinedNeitherWaitsNorIsWaitedFor(bool firstJoined, bool secondJoined)
    {
        var cache = new GenerationalCache<int, object>(16, 2);
        var calls = 0;
        object Factory(int key)
        {
            // The first build holds until a second one has started beside it: it never ends if either caller waits
            if (Interlocked.Increment(ref calls) == 1)
                WaitUntil(() => Volatile.Read(ref calls) >= 2, "the second caller never built its own copy");
            return new object();
        }

        var first = new Worker(firstJoined, () => cache.GetOrAdd(1, Factory));
        WaitUntil(() => Volatile.Read(ref calls) >= 1, "the first build never started");
        var second = new Worker(secondJoined, () => cache.GetOrAdd(1, Factory));

        Assert.Null(first.Finish());
        Assert.Null(second.Finish());
        Assert.Equal(2, calls);
        Assert.Equal(0, cache.SharedMisses);
    }

    [Fact]
    public void AFailedBuildLeavesItsWaitersToBuildTheirOwn()
    {
        var cache = new GenerationalCache<int, string>(16, 2);
        using var started = new ManualResetEventSlim();
        using var release = new ManualResetEventSlim();
        var calls = 0;
        string Factory(int key)
        {
            if (Interlocked.Increment(ref calls) != 1) return "built";
            started.Set();
            release.Wait(Deadline);
            throw new InvalidOperationException("the first build fails");
        }

        string? waited = null;
        using var waiting = new ManualResetEventSlim();
        cache.BeforeSharedWaitForTests = waiting.Set;
        var owner = new Worker(true, () => cache.GetOrAdd(1, Factory));
        Assert.True(started.Wait(Deadline), "the first build never started");
        var waiter = new Worker(true, () => waited = cache.GetOrAdd(1, Factory));
        Assert.True(waiting.Wait(Deadline), "the second joined caller never waited");
        release.Set();

        Assert.IsType<InvalidOperationException>(owner.Finish());
        Assert.Null(waiter.Finish());
        Assert.Equal("built", waited);
        Assert.Equal(2, calls);
        // The waiter's own build is what the cache keeps
        Assert.Equal("built", cache.GetOrAdd(1, Factory));
        Assert.Equal(2, calls);
    }
}
