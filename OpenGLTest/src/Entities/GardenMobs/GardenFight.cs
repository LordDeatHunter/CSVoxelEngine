using System;
using System.Collections.Generic;
using System.Numerics;
using VoxelEngine.Player;

namespace VoxelEngine.Entities.GardenMobs;

/// <summary>
/// What the fights of the two garden bosses share, on the authoritative side only (singleplayer and the server): who is
/// in the hall, the marks' clocks and whom they strike (at their end for most, all through their run for a wave, a
/// sweeping vine, a charge and standing thorns), the sleep until somebody comes near and the reset once the hall has stood
/// empty. A kind says what its body does when (<see cref="Advance"/>) and which room mobs it calls
/// (<see cref="GardenBoss.Adds"/>). It bills nothing itself: each <see cref="Update"/> leaves the frame's
/// <see cref="Blows"/> for the manager, at most one a fighter. GL-free.
/// </summary>
internal abstract class GardenFight(GardenBoss body, GardenArena arena)
{
    // A fighter's own width past the band a wave or a vine draws
    private const float BodySlack = 0.3f;

    private readonly List<IMobTarget> _fighters = [];
    private readonly List<GardenMark> _struck = [];
    private readonly List<(int Mark, IMobTarget Target)> _hitOnce = [];
    private readonly List<(IMobTarget Target, GardenMarkKind Kind, float Left)> _spared = [];
    private float _empty;

    /// <summary>The dice of the fight; a test seeds its own.</summary>
    public Random Random { get; set; } = Random.Shared;

    /// <summary>The blows the most recent <see cref="Update"/> landed, for the manager to bill.</summary>
    public List<GardenBlow> Blows { get; } = [];

    /// <summary>The hall.</summary>
    protected GardenArena Arena => arena;

    /// <summary>Every living target in the hall; an immune one (a hovering camera) only when nobody else is.</summary>
    protected IReadOnlyList<IMobTarget> Fighters => _fighters;

    /// <summary>One frame of the fight against <paramref name="targets"/>.</summary>
    public void Update(float deltaTime, IReadOnlyList<IMobTarget> targets)
    {
        Blows.Clear();
        body.Adds.Tick(deltaTime, arena);
        Gather(targets);
        RunMarks(deltaTime);

        if (body.Dormant)
        {
            if (_fighters.Count == 0 || !(body.Provoked || AnyoneNear())) return;
            body.Wake(_fighters.Count);
            _empty = 0f;
            Begin();
            return;
        }

        _empty = _fighters.Count > 0 ? 0f : _empty + deltaTime;
        if (_empty >= GardenBossConfig.ResetSeconds)
        {
            _hitOnce.Clear();
            body.Adds.SendAway();
            body.Rest();
            return;
        }
        Advance(deltaTime);
    }

    /// <summary>It just woke: its entrance.</summary>
    protected abstract void Begin();

    /// <summary>One frame of what its body does, awake.</summary>
    protected abstract void Advance(float deltaTime);

    /// <summary>A mark's clock ran out, its blow already billed.</summary>
    protected virtual void OnStruck(in GardenMark mark) { }

    private void Gather(IReadOnlyList<IMobTarget> targets)
    {
        _fighters.Clear();
        var mortal = false;
        for (var t = 0; t < targets.Count; t++)
        {
            var target = targets[t];
            if (target.IsDead || !arena.Contains(FeetOf(target))) continue;
            _fighters.Add(target);
            mortal |= !target.IsImmune;
        }
        if (mortal) _fighters.RemoveAll(static target => target.IsImmune);
    }

    private bool AnyoneNear()
    {
        foreach (var fighter in _fighters)
            if (Vector2.Distance(Flat(fighter), arena.Center) <= GardenBossConfig.WakeRadius) return true;
        return false;
    }

    /// <summary>A target's feet.</summary>
    protected static Vector3 FeetOf(IMobTarget target) => target.Eye - new Vector3(0f, Camera.EyeHeight, 0f);

    /// <summary>A target on the ground plane.</summary>
    protected static Vector2 Flat(IMobTarget target) => new(target.Eye.X, target.Eye.Z);

    /// <summary>The ground-plane angle of <paramref name="offset"/>, as a mark's yaw.</summary>
    protected static float AngleOf(Vector2 offset) => MathF.Atan2(offset.Y, offset.X);

    /// <summary>The unit ground-plane direction of <paramref name="angle"/>.</summary>
    protected static Vector2 Toward(float angle) => new(MathF.Cos(angle), MathF.Sin(angle));

    /// <summary>The fighter farthest from the body.</summary>
    protected IMobTarget Farthest()
    {
        var farthest = _fighters[0];
        foreach (var fighter in _fighters)
            if (Vector2.DistanceSquared(Flat(fighter), body.Ground) > Vector2.DistanceSquared(Flat(farthest), body.Ground))
                farthest = fighter;
        return farthest;
    }

    /// <summary>Whether a mark of another attack is still to strike, which the next attack waits for: every live one but
    /// standing thorns and a barrage's roots, which come up beside whatever else goes on.</summary>
    protected bool AnyBlowPending()
    {
        var marks = body.Marks;
        for (var i = 0; i < marks.Count; i++)
            if (marks[i].Kind is not (GardenMarkKind.ThornPatch or GardenMarkKind.RootBarrage)) return true;
        return false;
    }

    /// <summary>How many live marks are of <paramref name="kind"/>.</summary>
    protected int Count(GardenMarkKind kind)
    {
        var count = 0;
        var marks = body.Marks;
        for (var i = 0; i < marks.Count; i++)
            if (marks[i].Kind == kind) count++;
        return count;
    }

    // --- Strikes ---

    private void RunMarks(float deltaTime)
    {
        for (var i = _spared.Count - 1; i >= 0; i--)
        {
            var (target, kind, left) = _spared[i];
            if (left <= deltaTime) _spared.RemoveAt(i);
            else _spared[i] = (target, kind, left - deltaTime);
        }

        for (var i = 0; i < body.Marks.Count; i++)
        {
            var mark = body.Marks[i];
            if (mark.Kind == GardenMarkKind.ThornPatch) Prick(mark);
            else if (mark.Left - deltaTime < mark.Run) Pass(mark, mark.After(deltaTime));
        }

        _struck.Clear();
        body.RunMarks(deltaTime, _struck);
        foreach (var mark in _struck)
        {
            if (mark.StrikesAtEnd) Strike(mark);
            _hitOnce.RemoveAll(hit => hit.Mark == mark.Id);
            OnStruck(mark);
        }
    }

    // Everybody standing in its outline, in a floor blow's height band
    private void Strike(in GardenMark mark)
    {
        foreach (var fighter in _fighters)
            if (mark.Covers(fighter.Eye) && InBand(fighter)) Land(mark, fighter, mark.Center);
    }

    private bool InBand(IMobTarget fighter)
    {
        var height = FeetOf(fighter).Y - arena.Floor.Y;
        return height >= -GardenBossConfig.BandBelow && height <= GardenBossConfig.BandAbove;
    }

    // Whether a thing running along the floor meets the fighter's feet: standing, or in the air but not high enough
    private bool FeetCaught(IMobTarget fighter) =>
        FeetOf(fighter).Y - arena.Floor.Y
        < (fighter.IsGrounded ? GardenBossConfig.WaveGroundedHeight : GardenBossConfig.WaveAirborneHeight);

    // What a running mark swept over between two frames, each fighter once, and no fighter by two arms of a vine at a time
    private void Pass(in GardenMark was, in GardenMark now)
    {
        foreach (var fighter in _fighters)
        {
            var reached = now.Kind switch
            {
                GardenMarkKind.Shockwave => FeetCaught(fighter) && WavePassed(was, now, Flat(fighter)),
                GardenMarkKind.VineSweep => FeetCaught(fighter) && VinePassed(was, now, Flat(fighter)),
                GardenMarkKind.Charge => InBand(fighter) && now.Covers(fighter.Eye) && RunOver(Flat(fighter)),
                _ => false,
            };
            if (!reached || AlreadyHit(now.Id, fighter) || Spared(fighter, now.Kind)) continue;
            _hitOnce.Add((now.Id, fighter));
            if (now.Kind == GardenMarkKind.VineSweep) _spared.Add((fighter, now.Kind, GardenBossConfig.SweepSpareSeconds));
            Land(now, fighter, now.Kind == GardenMarkKind.Charge ? body.Position : now.Origin);
        }
    }

    private bool AlreadyHit(int mark, IMobTarget fighter)
    {
        foreach (var (id, target) in _hitOnce)
            if (id == mark && ReferenceEquals(target, fighter)) return true;
        return false;
    }

    private static bool WavePassed(in GardenMark was, in GardenMark now, Vector2 at)
    {
        var distance = Vector2.Distance(at, new Vector2(now.Origin.X, now.Origin.Z));
        const float slack = GardenBossConfig.ShockwaveHalfWidth + BodySlack;
        return distance >= was.WaveRadius - slack && distance <= now.WaveRadius + slack
            && now.Covers(new Vector3(at.X, now.Origin.Y, at.Y));
    }

    private static bool VinePassed(in GardenMark was, in GardenMark now, Vector2 at)
    {
        var offset = at - new Vector2(now.Origin.X, now.Origin.Z);
        var distance = offset.Length();
        if (distance < now.Inner || distance > now.Outer + BodySlack) return false;
        var slack = BodySlack / distance;
        var from = was.VineAngle(distance) - slack;
        var swept = now.VineAngle(distance) + slack - from;
        var ahead = (AngleOf(offset) - from) % MathF.Tau;
        return (ahead < 0f ? ahead + MathF.Tau : ahead) <= swept;
    }

    // Whether the charging body is over somebody: its lane's width, from its rump to its antlers. Behind its start, off the
    // marked lane, its rump hits nobody
    private bool RunOver(Vector2 at)
    {
        var offset = at - body.Ground;
        var heading = new Vector2(body.Heading.X, body.Heading.Z);
        var along = Vector2.Dot(offset, heading);
        var across = MathF.Abs(offset.X * heading.Y - offset.Y * heading.X);
        return MathF.Abs(along) <= GardenBossConfig.ChargeBodyBlocks && across <= GardenBossConfig.ChargeHalfWidth;
    }

    // Thorns prick whoever stands in them, then spare them a moment, however many patches they stand in
    private void Prick(in GardenMark mark)
    {
        foreach (var fighter in _fighters)
        {
            if (!FeetCaught(fighter) || !mark.Covers(fighter.Eye) || Spared(fighter, mark.Kind)) continue;
            _spared.Add((fighter, mark.Kind, GardenBossConfig.ThornTickSeconds));
            Land(mark, fighter, mark.Origin);
        }
    }

    private bool Spared(IMobTarget fighter, GardenMarkKind from)
    {
        foreach (var (target, kind, _) in _spared)
            if (kind == from && ReferenceEquals(target, fighter)) return true;
        return false;
    }

    // Of several marks that catch a fighter in one frame only the hardest lands: where roots or boulders overlap nobody is
    // felled from full health at a stroke
    private void Land(in GardenMark mark, IMobTarget fighter, Vector3 from)
    {
        var (damage, kind, speed, lift) = GardenBlows.Of(mark.Kind);
        var blow = new GardenBlow(fighter, damage, kind, from, speed, lift);
        var landed = Blows.FindIndex(other => ReferenceEquals(other.Target, fighter));
        if (landed < 0) Blows.Add(blow);
        else if (damage > Blows[landed].Damage) Blows[landed] = blow;
    }
}
