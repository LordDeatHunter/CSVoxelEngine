using System;
using System.Collections.Generic;
using System.Threading.Tasks;

namespace VoxelEngine.WorldGen.Structures;

/// <summary>
/// Runs structure searches off the main thread: a cold <see cref="StructureLocator"/> search may build many site verdicts
/// (a volcano's scans every column of a crater), tens to hundreds of milliseconds that would stall a frame or a server
/// tick. <see cref="Run{T}"/> starts a search on the thread pool; <see cref="Poll"/>, called once a frame on the main
/// thread, hands each finished one to its completion there, in the order they were started. A search must read only
/// worldgen and what it captured (worldgen is a pure, thread-safe function of position and seed). The world's teardown
/// waits for the searches still running (<see cref="Stop"/>) before the seed may change.
/// </summary>
public sealed class StructureSearches
{
    private abstract class Pending
    {
        public abstract Task Task { get; }
        public abstract void Complete();
    }

    private sealed class Pending<T>(Task<T> task, Action<T> done, Action? failed) : Pending
    {
        public override Task Task => task;

        public override void Complete()
        {
            if (task.IsCompletedSuccessfully)
            {
                done(task.Result);
                return;
            }
            Log.Warn($"Structure search failed: {task.Exception?.GetBaseException().Message}");
            failed?.Invoke();
        }
    }

    private readonly List<Pending> _pending = [];
    private bool _stopped;

    /// <summary>How many searches have not been handed to their completion yet.</summary>
    public int Count => _pending.Count;

    /// <summary>Starts <paramref name="search"/> in the background; a later <see cref="Poll"/> on the main thread calls
    /// <paramref name="done"/> with its answer. A failed search is logged and calls <paramref name="failed"/> instead.
    /// After <see cref="Stop"/> nothing starts.</summary>
    public void Run<T>(Func<T> search, Action<T> done, Action? failed = null)
    {
        if (_stopped) return;
        _pending.Add(new Pending<T>(Task.Run(search), done, failed));
    }

    /// <summary>Completes every search that has finished, oldest first, stopping at the first still running so the
    /// completions keep their start order. Main thread.</summary>
    public void Poll()
    {
        var finished = 0;
        while (finished < _pending.Count && _pending[finished].Task.IsCompleted) finished++;
        if (finished == 0) return;
        var ready = _pending.GetRange(0, finished);
        _pending.RemoveRange(0, finished);
        foreach (var pending in ready) pending.Complete();
    }

    /// <summary>Waits up to <paramref name="timeout"/> for every search, then completes them (a test, or a caller that
    /// must have the answers now). True when all of them finished.</summary>
    public bool Drain(TimeSpan timeout)
    {
        var all = WaitAll(timeout);
        Poll();
        return all;
    }

    /// <summary>Stops taking searches and waits up to <paramref name="timeout"/> for those running, dropping their
    /// completions (the world is going away). True when none outlived the wait.</summary>
    public bool Stop(TimeSpan timeout)
    {
        _stopped = true;
        var all = WaitAll(timeout);
        // One still running stays listed, so a later Stop waits for it again
        if (all) _pending.Clear();
        return all;
    }

    private bool WaitAll(TimeSpan timeout)
    {
        if (_pending.Count == 0) return true;
        var tasks = _pending.ConvertAll(p => p.Task).ToArray();
        try
        {
            return Task.WaitAll(tasks, timeout);
        }
        catch (AggregateException)
        {
            // A failed search counts as finished; its completion logs it
            return true;
        }
    }
}
