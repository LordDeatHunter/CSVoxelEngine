using System;
using System.Collections.Generic;
using System.Numerics;
using VoxelEngine.Entities;
using VoxelEngine.Entities.Dinosaurs;
using VoxelEngine.Entities.Wildlife;

namespace VoxelEngine.Simulation.Dinosaurs;

/// <summary>
/// The raptors' pack hunt: every <see cref="RaptorConfig.BriefSeconds"/> it finds who stands with whom (raptors within
/// <see cref="RaptorConfig.PackRangeBlocks"/> of one another), picks each pack's prey and gives every member its part
/// (<see cref="Raptor.Brief"/>): one takes its turn to leap, chosen from behind the prey, those nearest its front hold its
/// eyes, the rest wait at its flanks. One with no pack is told so, and runs. Nothing is remembered but what the raptors carry,
/// so a pack that splits, joins another or comes back from a save just goes on. Authoritative side; main thread only.
/// </summary>
internal sealed class RaptorPacks
{
    private readonly List<Raptor> _loose = [];
    private readonly List<Raptor> _pack = [];
    private readonly List<(Raptor Raptor, float Off)> _ring = [];
    private float _briefIn;
    private float _clock;

    /// <summary>One frame over the wild animals <paramref name="mobs"/> and the players <paramref name="targets"/>.</summary>
    public void Update(float deltaTime, IReadOnlyList<Animal> mobs, IReadOnlyList<IMobTarget> targets)
    {
        _clock += deltaTime;
        _briefIn -= deltaTime;
        if (_briefIn > 0f) return;
        _briefIn = RaptorConfig.BriefSeconds;

        _loose.Clear();
        foreach (var mob in mobs)
            if (mob is Raptor { IsDying: false, IsDead: false } raptor) _loose.Add(raptor);
        while (_loose.Count > 0)
        {
            TakePack();
            BriefPack(targets);
        }
    }

    // One pack out of the loose raptors: the last of them and whoever stands near one already in it
    private void TakePack()
    {
        _pack.Clear();
        _pack.Add(_loose[^1]);
        _loose.RemoveAt(_loose.Count - 1);
        for (var i = 0; i < _pack.Count; i++)
            for (var j = _loose.Count - 1; j >= 0; j--)
            {
                if (Vector3.DistanceSquared(_pack[i].Position, _loose[j].Position)
                    > RaptorConfig.PackRangeBlocks * RaptorConfig.PackRangeBlocks) continue;
                _pack.Add(_loose[j]);
                _loose.RemoveAt(j);
            }
    }

    private void BriefPack(IReadOnlyList<IMobTarget> targets)
    {
        var prey = PreyOf(targets, out var distance);
        if (_pack.Count == 1 || prey == null)
        {
            foreach (var raptor in _pack)
            {
                raptor.StalkedFor = 0f;
                raptor.Brief(new PackOrder(_pack.Count == 1 ? PackRole.Alone : PackRole.Hold), null);
            }
            PassCallsOn();
            return;
        }

        var open = IsOpen(distance);
        var look = MathF.Atan2(prey.Facing.Z, prey.Facing.X);
        _ring.Clear();
        foreach (var raptor in _pack)
        {
            var from = raptor.Position - prey.Eye;
            _ring.Add((raptor, MathF.IEEERemainder(MathF.Atan2(from.Z, from.X) - look, MathF.Tau)));
        }
        // Nearest the prey's look first
        _ring.Sort(static (a, b) => MathF.Abs(a.Off).CompareTo(MathF.Abs(b.Off)));
        var leaper = open ? LeaperOf() : null;
        var waiting = _ring.Count - (leaper != null ? 1 : 0);
        var holders = (waiting + 1) / 2;
        var drift = MathF.Sin(_clock * MathF.Tau * RaptorConfig.FlankDriftHz) * RaptorConfig.FlankDriftDegrees;
        var place = 0;
        foreach (var (raptor, off) in _ring)
        {
            if (raptor == leaper)
            {
                raptor.Brief(new PackOrder(PackRole.Leap, look + off, open), prey);
                continue;
            }
            var holds = place < holders;
            // The holders take turns to either side of the look; a flanker keeps to the side it is on
            var degrees = holds
                ? holders == 1 ? 0f : RaptorConfig.HoldSpreadDegrees * ((place & 1) == 0 ? -1f : 1f)
                : (RaptorConfig.FlankDegrees + drift + (place - holders) / 2 * RaptorConfig.HoldSpreadDegrees)
                  * ((place - holders & 1) == 0 ? 1f : -1f);
            raptor.Brief(new PackOrder(holds ? PackRole.Hold : PackRole.Flank, look + degrees * MathF.PI / 180f, open), prey);
            place++;
        }
        PassCallsOn();
    }

    // The player nearest to any of them: noticed near by, kept after much farther once the pack is roused
    private IMobTarget? PreyOf(IReadOnlyList<IMobTarget> targets, out float distance)
    {
        IMobTarget? prey = null;
        distance = float.PositiveInfinity;
        foreach (var raptor in _pack)
        {
            // A sleeping one notices nobody by itself; a packmate's hunt wakes it
            if (raptor.IsAsleep) continue;
            var range = raptor.IsRoused ? RaptorConfig.HuntRangeBlocks : RaptorConfig.NoticeRangeBlocks;
            for (var i = 0; i < targets.Count; i++)
            {
                var target = targets[i];
                if (target.IsImmune || target.IsDead) continue;
                var apart = Vector3.Distance(raptor.Position, target.Eye);
                if (apart > range || apart >= distance) continue;
                distance = apart;
                prey = target;
            }
        }
        return prey;
    }

    // Whether the pack has stopped creeping: one is close, one was hurt, one leapt lately, or it has crept long enough
    private bool IsOpen(float distance)
    {
        var open = distance <= RaptorConfig.OpenRangeBlocks;
        foreach (var raptor in _pack)
        {
            raptor.StalkedFor += RaptorConfig.BriefSeconds;
            open |= raptor.WasHurt || raptor.StalkedFor > RaptorConfig.StalkSeconds;
        }
        // From then on it stays open, until the hunt is over
        if (open)
            foreach (var raptor in _pack) raptor.StalkedFor = float.PositiveInfinity;
        return open;
    }

    // Whose turn it is: whoever has it and still looks for its opening, else, once the last leap is far enough back, the one
    // furthest round behind the prey
    private Raptor? LeaperOf()
    {
        var since = float.PositiveInfinity;
        foreach (var raptor in _pack)
        {
            if (raptor.HasTurn) return raptor;
            since = MathF.Min(since, raptor.SinceLeap);
        }
        if (since < RaptorConfig.PackLeapGapSeconds) return null;
        for (var i = _ring.Count - 1; i >= 0; i--)
            if (_ring[i].Raptor.IsReadyToLeap) return _ring[i].Raptor;
        return null;
    }

    // Who called by itself is answered by the others
    private void PassCallsOn()
    {
        foreach (var caller in _pack)
        {
            if (!caller.TakeCalled()) continue;
            foreach (var raptor in _pack)
                if (raptor != caller) raptor.Answer();
        }
    }
}
