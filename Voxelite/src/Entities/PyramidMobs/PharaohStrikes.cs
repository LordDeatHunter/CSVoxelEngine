using System;
using System.Collections.Generic;
using System.Numerics;
using VoxelEngine.Entities.BossMarks;
using VoxelEngine.Player;

namespace VoxelEngine.Entities.PyramidMobs;

/// <summary>
/// Whom the pharaoh's marks strike, on the authoritative side: the ones that strike at their end over their whole ground, the
/// khopesh along what it flew this frame, an obelisk as it breaks out, a beam, the scarabs and the storm for as long as
/// somebody stays in them (each sparing them a moment after a blow). Of several that catch a fighter in one frame only the
/// hardest lands. It bills nothing itself (<see cref="Blows"/>). GL-free.
/// </summary>
internal sealed class PharaohStrikes(Pharaoh body, MarkLedger<PharaohMark> marks)
{
    private readonly List<PharaohMark> _struck = [];

    /// <summary>The blows the most recent <see cref="Run"/> landed, at most one a fighter.</summary>
    public List<PharaohBlow> Blows { get; } = [];

    /// <summary>Runs every mark on by a frame against <paramref name="fighters"/>.</summary>
    public void Run(float deltaTime, IReadOnlyList<FighterTrack> fighters)
    {
        for (var i = 0; i < marks.Live.Count; i++)
        {
            var mark = marks.Live[i];
            var now = mark.After(deltaTime);
            if (!now.IsRunning) continue;
            foreach (var fighter in fighters)
                if (!fighter.IsSpared(mark.Kind) && Meets(mark, now, fighter)) Land(now, fighter);
        }

        _struck.Clear();
        marks.Run(deltaTime, _struck);
        foreach (var mark in _struck)
        {
            if (!mark.StrikesAtEnd) continue;
            foreach (var fighter in fighters)
                if (!fighter.IsSpared(mark.Kind) && IsAtHeight(mark, fighter)
                    && PharaohGround.Covers(marks.Live, mark, fighter.Target.Eye)) Land(mark, fighter);
        }
    }

    // Whether a mark at work meets a fighter between two frames
    private bool Meets(in PharaohMark was, in PharaohMark now, FighterTrack fighter)
    {
        const float slack = PharaohMovesConfig.BodySlack;
        var up = fighter.Feet.Y - now.Origin.Y;
        switch (now.Kind)
        {
            case PharaohMarkKind.Obelisk:
                return !was.IsRunning && IsAtHeight(now, fighter) && PharaohGround.Covers(marks.Live, now, fighter.Target.Eye);
            case PharaohMarkKind.Blade:
                return up is > -PlayerPhysics.PlayerHeight and < PharaohMovesConfig.BladeClears
                    && DistanceToPath(was.BladeAt(was.Run01), now.BladeAt(now.Run01), fighter.Target.Eye) <= now.Inner + slack;
            case PharaohMarkKind.Storm:
                return PharaohGround.Covers(marks.Live, now, fighter.Target.Eye);
            default:
                return up > -PharaohMovesConfig.BandBelow && up < LowHeight(fighter)
                    && PharaohGround.Covers(marks.Live, now, fighter.Target.Eye, now.Kind == PharaohMarkKind.Beam ? slack : 0f);
        }
    }

    private static float LowHeight(FighterTrack fighter) =>
        fighter.Target.IsGrounded ? PharaohMovesConfig.LowGroundedHeight : PharaohMovesConfig.LowAirborneHeight;

    // The sun and the crook reach any height
    private static bool IsAtHeight(in PharaohMark mark, FighterTrack fighter)
    {
        if (mark.Kind is PharaohMarkKind.Judgment or PharaohMarkKind.Crook) return true;
        var up = fighter.Feet.Y - mark.Origin.Y;
        return up >= -PharaohMovesConfig.BandBelow && up <= PharaohMovesConfig.BandAbove;
    }

    private static float DistanceToPath(Vector3 from, Vector3 to, Vector3 point)
    {
        var path = new Vector2(to.X - from.X, to.Z - from.Z);
        var offset = new Vector2(point.X - from.X, point.Z - from.Z);
        var length = path.LengthSquared();
        var along = length < 1e-6f ? 0f : Math.Clamp(Vector2.Dot(offset, path) / length, 0f, 1f);
        return Vector2.Distance(offset, path * along);
    }

    private void Land(in PharaohMark mark, FighterTrack fighter)
    {
        var (damage, kind, speed, lift, curse, slowness) = PharaohBlows.Of(mark.Kind);
        var target = fighter.Target;
        var from = mark.Kind switch
        {
            PharaohMarkKind.Cut or PharaohMarkKind.Cleave or PharaohMarkKind.Spin or PharaohMarkKind.Landing => body.Position,
            PharaohMarkKind.Blade => mark.BladeAt(mark.Run01 - 0.03f),
            _ => mark.Origin,
        };
        if (mark.Kind == PharaohMarkKind.Crook)
        {
            // Thrown from behind them: toward him, and no farther than to his feet
            from = 2f * target.Eye - body.Position;
            var away = Vector2.Distance(new Vector2(target.Eye.X, target.Eye.Z), new Vector2(body.Position.X, body.Position.Z));
            speed = PlayerPhysics.KnockbackSpeedFor(Math.Clamp(away - PharaohMovesConfig.PullStopBlocks, 0f,
                PharaohMovesConfig.PullMaxBlocks));
        }
        var blow = new PharaohBlow(target, body.Rage(damage), kind, from, speed, lift, curse, slowness);
        var landed = Blows.FindIndex(other => ReferenceEquals(other.Target, target));
        if (landed >= 0 && Blows[landed].Damage >= blow.Damage) return;
        if (landed < 0) Blows.Add(blow);
        else Blows[landed] = blow;
        fighter.Spare(mark.Kind, SpareOf(mark.Kind));
        if (mark.Kind == PharaohMarkKind.Crook) fighter.Pity(PharaohMovesConfig.PullMercySeconds);
    }

    private static float SpareOf(PharaohMarkKind kind) => kind switch
    {
        PharaohMarkKind.Beam => PharaohMovesConfig.BeamSpareSeconds,
        PharaohMarkKind.Swarm => PharaohMovesConfig.SwarmSpareSeconds,
        PharaohMarkKind.Storm => PharaohMovesConfig.StormSpareSeconds,
        PharaohMarkKind.Blade => PharaohMovesConfig.BladeSpareSeconds,
        _ => PharaohMovesConfig.SpareSeconds,
    };
}
