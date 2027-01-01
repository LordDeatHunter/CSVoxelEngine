using System;
using System.Numerics;
using VoxelEngine.Entities.BossMarks;

namespace VoxelEngine.Entities.PyramidMobs;

/// <summary>
/// One thing of the pharaoh's fight that lies, stands or runs in the hall, as plain data. Its time has two parts: the lead,
/// in which it only warns, then the <see cref="Run"/> in which it does its work (the khopesh flies, an obelisk stands, a beam
/// burns, the scarabs run, the storm blows). One with no run strikes once, at its end. The authoritative fight
/// (<see cref="PharaohCombat"/>) lays, steers and bills it; a client's mirror takes every live one from the wire. What is seen
/// of it is a function of the marks alone: its decal (<see cref="PharaohGround"/>), its props (<see cref="PharaohProps"/>) and
/// its light and sand (<c>PharaohEffects</c>), so both sides show the same.
/// </summary>
/// <param name="Id">Its number among his marks, by which a mirror tells one from the next.</param>
/// <param name="Kind">What it announces.</param>
/// <param name="Origin">A sector's center or a strip's start, on the ground it lies on; the floor under the sun.</param>
/// <param name="Yaw">The ground-plane angle (atan2 of z over x) a sector is centered on, a strip runs along, or a thing that
/// moves goes in; the one a turning beam starts from.</param>
/// <param name="Inner">A strip's half width; the scarabs' speed; the radius of the storm's eye; the sun's height.</param>
/// <param name="Outer">A sector's radius, a strip's length.</param>
/// <param name="Bend">A sector's half angle; how far (signed, blocks) the khopesh bows out on its way back; how far (signed,
/// radians) a beam turns over its run; the speed of the storm's eye.</param>
/// <param name="Total">The seconds from when it was laid to its end.</param>
/// <param name="Left">The seconds still to go.</param>
/// <param name="Run">The last seconds, in which it does its work; 0 for one that strikes at its end.</param>
public readonly record struct PharaohMark(int Id, PharaohMarkKind Kind, Vector3 Origin, float Yaw, float Inner, float Outer,
    float Bend, float Total, float Left, float Run) : IBossMark<PharaohMark>
{
    /// <summary>The share of its flight the khopesh spends on its way out.</summary>
    public const float OutShare = 0.44f;

    /// <summary>Whether the outline is a strip rather than a sector.</summary>
    public bool IsStrip => Kind is PharaohMarkKind.Cleave or PharaohMarkKind.Crook or PharaohMarkKind.Blade or PharaohMarkKind.Beam;

    /// <summary>Whether it strikes once, over its whole outline, when its clock runs out.</summary>
    public bool StrikesAtEnd => Kind is not (PharaohMarkKind.Blade or PharaohMarkKind.Obelisk or PharaohMarkKind.Beam
        or PharaohMarkKind.Swarm or PharaohMarkKind.Storm);

    /// <summary>The unit ground-plane direction of <see cref="Yaw"/>.</summary>
    public Vector3 Forward => DirectionOf(Yaw);

    /// <summary>How far its warning has run, 0..1.</summary>
    public float Lead01 => MarkClock.Lead01(Total, Left, Run);

    /// <summary>How far its work has run, 0..1; 0 while it still warns.</summary>
    public float Run01 => MarkClock.Run01(Left, Run);

    /// <summary>Whether its warning is over and it does its work.</summary>
    public bool IsRunning => MarkClock.IsRunning(Left, Run);

    /// <summary>The middle of the ground it covers: where its burst plays.</summary>
    public Vector3 Center => IsStrip
        ? Origin + Forward * (Outer * 0.5f)
        : Origin + Forward * (Kind == PharaohMarkKind.Cut ? Outer * 0.6f : 0f);

    /// <inheritdoc />
    public PharaohMark Numbered(int id) => this with { Id = id };

    /// <inheritdoc />
    /// <remarks>What moves by itself moves on, so a mirror carries it on between two snapshots.</remarks>
    public PharaohMark After(float seconds)
    {
        var later = this with { Left = Left - seconds };
        return IsRunning && Kind is PharaohMarkKind.Swarm or PharaohMarkKind.Storm
            ? later with { Origin = Origin + Forward * (Pace * seconds) }
            : later;
    }

    // How fast a thing that moves by itself goes
    private float Pace => Kind == PharaohMarkKind.Swarm ? Inner : Bend;

    /// <summary>The way a beam points now.</summary>
    public float BeamYaw => Yaw + Bend * Run01;

    /// <summary>The sun disc, under the ceiling over <see cref="Origin"/>.</summary>
    public Vector3 Sun => Origin + new Vector3(0f, Inner, 0f);

    /// <summary>Where on the ground plane, at its mark's height, the thrown khopesh is <paramref name="run01"/> through its
    /// flight: straight out, slowing as it turns, then back to where it left along a bow.</summary>
    public Vector3 BladeAt(float run01)
    {
        var far = Origin + Forward * Outer;
        if (run01 < OutShare)
        {
            var share = MathF.Max(0f, run01) / OutShare;
            return Vector3.Lerp(Origin, far, 1f - (1f - share) * (1f - share) * 0.6f - (1f - share) * 0.4f);
        }
        var back = MathF.Min(1f, (run01 - OutShare) / (1f - OutShare));
        // A quadratic bow whose middle stands Bend blocks off the straight line
        var side = new Vector3(-Forward.Z, 0f, Forward.X);
        var bow = (far + Origin) * 0.5f + side * (Bend * 2f);
        return (1f - back) * (1f - back) * far + 2f * back * (1f - back) * bow + back * back * Origin;
    }

    /// <summary>The unit ground-plane direction of <paramref name="yaw"/>.</summary>
    public static Vector3 DirectionOf(float yaw) => new(MathF.Cos(yaw), 0f, MathF.Sin(yaw));

    /// <summary>The angle of a ground-plane <paramref name="offset"/>, as a mark's yaw.</summary>
    public static float YawOf(Vector3 offset) => MathF.Atan2(offset.Z, offset.X);

    /// <summary>A sector of radius <paramref name="radius"/>, <paramref name="halfAngle"/> either side of
    /// <paramref name="yaw"/>, that strikes after <paramref name="seconds"/>.</summary>
    public static PharaohMark Sector(PharaohMarkKind kind, Vector3 center, float yaw, float radius, float halfAngle, float seconds) =>
        new(0, kind, center, yaw, 0f, radius, halfAngle, seconds, seconds, 0f);

    /// <summary>A whole disc that strikes after <paramref name="seconds"/>.</summary>
    public static PharaohMark Disc(PharaohMarkKind kind, Vector3 center, float radius, float seconds) =>
        Sector(kind, center, 0f, radius, MathF.PI, seconds);

    /// <summary>A strip that strikes after <paramref name="seconds"/>.</summary>
    public static PharaohMark Strip(PharaohMarkKind kind, Vector3 start, float yaw, float length, float halfWidth, float seconds) =>
        new(0, kind, start, yaw, halfWidth, length, 0f, seconds, seconds, 0f);

    /// <summary>The khopesh thrown <paramref name="length"/> along <paramref name="yaw"/> after <paramref name="lead"/>
    /// seconds, coming back <paramref name="bow"/> blocks off the line (to its right when positive).</summary>
    public static PharaohMark Blade(Vector3 start, float yaw, float length, float bow, float lead) =>
        new(0, PharaohMarkKind.Blade, start, yaw, PharaohMovesConfig.BladeHalfWidth, length, bow,
            lead + PharaohMovesConfig.BladeFlightSeconds, lead + PharaohMovesConfig.BladeFlightSeconds,
            PharaohMovesConfig.BladeFlightSeconds);

    /// <summary>An obelisk that breaks out after <paramref name="lead"/> seconds and stands for
    /// <paramref name="stands"/>.</summary>
    public static PharaohMark Obelisk(Vector3 at, float lead, float stands) =>
        new(0, PharaohMarkKind.Obelisk, at, 0f, 0f, PharaohMovesConfig.ObeliskRadius, MathF.PI, lead + stands, lead + stands, stands);

    /// <summary>A beam <paramref name="length"/> long that turns by <paramref name="turn"/> radians while it burns.</summary>
    public static PharaohMark Beam(Vector3 from, float yaw, float length, float turn) =>
        new(0, PharaohMarkKind.Beam, from, yaw, PharaohMovesConfig.BeamHalfWidth, length, turn,
            PharaohMovesConfig.BeamLead + PharaohMovesConfig.BeamSeconds,
            PharaohMovesConfig.BeamLead + PharaohMovesConfig.BeamSeconds, PharaohMovesConfig.BeamSeconds);

    /// <summary>Scarabs that boil up at a point and then run <paramref name="yaw"/>ward.</summary>
    public static PharaohMark Swarm(Vector3 from, float yaw) =>
        new(0, PharaohMarkKind.Swarm, from, yaw, PharaohMovesConfig.SwarmSpeed, PharaohMovesConfig.SwarmRadius, MathF.PI,
            PharaohMovesConfig.SwarmLead + PharaohMovesConfig.SwarmSeconds,
            PharaohMovesConfig.SwarmLead + PharaohMovesConfig.SwarmSeconds, PharaohMovesConfig.SwarmSeconds);

    /// <summary>The storm round an eye that starts at a point and wanders <paramref name="yaw"/>ward.</summary>
    public static PharaohMark Storm(Vector3 eye, float yaw) =>
        new(0, PharaohMarkKind.Storm, eye, yaw, PharaohMovesConfig.StormEyeRadius, PharaohMovesConfig.StormReach,
            PharaohMovesConfig.StormEyeSpeed, PharaohMovesConfig.StormLead + PharaohMovesConfig.StormSeconds,
            PharaohMovesConfig.StormLead + PharaohMovesConfig.StormSeconds, PharaohMovesConfig.StormSeconds);

    /// <summary>A flare of the sun <paramref name="height"/> over a point of the floor, felt out to
    /// <paramref name="reach"/>.</summary>
    public static PharaohMark Judgment(Vector3 under, float height, float reach, float seconds) =>
        new(0, PharaohMarkKind.Judgment, under, 0f, height, reach, MathF.PI, seconds, seconds, 0f);
}
