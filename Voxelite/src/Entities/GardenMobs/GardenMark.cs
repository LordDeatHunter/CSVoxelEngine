using System;
using System.Collections.Generic;
using System.Numerics;
using VoxelEngine.Entities.BossMarks;
using VoxelEngine.Particles.Telegraphs;

namespace VoxelEngine.Entities.GardenMobs;

/// <summary>
/// One patch of floor a garden boss's attack strikes, as plain data: laid when the attack is announced, never moved, gone
/// when its clock runs out. Its time has two parts: the lead, in which it only warns (its decal fills in,
/// <see cref="Lead01"/>), then the <see cref="Run"/> in which it does its work (<see cref="Run01"/>): a wave runs out, a
/// vine goes round, a charge comes down its lane, thorns stand. A mark with no run strikes once, at its end. The
/// authoritative fight lays and bills it; a client's mirror takes every live one from the wire, so both draw the same
/// decal (<see cref="AddGround"/>) and pose the same roots, boulders and vines on it (<see cref="GardenProps"/>).
/// </summary>
/// <param name="Id">Its number among its boss's marks, by which a mirror tells one from the next.</param>
/// <param name="Kind">What it announces.</param>
/// <param name="Origin">A sector's center or a strip's start, on the floor.</param>
/// <param name="Yaw">The ground-plane angle (atan2 of z over x) a sector is centered on or a strip runs along; the
/// angle a sweeping vine starts from.</param>
/// <param name="Inner">A sector's inner radius, where a wave starts from; a strip's half width; a boulder's drop height; a
/// leap's height.</param>
/// <param name="Outer">A sector's outer radius; a strip's length.</param>
/// <param name="HalfAngle">A sector's half angle in radians (pi for a whole disc or ring).</param>
/// <param name="Total">The seconds from when it was laid to its end.</param>
/// <param name="Left">The seconds still to go.</param>
/// <param name="Run">The last seconds, in which it does its work; 0 for one that strikes at its end.</param>
public readonly record struct GardenMark(int Id, GardenMarkKind Kind, Vector3 Origin, float Yaw, float Inner, float Outer,
    float HalfAngle, float Total, float Left, float Run) : IBossMark<GardenMark>
{
    /// <summary>Whether the outline is a strip rather than a sector.</summary>
    public bool IsStrip => Kind is GardenMarkKind.RootSpoke or GardenMarkKind.Charge or GardenMarkKind.Topple;

    /// <summary>Whether it strikes once, over its whole outline, when its clock runs out.</summary>
    public bool StrikesAtEnd => Kind is not (GardenMarkKind.VineSweep or GardenMarkKind.ThornPatch or GardenMarkKind.Shockwave
        or GardenMarkKind.Charge);

    /// <summary>The unit ground-plane direction of <see cref="Yaw"/>.</summary>
    public Vector3 Forward => new(MathF.Cos(Yaw), 0f, MathF.Sin(Yaw));

    /// <summary>How far its warning has run, 0..1.</summary>
    public float Lead01 => MarkClock.Lead01(Total, Left, Run);

    /// <summary>How far its work has run, 0..1; 0 while it still warns.</summary>
    public float Run01 => MarkClock.Run01(Left, Run);

    /// <summary>Whether its warning is over and it does its work.</summary>
    public bool IsRunning => MarkClock.IsRunning(Left, Run);

    /// <summary>The middle of the ground it covers: where its burst plays.</summary>
    public Vector3 Center => IsStrip
        ? Origin + Forward * (Outer * 0.5f)
        : Origin + Forward * (HalfAngle >= MathF.PI ? 0f : (Inner + Outer) * 0.5f);

    /// <inheritdoc />
    public GardenMark Numbered(int id) => this with { Id = id };

    /// <inheritdoc />
    public GardenMark After(float seconds) => this with { Left = Left - seconds };

    /// <summary>How far from <see cref="Origin"/> a wave's crest is.</summary>
    public float WaveRadius => Inner + (Outer - Inner) * Run01;

    /// <summary>Whether this wave, which was at <paramref name="was"/> a frame ago, ran under somebody's
    /// <paramref name="feet"/>: standing on the <paramref name="floor"/> or a low step, or in the air but not high enough.</summary>
    public bool WaveCaught(in GardenMark was, Vector3 feet, float floor, bool grounded)
    {
        if (feet.Y - floor >= (grounded ? GardenBossConfig.WaveGroundedHeight : GardenBossConfig.WaveAirborneHeight)) return false;
        var distance = Vector2.Distance(new Vector2(feet.X, feet.Z), new Vector2(Origin.X, Origin.Z));
        const float slack = GardenBossConfig.ShockwaveHalfWidth + GardenBossConfig.BodySlack;
        return distance >= was.WaveRadius - slack && distance <= WaveRadius + slack && Covers(feet);
    }

    /// <summary>How far from <see cref="Origin"/> the ring that warns of a wave is: it grows from where the wave starts to its
    /// whole reach in the last <see cref="GardenBossConfig.ShockwaveWarnSeconds"/> before the wave starts, and arrives as it does.
    /// Null before that and once the wave runs.</summary>
    public float? WarningRadius
    {
        get
        {
            var ahead = Left - Run;
            return ahead is <= 0f or > GardenBossConfig.ShockwaveWarnSeconds
                ? null
                : Inner + (Outer - Inner) * (1f - ahead / GardenBossConfig.ShockwaveWarnSeconds);
        }
    }

    /// <summary>The ground-plane angle at which a sweeping vine lies <paramref name="radius"/> from its root: a whole turn
    /// over the run, the tip trailing a little.</summary>
    public float VineAngle(float radius) =>
        Yaw + MathF.Tau * Run01 - GardenBossConfig.SweepTrailRadians * Math.Clamp(radius / MathF.Max(Outer, 1f), 0f, 1f);

    /// <summary>How many links a sweeping vine is made of.</summary>
    public int VineLinks => Math.Max(1, (int)MathF.Round((Outer - Inner) / GardenBossConfig.SweepLinkBlocks));

    /// <summary>How high over its disc a boulder's underside hangs, or null while it has not come loose from the
    /// ceiling: it falls freely and is down exactly when the clock runs out.</summary>
    public float? BoulderHeight
    {
        get
        {
            var falling = MathF.Sqrt(2f * Inner / GardenBossConfig.BoulderGravity) - Left;
            return falling < 0f ? null : MathF.Max(0f, Inner - 0.5f * GardenBossConfig.BoulderGravity * falling * falling);
        }
    }

    /// <summary>Where the hooves of a leaping body that flies at <paramref name="velocity"/> over the ground are now: on an
    /// arc that comes down on <see cref="Origin"/> exactly when the clock runs out. A mirror reads the same place out of
    /// the same mark.</summary>
    public Vector3 LeapPoint(Vector3 velocity) =>
        Origin - velocity with { Y = 0f } * Left + new Vector3(0f, 4f * Inner * Lead01 * (1f - Lead01), 0f);

    // The whole outline, filled as far as its warning has run
    private GroundMark Outline(Vector3 colorSrgb) => IsStrip
        ? GroundMark.Strip(Origin, Forward, Outer, Inner, Lead01, colorSrgb)
        : Kind is GardenMarkKind.Boulder or GardenMarkKind.Leap
            ? GroundMark.Disc(Origin, Outer, Lead01, colorSrgb)
            : GroundMark.Cone(Origin, Forward, Inner, Outer, HalfAngle, Lead01, colorSrgb);

    /// <summary>Appends its decal: the exact ground it strikes, and for a vine the wedge of floor it comes over next. A wave
    /// has one only right before it starts, the ring of its <see cref="WarningRadius"/>, as wide as its sector; running, it is shown by the floor's
    /// own blocks, rising at its crest (<see cref="Particles.Heave.GroundWave"/>).</summary>
    public void AddGround(List<GroundMark> into, Vector3 blowColor, Vector3 thornColor)
    {
        switch (Kind)
        {
            case GardenMarkKind.Shockwave:
                if (WarningRadius is { } ring)
                    into.Add(GroundMark.Cone(Origin, Forward, MathF.Max(Inner, ring - GardenBossConfig.ShockwaveHalfWidth),
                        MathF.Min(Outer, ring + GardenBossConfig.ShockwaveHalfWidth), HalfAngle, 1f, blowColor));
                return;
            case GardenMarkKind.VineSweep:
                var half = GardenBossConfig.SweepWarnRadians * 0.5f;
                var ahead = Yaw + MathF.Tau * Run01 + half;
                into.Add(GroundMark.Cone(Origin, new Vector3(MathF.Cos(ahead), 0f, MathF.Sin(ahead)), Inner, Outer, half,
                    Lead01, blowColor));
                return;
            case GardenMarkKind.ThornPatch:
                into.Add(GroundMark.Disc(Origin, Outer, 1f, thornColor));
                return;
            default:
                into.Add(Outline(blowColor));
                return;
        }
    }

    /// <summary>Whether a ground point (its height ignored) lies inside its outline.</summary>
    public bool Covers(Vector3 point) => Outline(default).Covers(point);

    /// <summary>A whole disc that strikes after <paramref name="seconds"/>.</summary>
    public static GardenMark Disc(GardenMarkKind kind, Vector3 center, float radius, float seconds) =>
        new(0, kind, center, 0f, 0f, radius, MathF.PI, seconds, seconds, 0f);

    /// <summary>A sector out to <paramref name="outer"/>, <paramref name="halfAngle"/> either side of
    /// <paramref name="yaw"/>, that strikes after <paramref name="seconds"/>.</summary>
    public static GardenMark Sector(GardenMarkKind kind, Vector3 center, float yaw, float outer, float halfAngle,
        float seconds) =>
        new(0, kind, center, yaw, 0f, outer, halfAngle, seconds, seconds, 0f);

    /// <summary>One stretch of a root line: <paramref name="length"/> along <paramref name="yaw"/> from
    /// <paramref name="start"/>.</summary>
    public static GardenMark Spoke(Vector3 start, float yaw, float length, float halfWidth, float seconds) =>
        new(0, GardenMarkKind.RootSpoke, start, yaw, halfWidth, length, 0f, seconds, seconds, 0f);

    /// <summary>The strip a toppling body comes down on: <paramref name="length"/> along <paramref name="yaw"/> from
    /// <paramref name="start"/>.</summary>
    public static GardenMark Topple(Vector3 start, float yaw, float length, float halfWidth, float seconds) =>
        new(0, GardenMarkKind.Topple, start, yaw, halfWidth, length, 0f, seconds, seconds, 0f);

    /// <summary>A charge's lane: <paramref name="lead"/> seconds of warning, then <paramref name="run"/> of running.</summary>
    public static GardenMark Lane(Vector3 start, float yaw, float length, float halfWidth, float lead, float run) =>
        new(0, GardenMarkKind.Charge, start, yaw, halfWidth, length, 0f, lead + run, lead + run, run);

    /// <summary>A wave that starts after <paramref name="lead"/> seconds and runs out to <paramref name="reach"/>, to every
    /// side.</summary>
    public static GardenMark Wave(Vector3 center, float reach, float lead) => Wave(center, 0f, MathF.PI, 0f, reach, lead);

    /// <summary>A wave that runs out only <paramref name="halfAngle"/> either side of <paramref name="yaw"/>, starting
    /// <paramref name="inner"/> from <paramref name="center"/> after <paramref name="lead"/> seconds.</summary>
    public static GardenMark Wave(Vector3 center, float yaw, float halfAngle, float inner, float reach, float lead)
    {
        var run = (reach - inner) / GardenBossConfig.ShockwaveSpeed;
        return new GardenMark(0, GardenMarkKind.Shockwave, center, yaw, inner, reach, halfAngle, lead + run, lead + run, run);
    }

    /// <summary>A vine that lies at <paramref name="yaw"/> for <paramref name="lead"/> seconds, then goes once round in
    /// <paramref name="run"/>.</summary>
    public static GardenMark Vine(Vector3 center, float yaw, float inner, float outer, float lead, float run) =>
        new(0, GardenMarkKind.VineSweep, center, yaw, inner, outer, MathF.PI, lead + run, lead + run, run);

    /// <summary>A patch of thorns that stands for <paramref name="seconds"/>.</summary>
    public static GardenMark Thorns(Vector3 center, float radius, float seconds) =>
        new(0, GardenMarkKind.ThornPatch, center, 0f, 0f, radius, MathF.PI, seconds, seconds, seconds);

    /// <summary>The landing of a leap <paramref name="height"/> blocks high that takes <paramref name="seconds"/>.</summary>
    public static GardenMark Landing(Vector3 center, float height, float radius, float seconds) =>
        new(0, GardenMarkKind.Leap, center, 0f, height, radius, MathF.PI, seconds, seconds, 0f);

    /// <summary>A boulder that comes down from <paramref name="drop"/> blocks up in <paramref name="seconds"/>.</summary>
    public static GardenMark Boulder(Vector3 center, float drop, float seconds) =>
        new(0, GardenMarkKind.Boulder, center, 0f, drop, GardenBossConfig.BoulderRadius, MathF.PI, seconds, seconds, 0f);
}
