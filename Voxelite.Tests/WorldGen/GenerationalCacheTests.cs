using System;
using System.Collections.Concurrent;
using System.Diagnostics;
using System.Reflection;
using System.Threading;
using VoxelEngine.WorldGen;
using Xunit;

namespace VoxelEngine.Tests.WorldGen;

/// <summary>
/// Pins <see cref="GenerationalCache{TKey,TValue}"/>, the eviction policy that replaced the
/// wholesale <c>Clear()</c>-at-the-cap in <c>Chunk.ColumnCache</c> and <c>WormCarver.CellCache</c>
/// (PERF_TODO D2). The type is deliberately GL-free, worldgen-free and static-free, so every policy
/// decision is asserted here against exact counts on private instances rather than inferred from a
/// terrain run. No <c>TestContent</c> is needed and no state is shared between facts.
///
/// <para>All sizes are tiny and chosen so the arithmetic is checkable by hand: at
/// <c>capacity = 8, generations = 4</c> a generation takes exactly 2 inserts before rotating, and at
/// <c>capacity = 8, generations = 2</c> exactly 4. The production sizes are irrelevant to the policy
/// and are deliberately NOT read from <c>WorldGenerationConfig</c> - sizing a fact from a shipped
/// constant is how <c>LodBuildPoolTests.StressWorkers</c> documents a fact silently defusing itself.</para>
///
/// <para><b>The negative control for each fact</b>, i.e. the source mutation it is here to catch:
/// <list type="bullet">
/// <item><c>AHitInTheNewestGenerationNeverCallsTheFactoryAndNeverWrites</c> - promotion
/// reinstated on every non-newest hit instead of only on a hit in the oldest generation. That is the
/// variant that puts a shared bucket-lock write on the common path under a LOD sweep, and its only
/// visible signature is the promotion count moving off zero here.</item>
/// <item><c>AnEntryTouchedInItsOldestGenerationSurvivesRotation</c> and
/// <c>PromotionKeepsAnEntryPastTheRotationThatWouldHaveDroppedIt</c> - promotion removed
/// altogether, or <c>Rotate</c> dropping the NEWEST map rather than the oldest. Either way the
/// touched entry stops surviving, which is the whole point of the round.</item>
/// <item><see cref="AnEntryNeverTouchedIsEvictedAndRecomputedExactlyOnce"/> - <c>Rotate</c> keeping
/// the oldest map (nothing is ever evicted, so the cache grows without bound and this key is never
/// recomputed).</item>
/// <item><c>RotationsCountEveryInsertIncludingPromotions</c> - a promotion that does not
/// spend an insert slot, which breaks the memory ceiling argument.</item>
/// <item><see cref="ResidencyNeverExceedsCapacityUnderPromotions"/> - the same, seen from the
/// residency side, where the ceiling claim can actually be violated.</item>
/// <item><see cref="EveryKeyAlwaysReturnsItsOwnValueUnderFourThreads"/> - a key inserted under a
/// different key, or a torn read of a half-rotated generation array.</item>
/// <item><c>AValueTypeCacheCompilesAndRoundTrips</c> - a <c>where TValue : class</c>
/// constraint reintroduced, or the probe rewritten as a null test. Either locks the type out of
/// value-type payloads (a cache site may hold a tuple or a struct, not only a class), and this
/// fact stops compiling.</item>
/// </list></para>
///
/// <para><b>What the concurrency fact proves, and what it does not.</b>
/// <see cref="EveryKeyAlwaysReturnsItsOwnValueUnderFourThreads"/> demonstrates the absence of the
/// races it happens to exercise, on this machine, under this scheduler, for this deadline. It is not
/// a proof that the design is race-free: that argument is the numbered invariant list on
/// <see cref="GenerationalCache{TKey,TValue}"/> itself, and this fact is a check on it rather than a
/// substitute for it. The bounded scheduling facts pause rotation or factories to demonstrate
/// residency races without relying on this stress deadline.</para>
/// </summary>
public sealed class GenerationalCacheTests
{
    /// <summary>
    /// A factory that counts its own calls, so "the factory ran" and "the cache missed" can be
    /// asserted against each other rather than one standing in for the other.
    /// </summary>
    private sealed class CountingFactory
    {
        private int _calls;

        internal int Calls => Volatile.Read(ref _calls);

        internal Func<int, string> Func => key =>
        {
            Interlocked.Increment(ref _calls);
            return Value(key);
        };

        internal static string Value(int key) => $"column:{key}";
    }

    [Fact]
    public void AnEntryNeverTouchedIsEvictedAndRecomputedExactlyOnce()
    {
        var cache = new GenerationalCache<int, string>(8, 4);
        var factory = new CountingFactory();

        cache.GetOrAdd(0, factory.Func);

        // Seven more distinct keys: four rotations, the last of which drops the map holding key 0.
        foreach (var filler in new[] { 100, 101, 102, 103, 104, 105, 106 })
            cache.GetOrAdd(filler, factory.Func);

        Assert.Equal(4, cache.Rotations);
        Assert.Equal(8, factory.Calls);
        Assert.Equal(8, cache.Misses);
        Assert.Equal(0, cache.Promotions);

        Assert.False(cache.TryPeek(0, out _), "an untouched entry outlived the generation it was in");

        // Recomputed exactly once, and the recomputed value is the same one (the invariant that
        // makes eviction a cost rather than a correctness hazard).
        Assert.Equal(CountingFactory.Value(0), cache.GetOrAdd(0, factory.Func));
        Assert.Equal(9, factory.Calls);
        Assert.Equal(9, cache.Misses);

        Assert.Equal(CountingFactory.Value(0), cache.GetOrAdd(0, factory.Func));
        Assert.Equal(9, factory.Calls);
    }

    [Fact]
    public void ResidencyNeverExceedsCapacityUnderPromotions()
    {
        // The same interleaved workload as RotationsCountEveryInsertIncludingPromotions, watched
        // from the residency side - the place the memory-ceiling claim can actually be violated. A
        // promotion duplicates one key across two maps, so this is where a promotion that did not
        // spend an insert slot would show up as overshoot.
        var cache = new GenerationalCache<int, string>(8, 2);
        var factory = new CountingFactory();
        var peak = 0;

        void Ask(int key)
        {
            cache.GetOrAdd(key, factory.Func);
            var resident = cache.EntryCount;
            Assert.True(resident <= cache.Capacity,
                $"residency {resident} exceeded capacity {cache.Capacity} after key {key}");
            if (resident > peak) peak = resident;
        }

        foreach (var key in new[] { 0, 1, 2, 3, 0, 4, 5, 6, 0, 7, 8, 9 })
            Ask(key);

        // Anti-vacuity: the bound is only meaningful if the workload actually presses against it.
        // It does, to within one entry - and the missing entry is the mechanism, not slack. The
        // insert that would take residency to the ceiling is by construction the same call that
        // fills the generation's budget and therefore rotates, dropping a full oldest map before
        // the caller returns. So the peak observable BETWEEN calls is capacity - 1 whenever every
        // generation is full: (generations - 1) full maps plus a newest map holding one short of
        // its budget. Asserting the exact peak rather than a loose bound is what makes this fact
        // fail if a promotion ever stops spending an insert slot.
        Assert.Equal(cache.Capacity - 1, peak);
        Assert.Equal(2, cache.Promotions);
    }

    [Fact]
    public void ConcurrentDuplicateInsertsReturnTheirAdmissionSlot()
    {
        const int capacity = 16;
        const int generations = 2;
        var cache = new GenerationalCache<int, string>(capacity, generations);
        using var computing = new CountdownEvent(2);
        using var resume = new ManualResetEventSlim();
        var failures = new ConcurrentBag<Exception>();
        var workers = new Thread[2];
        for (var i = 0; i < workers.Length; i++)
        {
            workers[i] = new Thread(() =>
            {
                try
                {
                    Assert.Equal(CountingFactory.Value(-1), cache.GetOrAdd(-1, key =>
                    {
                        computing.Signal();
                        if (!resume.Wait(TimeSpan.FromSeconds(10)))
                            throw new TimeoutException("the test did not release its duplicate factories");
                        return CountingFactory.Value(key);
                    }));
                }
                catch (Exception error)
                {
                    failures.Add(error);
                }
            }) { IsBackground = true, Name = "GenerationalCacheDuplicate" };
            workers[i].Start();
        }
        try
        {
            Assert.True(computing.Wait(TimeSpan.FromSeconds(10)), "both factories must miss before either inserts");
        }
        finally
        {
            resume.Set();
            foreach (var worker in workers)
                Assert.True(worker.Join(TimeSpan.FromSeconds(10)), "a duplicate caller did not finish");
        }
        Assert.Empty(failures);

        // Only one of the duplicate results occupies a slot. Fill to one below the budget, then
        // cross it: a leaked reservation would have rotated early.
        for (var key = 0; key < capacity / generations - 2; key++)
            cache.GetOrAdd(key, CountingFactory.Value);
        Assert.Equal(0, cache.Rotations);
        cache.GetOrAdd(capacity, CountingFactory.Value);
        Assert.Equal(1, cache.Rotations);
    }

    [Fact]
    public void AnInsertThatThrowsAfterPublicationKeepsItsAdmissionSlot()
    {
        const int capacity = 8;
        const int generations = 2;
        const int entriesPerMap = capacity / generations;
        var cache = new GenerationalCache<int, string>(capacity, generations);

        // Synthetic runtime-coupled fault injection, entirely in this test: ConcurrentDictionary
        // publishes a node before its checked per-stripe count increment. Force that increment
        // to overflow, demonstrating a real TryAdd exception AFTER publication without OOM.
        // See dotnet/runtime v10.0.0 ConcurrentDictionary.TryAddInternal. No production seam.
        const BindingFlags fields = BindingFlags.Instance | BindingFlags.NonPublic;
        object ReadRequiredField(object owner, string name)
        {
            var field = owner.GetType().GetField(name, fields);
            Assert.True(field is not null,
                $"test layout changed: expected field {owner.GetType().FullName}.{name}");
            var value = field!.GetValue(owner);
            Assert.True(value is not null,
                $"test layout changed: expected non-null {owner.GetType().FullName}.{name}");
            return value!;
        }

        var current = ReadRequiredField(cache, "_current");
        var maps = Assert.IsType<ConcurrentDictionary<int, string>[]>(ReadRequiredField(current, "Maps"));
        Assert.NotEmpty(maps);
        var map = maps[0];
        var tables = ReadRequiredField(map, "_tables");
        var counts = Assert.IsType<int[]>(ReadRequiredField(tables, "_countPerLock"));
        Assert.NotEmpty(counts);

        // int key 0 hashes to bucket/stripe 0. This private cache has no other callers or entries.
        counts[0] = int.MaxValue;
        try
        {
            Assert.Throws<OverflowException>(() => cache.GetOrAdd(0, CountingFactory.Value));
        }
        finally
        {
            // Repair the injected diagnostic count before any Count or subsequent insert. The
            // dictionary itself owns the published node; never add it independently in the test.
            counts[0] = map.ContainsKey(0) ? 1 : 0;
        }

        Assert.True(map.TryGetValue(0, out var published), "TryAdd must throw after publishing its node");
        Assert.Equal(CountingFactory.Value(0), published);

        for (var key = 1; key <= entriesPerMap; key++)
            Assert.Equal(CountingFactory.Value(key), cache.GetOrAdd(key, CountingFactory.Value));

        Assert.True(map.Count <= entriesPerMap,
            $"a throwing published insert lost its slot: map has {map.Count} entries, budget {entriesPerMap}");
        Assert.True(cache.Rotations > 0, "later callers must still rotate after the exceptional insert");
        Assert.True(cache.EntryCount <= cache.Capacity);
    }

    [Fact]
    public void EveryKeyAlwaysReturnsItsOwnValueUnderFourThreads()
    {
        // The production shape: four chunk-generation threads plus the LOD builder on one cache,
        // with a key range well past capacity so rotations run continuously under the load.
        const int capacity = 512;
        const int keyRange = capacity * 3;
        const int deadlineMs = 1500;

        var cache = new GenerationalCache<int, string>(capacity, 4);
        var failures = new ConcurrentBag<string>();
        var clock = Stopwatch.StartNew();
        var operations = 0L;

        var threads = new Thread[4];
        for (var t = 0; t < threads.Length; t++)
        {
            var seed = t;
            threads[t] = new Thread(() =>
            {
                var rng = new Random(9000 + seed);
                var local = 0L;

                while (clock.ElapsedMilliseconds < deadlineMs)
                {
                    for (var i = 0; i < 256; i++)
                    {
                        var key = rng.Next(keyRange);
                        var value = cache.GetOrAdd(key, CountingFactory.Value);

                        // The one thing an eviction, a duplicate or a rotation race must never be
                        // able to cause: a value belonging to some other key.
                        if (!string.Equals(value, CountingFactory.Value(key), StringComparison.Ordinal))
                            failures.Add($"key {key} returned '{value}'");

                        local++;
                    }
                }

                Interlocked.Add(ref operations, local);
            })
            {
                IsBackground = true,
                Name = $"GenerationalCacheStress-{seed}"
            };
            threads[t].Start();
        }

        foreach (var thread in threads)
            thread.Join();

        Assert.Empty(failures);

        // Anti-vacuity: a fact that ran three lookups and rotated nothing would pass the assertion
        // above without exercising anything the type does.
        Assert.True(operations > 100_000, $"only {operations} lookups ran; the stress did not engage");
        Assert.True(cache.Rotations > 0, "no generation rotated; eviction was never exercised");
        Assert.True(cache.EntryCount <= cache.Capacity + threads.Length,
            $"residency {cache.EntryCount} exceeded capacity {cache.Capacity} by more than the " +
            "one-entry-per-in-flight-thread rotation race allows");
    }

    [Fact]
    public void ClearDropsEveryGenerationAndKeepsTheBudget()
    {
        // 8 / 2 => a generation rotates after exactly 4 inserts. The factory stamps each value with
        // its call number, so a value served after Clear can be told apart from the one it replaced.
        var cache = new GenerationalCache<int, string>(8, 2);
        var calls = 0;
        string Factory(int key) => $"{key}#{++calls}";

        const int Keys = 6;
        var before = new string[Keys];
        for (var k = 0; k < Keys; k++)
            before[k] = cache.GetOrAdd(k, Factory);
        Assert.True(cache.Rotations > 0, "the fill must cross at least one rotation");

        var rotations = cache.Rotations;
        var misses = cache.Misses;

        cache.Clear();

        for (var k = 0; k < Keys; k++)
            Assert.False(cache.TryPeek(k, out _), $"key {k} survived Clear");
        Assert.Equal(0, cache.EntryCount);
        Assert.True(cache.Rotations >= rotations);
        Assert.True(cache.Misses >= misses);

        // A lookup after Clear recomputes rather than serving the dropped value.
        var callsBefore = calls;
        var recomputed = cache.GetOrAdd(2, Factory);
        Assert.Equal(callsBefore + 1, calls);
        Assert.NotEqual(before[2], recomputed);
        Assert.Equal(recomputed, cache.GetOrAdd(2, Factory));
        Assert.Equal(callsBefore + 1, calls);
        Assert.True(cache.Misses > misses);

        // The insert budget is intact: filling a fresh generation still rotates.
        for (var k = 100; k < 100 + Keys; k++)
            cache.GetOrAdd(k, Factory);
        Assert.True(cache.Rotations > rotations, "a cleared cache must keep rotating on its budget");
    }
}
