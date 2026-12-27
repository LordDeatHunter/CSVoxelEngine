using System;
using System.Collections.Generic;
using System.Numerics;
using VoxelEngine.Particles.Telegraphs;

namespace VoxelEngine.Entities.PyramidMobs;

/// <summary>
/// The floor the pharaoh's marks strike, the one definition the fight bills by (<see cref="Covers"/>) and the decals are drawn
/// from (<see cref="Add"/>). A mark's ground can depend on the others: an obelisk ends a beam (<see cref="BeamLength"/>) and
/// throws a shadow the sun does not reach (<see cref="IsShaded"/>). GL-free.
/// </summary>
public static class PharaohGround
{
    // The way back of the thrown khopesh is drawn in so many straight pieces
    private const int BowPieces = 9;
    // How far ahead of a turning beam its decal warns, in radians
    private const float BeamWarn = 0.4f;
    // The storm shows the edge of its calm, this wide
    private const float EyeRim = 0.55f;

    private static readonly List<(float From, float To, float Distance)> Shadows = [];

    /// <summary>Whether an obelisk stands: up out of the floor, not yet sinking back.</summary>
    public static bool Stands(in PharaohMark mark) =>
        mark is { Kind: PharaohMarkKind.Obelisk, IsRunning: true } && mark.Left > PharaohMovesConfig.ObeliskSinkSeconds;

    /// <summary>How far <paramref name="beam"/> reaches before another obelisk among <paramref name="marks"/> stops
    /// it.</summary>
    public static float BeamLength(IReadOnlyList<PharaohMark> marks, in PharaohMark beam)
    {
        var length = beam.Outer;
        var direction = PharaohMark.DirectionOf(beam.BeamYaw);
        for (var i = 0; i < marks.Count; i++)
        {
            if (marks[i].Kind != PharaohMarkKind.Obelisk || !Stands(marks[i])) continue;
            var offset = marks[i].Origin - beam.Origin;
            var along = offset.X * direction.X + offset.Z * direction.Z;
            var across = MathF.Abs(offset.X * direction.Z - offset.Z * direction.X);
            if (along > 1f && across < PharaohMovesConfig.ObeliskHalfWidth) length = MathF.Min(length, along);
        }
        return length;
    }

    /// <summary>Whether a standing obelisk among <paramref name="marks"/> stops something at <paramref name="point"/>.</summary>
    public static bool Stops(IReadOnlyList<PharaohMark> marks, Vector3 point)
    {
        for (var i = 0; i < marks.Count; i++)
        {
            if (!Stands(marks[i])) continue;
            var offset = point - marks[i].Origin;
            if (MathF.Max(MathF.Abs(offset.X), MathF.Abs(offset.Z)) <= PharaohMovesConfig.ObeliskHalfWidth
                && offset.Y >= 0f && offset.Y <= PharaohMovesConfig.ObeliskHeight) return true;
        }
        return false;
    }

    /// <summary>Whether <paramref name="point"/> lies in the shadow an obelisk throws from <paramref name="flare"/>'s sun,
    /// <paramref name="slack"/> blocks past its edge included.</summary>
    public static bool IsShaded(IReadOnlyList<PharaohMark> marks, in PharaohMark flare, Vector3 point, float slack = 0f)
    {
        var offset = new Vector2(point.X - flare.Origin.X, point.Z - flare.Origin.Z);
        for (var i = 0; i < marks.Count; i++)
        {
            if (!ThrowsShadow(marks[i], flare, out var to, out var distance)) continue;
            var direction = to / distance;
            var along = Vector2.Dot(offset, direction);
            if (along < distance - slack || along > distance + PharaohMovesConfig.ShadeLength + slack) continue;
            var across = MathF.Abs(offset.X * direction.Y - offset.Y * direction.X);
            if (across <= along * HalfShade(distance) + slack) return true;
        }
        return false;
    }

    // An obelisk that will still stand when the flare comes shades it; the decal shows that shadow from the start
    private static bool ThrowsShadow(in PharaohMark mark, in PharaohMark flare, out Vector2 to, out float distance)
    {
        to = new Vector2(mark.Origin.X - flare.Origin.X, mark.Origin.Z - flare.Origin.Z);
        distance = to.Length();
        return mark.Kind == PharaohMarkKind.Obelisk && distance > 1f
            && mark.Left - flare.Left > PharaohMovesConfig.ObeliskSinkSeconds;
    }

    // The tangent of half the angle a shaft hides at a distance
    private static float HalfShade(float distance) => PharaohMovesConfig.ObeliskHalfWidth * 1.35f / distance;

    /// <summary>Whether <paramref name="mark"/>, one of <paramref name="marks"/>, strikes the ground at
    /// <paramref name="point"/> (its height ignored) as it lies now, grown by <paramref name="slack"/>.</summary>
    public static bool Covers(IReadOnlyList<PharaohMark> marks, in PharaohMark mark, Vector3 point, float slack = 0f)
    {
        var offset = new Vector3(point.X - mark.Origin.X, 0f, point.Z - mark.Origin.Z);
        switch (mark.Kind)
        {
            case PharaohMarkKind.Storm:
                return offset.Length() > mark.Inner;
            case PharaohMarkKind.Judgment:
                return offset.Length() <= mark.Outer && !IsShaded(marks, mark, point, PharaohMovesConfig.ShadeSlack);
            case PharaohMarkKind.Beam:
                var direction = PharaohMark.DirectionOf(mark.BeamYaw);
                var along = Vector3.Dot(offset, direction);
                return along >= -slack && along <= BeamLength(marks, mark) + slack
                    && MathF.Abs(offset.X * direction.Z - offset.Z * direction.X) <= mark.Inner + slack;
            default:
                return Outline(mark, slack).Covers(point);
        }
    }

    private static GroundMark Outline(in PharaohMark mark, float slack = 0f, Vector3 color = default) => mark.IsStrip
        ? GroundMark.Strip(mark.Origin, mark.Forward, mark.Outer + slack, mark.Inner + slack, mark.Lead01, color)
        : GroundMark.Cone(mark.Origin, mark.Forward, 0f, mark.Outer + slack, mark.Bend, mark.Lead01, color);

    /// <summary>Appends the decals of all of <paramref name="marks"/> to <paramref name="into"/>: a blow in
    /// <paramref name="blow"/>, what the sun does in <paramref name="sun"/>, sand and scarabs in
    /// <paramref name="sand"/>.</summary>
    public static void Add(IReadOnlyList<PharaohMark> marks, List<GroundMark> into, Vector3 blow, Vector3 sun, Vector3 sand)
    {
        for (var i = 0; i < marks.Count; i++)
        {
            var mark = marks[i];
            switch (mark.Kind)
            {
                case PharaohMarkKind.Blade:
                    AddBlade(mark, into, blow);
                    break;
                case PharaohMarkKind.Obelisk:
                    if (!mark.IsRunning) into.Add(Outline(mark, 0f, sun));
                    break;
                case PharaohMarkKind.Beam:
                    AddBeam(marks, mark, into, sun);
                    break;
                case PharaohMarkKind.Swarm:
                    // Once they run the scarabs themselves are what is seen; only their outline goes with them
                    into.Add(GroundMark.Disc(mark.Origin, mark.Outer, mark.IsRunning ? 0f : mark.Lead01, sand));
                    break;
                case PharaohMarkKind.Storm:
                    into.Add(GroundMark.Ring(mark.Origin, mark.Inner, mark.Inner + EyeRim, mark.Lead01, sand));
                    break;
                case PharaohMarkKind.Judgment:
                    AddSunlight(marks, mark, into, sun);
                    break;
                default:
                    into.Add(Outline(mark, 0f, blow));
                    break;
            }
        }
    }

    // The lane out until it has flown it, and the bow back as far as it has still to go
    private static void AddBlade(in PharaohMark mark, List<GroundMark> into, Vector3 color)
    {
        const float turn = PharaohMark.OutShare;
        if (mark.Run01 < turn) into.Add(Outline(mark, 0f, color));
        for (var piece = 0; piece < BowPieces; piece++)
        {
            var from = MathUtils.Lerp(turn, 1f, piece / (float)BowPieces);
            var to = MathUtils.Lerp(turn, 1f, (piece + 1) / (float)BowPieces);
            if (mark.Run01 >= to) continue;
            var start = mark.BladeAt(from);
            var chord = mark.BladeAt(to) - start;
            into.Add(GroundMark.Strip(start, Vector3.Normalize(chord), chord.Length(), mark.Inner, mark.Lead01, color));
        }
    }

    private static void AddBeam(IReadOnlyList<PharaohMark> marks, in PharaohMark mark, List<GroundMark> into, Vector3 color)
    {
        var length = BeamLength(marks, mark);
        into.Add(GroundMark.Strip(mark.Origin, PharaohMark.DirectionOf(mark.BeamYaw), length, mark.Inner, mark.Lead01, color));
        if (mark.Bend == 0f || mark.Left < 0.2f) return;
        var ahead = MathF.Min(BeamWarn, MathF.Abs(mark.Bend) * (1f - mark.Run01)) * 0.5f;
        into.Add(GroundMark.Cone(mark.Origin, PharaohMark.DirectionOf(mark.BeamYaw + MathF.CopySign(ahead, mark.Bend)), 0.6f,
            length, ahead, mark.Lead01 * 0.4f, color));
    }

    // Everything but the shadows: the floor between two of them out to the reach, and in each the floor before and past it
    private static void AddSunlight(IReadOnlyList<PharaohMark> marks, in PharaohMark flare, List<GroundMark> into, Vector3 color)
    {
        Shadows.Clear();
        for (var i = 0; i < marks.Count; i++)
        {
            if (!ThrowsShadow(marks[i], flare, out var to, out var distance)) continue;
            var middle = MathF.Atan2(to.Y, to.X);
            var half = MathF.Atan(HalfShade(distance));
            Shadows.Add((middle - half, middle + half, distance));
        }
        if (Shadows.Count == 0)
        {
            into.Add(GroundMark.Disc(flare.Origin, flare.Outer, flare.Lead01, color));
            return;
        }
        Shadows.Sort(static (a, b) => a.From.CompareTo(b.From));
        for (var i = 0; i < Shadows.Count; i++)
        {
            var (from, to, distance) = Shadows[i];
            Wedge(flare, from, to, 0f, distance, into, color);
            Wedge(flare, from, to, distance + PharaohMovesConfig.ShadeLength, flare.Outer, into, color);
            var next = i + 1 < Shadows.Count ? Shadows[i + 1].From : Shadows[0].From + MathF.Tau;
            Wedge(flare, to, next, 0f, flare.Outer, into, color);
        }
    }

    private static void Wedge(in PharaohMark flare, float from, float to, float inner, float outer, List<GroundMark> into, Vector3 color)
    {
        if (to <= from || outer <= inner) return;
        into.Add(GroundMark.Cone(flare.Origin, PharaohMark.DirectionOf((from + to) * 0.5f), inner, outer, (to - from) * 0.5f,
            flare.Lead01, color));
    }
}
