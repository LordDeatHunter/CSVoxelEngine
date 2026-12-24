using System;

namespace VoxelEngine.WorldGen.Chambers;

/// <summary>
/// A passage between two chambers: a flat-floored, round-roofed bore from its start floor point
/// (<see cref="X0"/>, <see cref="Y0"/>, <see cref="Z0"/>) to its end (<see cref="X1"/>, <see cref="Y1"/>, <see cref="Z1"/>),
/// <see cref="Width"/> wide each side and <see cref="Height"/> tall, bowing <see cref="Bend"/> blocks sideways at its
/// middle. Its <see cref="Kind"/> shapes the floor and the roof along it: a slope or an arch ramps from floor to floor, a
/// squeeze pinches in at its middle, a drop runs level from the start (the higher floor) to <see cref="Step"/> of its
/// length and falls there to the end's floor under a roof that stays high, so the run ends in a lip over the lower room.
/// Along every kind the bore flares into a wide, tall mouth at each end (where it meets a room) and swells and pinches
/// in between, its course bending in an S as well as a bow, all set by <see cref="Phase"/>, so no two passages share a
/// profile. A long passage opens on its way into a small round room <see cref="NodeRadius"/> across at
/// <see cref="NodeT"/> of its length (none when the radius is zero), so a hall leads through smaller rooms, not a bare
/// bore. <see cref="Distance"/> is an approximate signed distance: negative inside.
/// </summary>
internal readonly record struct ChamberPassage
{
    public readonly float X0, Y0, Z0, X1, Y1, Z1, Width, Height, Step, Bend, Phase, NodeT, NodeRadius;
    public readonly PassageKind Kind;
    private readonly float _dx, _dz, _length, _invLength, _waves, _wiggle;
    private readonly ChamberBox _bounds;

    // The most the mouths and the swells widen the bore and raise its roof, as factors on the width and the height
    internal const float MaxAcross = (1f + ChamberConfig.MouthFlare) * (1f + ChamberConfig.PassageSwell * 1.5f);
    private const float MaxTall = (1f + ChamberConfig.MouthFlare) * (1f + ChamberConfig.PassageSwell * 0.75f);

    public ChamberPassage(float x0, float y0, float z0, float x1, float y1, float z1, float width, float height,
        PassageKind kind, float step, float bend, float phase, float nodeT = 0f, float nodeRadius = 0f)
    {
        X0 = x0;
        Y0 = y0;
        Z0 = z0;
        X1 = x1;
        Y1 = y1;
        Z1 = z1;
        Width = width;
        Height = height;
        Kind = kind;
        Step = step;
        Bend = bend;
        Phase = phase;
        NodeT = nodeT;
        NodeRadius = nodeRadius;
        _dx = x1 - x0;
        _dz = z1 - z0;
        _length = MathF.Max(1f, MathF.Sqrt(_dx * _dx + _dz * _dz));
        _invLength = 1f / _length;
        _waves = MathF.Max(1f, _length / ChamberConfig.PassageSwellLength);
        _wiggle = bend * 0.5f * MathF.Cos(MathF.Tau * phase);
        var across = MathF.Max(Width * MaxAcross * 1.15f, NodeRadius) + MathF.Abs(Bend) + MathF.Abs(_wiggle) + 2f;
        _bounds = new ChamberBox(
            (int)MathF.Floor(MathF.Min(X0, X1) - across), (int)MathF.Floor(MathF.Min(Y0, Y1) - 2f),
            (int)MathF.Floor(MathF.Min(Z0, Z1) - across),
            (int)MathF.Ceiling(MathF.Max(X0, X1) + across), (int)MathF.Ceiling(RoofTop + 2f),
            (int)MathF.Ceiling(MathF.Max(Z0, Z1) + across));
    }

    /// <summary>The highest the roof reaches over either floor.</summary>
    public float RoofTop => MathF.Max(Y0, Y1) + MathF.Max(Height * MaxTall * (Kind == PassageKind.Arch ? 1.25f : 1f),
        NodeRadius * ChamberConfig.NodeHeightShare);

    /// <summary>The cells the passage can open.</summary>
    public ChamberBox Bounds => _bounds;

    /// <summary>The floor height at share <paramref name="t"/> of the way along.</summary>
    public float FloorAt(float t) => Kind == PassageKind.Drop
        ? t < Step ? Y0 : Y1
        : Y0 + (Y1 - Y0) * MathUtils.SmoothStep(t);

    /// <summary>The signed distance of (x, y, z) to the passage, and how high it stands over the passage floor.</summary>
    public float Distance(float x, float y, float z, out float above)
    {
        var ox = x - X0;
        var oz = z - Z0;
        var along = (ox * _dx + oz * _dz) * _invLength;
        var t = Math.Clamp(along * _invLength, 0f, 1f);
        var arc = MathF.Sin(MathF.PI * t);
        var side = (ox * _dz - oz * _dx) * _invLength - Bend * arc - _wiggle * MathF.Sin(MathF.Tau * t);
        var beyond = along - t * _length;
        var across = MathF.Sqrt(side * side + beyond * beyond);

        var floor = FloorAt(t);
        float roof, width;
        switch (Kind)
        {
            case PassageKind.Arch:
                roof = floor + Height * (1f + 0.25f * arc);
                width = Width * (1f + 0.15f * arc);
                break;
            case PassageKind.Squeeze:
                roof = floor + Height * (1f - 0.2f * arc);
                width = Width * (1f - 0.3f * arc);
                break;
            case PassageKind.Drop:
                roof = MathF.Max(Y0, Y1) + Height;
                width = Width;
                break;
            default:
                roof = floor + Height;
                width = Width;
                break;
        }

        // The mouths flare over the last stretch at each end, the swells run between them
        var mouth = 1f - MathUtils.SmoothStep(0f, ChamberConfig.MouthLength, MathF.Min(t, 1f - t));
        var swell = ChamberConfig.PassageSwell * (MathF.Sin(MathF.Tau * (t * _waves + Phase))
            + 0.5f * MathF.Sin(MathF.Tau * (t * _waves * 2.3f + Phase * 1.7f)));
        var flare = 1f + ChamberConfig.MouthFlare * mouth;
        // Never narrower or lower than the tightest squeeze, so the swells cannot close a passage
        width = MathF.Max(width * flare * (1f + swell), ChamberConfig.SqueezeMinWidth);
        roof = floor + MathF.Max((roof - floor) * flare * (1f + 0.5f * swell), ChamberConfig.SqueezeMinHeight);
        if (NodeRadius > 0f)
        {
            // The node room: a round widening along the course with a dome over it
            var off = (t - NodeT) * _length / NodeRadius;
            var round = NodeRadius * MathF.Sqrt(MathF.Max(0f, 1f - off * off));
            width = MathF.Max(width, round);
            roof = MathF.Max(roof, floor + round * ChamberConfig.NodeHeightShare);
        }

        above = y - floor;
        var tall = roof - floor;
        var v = MathF.Max(above, 0f) / tall;
        var s = across / width;
        var shell = (MathF.Sqrt(s * s + v * v) - 1f) * MathF.Min(width, tall);
        return MathF.Max(shell, -above);
    }
}
