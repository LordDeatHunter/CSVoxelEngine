using System;
using System.Collections.Generic;
using System.Numerics;

namespace VoxelEngine.Entities.GardenMobs;

/// <summary>
/// The Old Bloom's answer to whoever wears it down from afar: every so often, beside whatever attack it plays, roots come
/// up at fighters who stand out of reach of its stalk (<see cref="GardenBossConfig.BarrageFar"/>). The first disc lies where
/// one stands as it is announced, the next few round that same spot, one after another, so walking off is right and standing
/// still is not. It aims at the spot, never again at the fighter. Those who fight close by neither stop it nor draw it.
/// Authoritative side only; GL-free.
/// </summary>
internal sealed class BloomBarrage(OldBloom bloom, GardenArena arena)
{
    // One fighter's share: the spot, the angle its next root comes up at, how far it turns each time, how many are left
    private record struct Volley(Vector2 Spot, float Angle, float Turn, int Left, float Wait);

    private readonly List<Volley> _volleys = [];
    private float _cooldown = GardenBossConfig.BarrageFirstSeconds;
    private int _turn;

    /// <summary>Whether roots of one are still to be laid or to strike.</summary>
    public bool IsRunning => _volleys.Count > 0 || Lies(GardenMarkKind.RootBarrage);

    /// <summary>One frame while it stands covered, at <paramref name="pace"/> (its dead hearts), against
    /// <paramref name="fighters"/>, none of them while it may call no new one.</summary>
    public void Tick(float deltaTime, int pace, IReadOnlyList<IMobTarget> fighters, Random random)
    {
        _cooldown -= deltaTime;
        for (var i = _volleys.Count - 1; i >= 0; i--) RunOn(i, deltaTime, pace);
        // Its lines of roots take every root its rig has
        if (_cooldown > 0f || IsRunning || Lies(GardenMarkKind.RootSpoke)) return;

        var first = _turn;
        for (var i = 0; i < fighters.Count && _volleys.Count < GardenBossConfig.BarrageFighters; i++)
        {
            var eye = fighters[(first + i) % fighters.Count].Eye;
            var spot = new Vector2(eye.X, eye.Z);
            if (Vector2.Distance(spot, arena.Center) < GardenBossConfig.BarrageFar) continue;
            Lay(spot, pace);
            var round = random.Next(GardenBossConfig.BarrageRoundLeast, GardenBossConfig.BarrageRoundMost + 1);
            _volleys.Add(new Volley(spot, random.NextSingle() * MathF.Tau, MathF.Tau / round, round,
                GardenBossConfig.BarrageGapSeconds));
            // Whoever comes after the last one served is first the next time
            _turn = first + i + 1;
        }
        if (_volleys.Count > 0) _cooldown = GardenBossConfig.At(GardenBossConfig.BarrageSeconds, pace);
    }

    /// <summary>Lays no more of the running one; the roots already marked still come.</summary>
    public void Stop() => _volleys.Clear();

    private void RunOn(int index, float deltaTime, int pace)
    {
        var volley = _volleys[index] with { Wait = _volleys[index].Wait - deltaTime };
        if (volley.Wait <= 0f)
        {
            var (sin, cos) = MathF.SinCos(volley.Angle);
            Lay(volley.Spot + new Vector2(cos, sin) * GardenBossConfig.BarrageRing, pace);
            volley = volley with
            {
                Angle = volley.Angle + volley.Turn, Left = volley.Left - 1, Wait = volley.Wait + GardenBossConfig.BarrageGapSeconds,
            };
        }
        if (volley.Left > 0) _volleys[index] = volley;
        else _volleys.RemoveAt(index);
    }

    private void Lay(Vector2 at, int pace) =>
        bloom.Lay(GardenMark.Disc(GardenMarkKind.RootBarrage, arena.OnFloor(arena.Clamp(at, 0.5f)), GardenBossConfig.WhipRadius,
            GardenBossConfig.At(GardenBossConfig.BarrageAnnounceSeconds, pace)));

    private bool Lies(GardenMarkKind kind)
    {
        for (var i = 0; i < bloom.Marks.Count; i++)
            if (bloom.Marks[i].Kind == kind) return true;
        return false;
    }
}
