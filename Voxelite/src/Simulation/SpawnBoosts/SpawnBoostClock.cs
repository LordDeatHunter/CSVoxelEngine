using System;
using System.Collections.Generic;
using VoxelEngine.Entities;

namespace VoxelEngine.Simulation.SpawnBoosts;

/// <summary>
/// One manager's spawn boosts (<see cref="SpawnBoostRule"/>s) over its players: each player's place is judged at most
/// every <see cref="SpawnBoostConfig.JudgeIntervalSeconds"/>, and each rule that holds there runs a turn timer of its
/// own for that player, so several players are each boosted by their own place. A rule whose place a player left
/// starts its timer over; an immune player (creative, flying) is boosted nowhere. Main thread only.
/// </summary>
public sealed class SpawnBoostClock(IReadOnlyList<SpawnBoostRule> rules)
{
    private sealed class Entry(int rules)
    {
        public SpawnPlace Place;
        public float JudgeIn;
        public readonly float[] Timers = new float[rules];
        public bool Seen;
    }

    private readonly Dictionary<IMobTarget, Entry> _entries = new(ReferenceEqualityComparer.Instance);
    private readonly List<IMobTarget> _gone = [];

    /// <summary>The rules this clock runs.</summary>
    public IReadOnlyList<SpawnBoostRule> Rules { get; } = rules;

    /// <summary>
    /// Advances every player's timers by <paramref name="deltaTime"/> and fills <paramref name="due"/> with the
    /// (player, rule) turns that came round, each only while the player has room for it (<paramref name="living"/>:
    /// how many of the rule's kinds live within its radius of the player, <see cref="SpawnBoostRule.HasRoom"/>).
    /// <paramref name="judge"/> says where a player stands; nothing runs unless <paramref name="allowed"/> (the world's
    /// natural spawning is on).
    /// </summary>
    public void Tick(float deltaTime, IReadOnlyList<IMobTarget> targets, bool allowed,
        Func<IMobTarget, SpawnPlace> judge, Func<SpawnBoostRule, IMobTarget, int> living,
        List<(IMobTarget Target, SpawnBoostRule Rule)> due)
    {
        due.Clear();
        if (Rules.Count == 0) return;
        foreach (var entry in _entries.Values) entry.Seen = false;

        for (var t = 0; t < targets.Count; t++)
        {
            var target = targets[t];
            if (!_entries.TryGetValue(target, out var entry))
                _entries[target] = entry = new Entry(Rules.Count);
            entry.Seen = true;
            if (!allowed || target.IsImmune || target.IsDead)
            {
                entry.Place = SpawnPlace.None;
                Array.Clear(entry.Timers);
                continue;
            }

            entry.JudgeIn -= deltaTime;
            if (entry.JudgeIn <= 0f)
            {
                entry.JudgeIn = SpawnBoostConfig.JudgeIntervalSeconds;
                entry.Place = judge(target);
            }

            for (var r = 0; r < Rules.Count; r++)
            {
                var rule = Rules[r];
                if (!rule.AppliesAt(entry.Place))
                {
                    entry.Timers[r] = 0f;
                    continue;
                }
                entry.Timers[r] += deltaTime;
                if (entry.Timers[r] < rule.IntervalSeconds) continue;
                entry.Timers[r] = 0f;
                if (rule.HasRoom(living(rule, target))) due.Add((target, rule));
            }
        }

        // A player who left forgets their timers
        _gone.Clear();
        foreach (var (target, entry) in _entries)
            if (!entry.Seen) _gone.Add(target);
        foreach (var target in _gone) _entries.Remove(target);
    }

    /// <summary>The place <paramref name="target"/> was last judged in (none for a player this clock has not seen).</summary>
    public SpawnPlace PlaceOf(IMobTarget target) =>
        _entries.TryGetValue(target, out var entry) ? entry.Place : SpawnPlace.None;
}
